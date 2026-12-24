using RushOrder.Application.Common.Exceptions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Payments.Bill;

public enum BillLineState { Unpaid, Reserved, Paid }

public sealed record BillLine(
    Guid OrderId,
    Guid OrderItemId,
    string Name,
    int Quantity,
    IReadOnlyList<string> Modifiers,
    decimal LineTotal,
    BillLineState State);

/// <summary>What a guest is about to pay towards the bill, before the tip.</summary>
public sealed record BillQuote(decimal Amount, int? SplitParts, IReadOnlyList<Guid> OrderItemIds);

/// <summary>
/// The table's unpaid orders and the payments made or under way against them. Several guests pay
/// one bill from their own phones, so every part they take is worked out here, against what the
/// others have already paid or are paying, never trusted from the phone.
/// </summary>
public sealed class TableBill
{
    public static class Codes
    {
        public const string Empty = "bill.empty";
        public const string Busy = "bill.busy";
        public const string ModeLocked = "bill.mode_locked";
        public const string PartsLocked = "bill.parts_locked";
        public const string PartsOutOfRange = "bill.parts_out_of_range";
        public const string SharesTaken = "bill.shares_taken";
        public const string ItemsUnavailable = "bill.items_unavailable";
        public const string AmountChanged = "bill.amount_changed";
    }

    public const int MinParts = 2;
    public const int MaxParts = 12;

    // A guest who opens the card sheet and walks away must not hold their dishes forever. Stripe
    // finishes or fails a confirmation well within this, 3-D Secure included.
    public static readonly TimeSpan ReservationWindow = TimeSpan.FromMinutes(15);

    private TableBill(
        IReadOnlyList<Order> orders,
        string currency,
        decimal total,
        decimal paid,
        decimal reserved,
        BillSplitMode? lockedMode,
        int? splitParts,
        int equalSharesTaken,
        IReadOnlyList<BillLine> lines)
    {
        Orders = orders;
        Currency = currency;
        Total = total;
        Paid = paid;
        Reserved = reserved;
        LockedMode = lockedMode;
        SplitParts = splitParts;
        EqualSharesTaken = equalSharesTaken;
        Lines = lines;
    }

    public IReadOnlyList<Order> Orders { get; }
    public string Currency { get; }
    public decimal Total { get; }
    public decimal Paid { get; }
    public decimal Reserved { get; }
    public decimal Remaining => Math.Max(0, Total - Paid - Reserved);

    /// <summary>Once a guest starts splitting equally or by dish, the rest of the table follows suit.</summary>
    public BillSplitMode? LockedMode { get; }

    public int? SplitParts { get; }
    public int EqualSharesTaken { get; }
    public IReadOnlyList<BillLine> Lines { get; }
    // A bill of nothing (a discount took it all) is not settled until staff close it.
    public bool IsSettled => Orders.Count > 0 && Total > 0 && Paid >= Total;

    /// <param name="orders">The table's orders that are neither paid nor cancelled.</param>
    /// <param name="payments">Payments of the table; those for other bills are ignored.</param>
    public static TableBill Build(IReadOnlyList<Order> orders, IEnumerable<Payment> payments, DateTimeOffset now)
    {
        var orderIds = orders.Select(o => o.Id).ToHashSet();
        var currency = orders.Count > 0 ? orders[0].Total.Currency : "EUR";

        var relevant = payments
            .Where(p => p.OrderIds.Any(orderIds.Contains))
            .Where(p => p.Status == PaymentStatus.Completed || IsActiveReservation(p, now))
            .ToList();
        var completed = relevant.Where(p => p.Status == PaymentStatus.Completed).ToList();
        var pending = relevant.Where(p => p.Status == PaymentStatus.Pending).ToList();

        var lockedMode = relevant.Select(p => p.SplitMode)
            .FirstOrDefault(m => m is BillSplitMode.Equal or BillSplitMode.Items);
        var equal = relevant.Where(p => p.SplitMode == BillSplitMode.Equal).ToList();

        var paidItems = completed.SelectMany(p => p.OrderItemIds).ToHashSet();
        var reservedItems = pending.SelectMany(p => p.OrderItemIds).ToHashSet();

        var lines = orders
            .OrderBy(o => o.CreatedAt)
            .SelectMany(o => o.Items.Select(i => new BillLine(
                o.Id,
                i.Id,
                i.Name,
                i.Quantity,
                i.Modifiers,
                i.LineTotal.Amount,
                paidItems.Contains(i.Id) ? BillLineState.Paid
                    : reservedItems.Contains(i.Id) ? BillLineState.Reserved
                    : BillLineState.Unpaid)))
            .ToList();

        return new TableBill(
            orders,
            currency,
            orders.Sum(o => o.Total.Amount),
            completed.Sum(p => p.Amount.Amount),
            pending.Sum(p => p.Amount.Amount),
            lockedMode,
            equal.Select(p => p.SplitParts).FirstOrDefault(),
            equal.Count,
            lines);
    }

    public static bool IsActiveReservation(Payment payment, DateTimeOffset now) =>
        payment.Status == PaymentStatus.Pending && now - payment.CreatedAt < ReservationWindow;

    /// <summary>The amount for the next equal share: rounded up to the cent, the last one takes what is left.</summary>
    public decimal NextEqualShare(int parts)
    {
        var share = Math.Ceiling(Total * 100 / parts) / 100;
        return EqualSharesTaken >= parts - 1 ? Remaining : Math.Min(share, Remaining);
    }

    /// <summary>A bill of nothing moves no money, so no payment is recorded: its orders are just
    /// paid. The till and the guests' phones close it alike.</summary>
    public void CloseWithNothingToPay()
    {
        if (Orders.Count == 0)
            throw new BusinessRuleException("The table has nothing left to pay.", Codes.Empty);
        if (Total != 0)
            throw new BusinessRuleException($"The bill is {Total:F2}, not 0.", Codes.AmountChanged);

        foreach (var order in Orders)
            order.Pay();
    }

    /// <summary>Works out what a guest pays for the chosen way of splitting, or refuses it.</summary>
    public BillQuote Quote(BillSplitMode mode, int? parts, IReadOnlyCollection<Guid>? itemIds)
    {
        if (Orders.Count == 0 || IsSettled)
            throw new BusinessRuleException("The table has nothing left to pay.", Codes.Empty);

        // Nothing to split: the bill only has to be closed.
        if (Total == 0) return new BillQuote(0, null, []);

        switch (mode)
        {
            case BillSplitMode.Full:
                // Paying everything that is left while someone else is still paying their part
                // would charge that part twice.
                if (Reserved > 0)
                    throw new BusinessRuleException("Someone at the table is paying right now.", Codes.Busy);
                return new BillQuote(Remaining, null, []);

            case BillSplitMode.Equal:
            {
                if (parts is not { } n || n < MinParts || n > MaxParts)
                    throw new BusinessRuleException(
                        $"An equal split is between {MinParts} and {MaxParts} people.", Codes.PartsOutOfRange);
                if (LockedMode == BillSplitMode.Items)
                    throw new BusinessRuleException("The table is already splitting by dish.", Codes.ModeLocked);
                if (SplitParts is { } locked && locked != n)
                    throw new BusinessRuleException(
                        $"The table is already splitting between {locked} people.", Codes.PartsLocked);
                if (EqualSharesTaken >= n)
                    throw new BusinessRuleException("Every share is already paid or being paid.", Codes.SharesTaken);

                var amount = NextEqualShare(n);
                if (amount <= 0)
                    throw new BusinessRuleException("Someone at the table is paying right now.", Codes.Busy);
                return new BillQuote(amount, n, []);
            }

            case BillSplitMode.Items:
            {
                if (LockedMode == BillSplitMode.Equal)
                    throw new BusinessRuleException("The table is already splitting equally.", Codes.ModeLocked);

                var wanted = itemIds?.Distinct().ToList() ?? [];
                var chosen = Lines.Where(l => wanted.Contains(l.OrderItemId)).ToList();
                if (wanted.Count == 0 || chosen.Count != wanted.Count || chosen.Any(l => l.State != BillLineState.Unpaid))
                    throw new BusinessRuleException(
                        "Some of those dishes are already paid or being paid.", Codes.ItemsUnavailable);

                // A discount on an order lowers the bill but not its lines; whoever takes the last
                // dishes pays what is left, so the bill always adds up.
                var takesTheRest = Lines.Count(l => l.State == BillLineState.Unpaid) == chosen.Count
                    && Reserved == 0;
                var amount = takesTheRest ? Remaining : Math.Min(chosen.Sum(l => l.LineTotal), Remaining);
                return new BillQuote(amount, null, wanted);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }
}
