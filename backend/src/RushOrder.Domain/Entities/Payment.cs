using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Entities;

public sealed class Payment : TenantEntity
{
    /// <summary>Provider of money taken by staff, which no payment gateway knows about.</summary>
    public const string TillProvider = "Till";

    // Only on payments recorded before bills spanned several orders; see OrderIds.
    public Guid? OrderId { get; private set; }
    public Guid? TableId { get; private set; }
    public Guid? CustomerId { get; private set; }
    // The part of the bill this payment settles. The tip is charged with it but kept apart, so it
    // never counts towards the bill or its VAT.
    public Money Amount { get; private set; } = null!;
    public Money TipAmount { get; private set; } = null!;
    public BillSplitMode? SplitMode { get; private set; }
    // Equal split: how many people share the bill.
    public int? SplitParts { get; private set; }
    // The table's unpaid orders when the payment started: the bill it belongs to.
    public Guid[] OrderIds { get; private set; } = [];
    // Split by dish: the order lines it pays for.
    public Guid[] OrderItemIds { get; private set; } = [];
    public PaymentMethod Method { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string? ProviderPaymentId { get; private set; }
    public PaymentStatus Status { get; private set; } = PaymentStatus.Pending;
    public string? ReceiptUrl { get; private set; }
    public string? FailureReason { get; private set; }
    // Who took the money at the till; null for payments a guest made from their phone.
    public Guid? TakenByUserId { get; private set; }
    // A guest may ask for the receipt by email once; a table session must not become a mailer.
    public DateTimeOffset? ReceiptEmailedAt { get; private set; }
    // Its ticket: a number in the restaurant's series for the year, given once and never reused.
    public Guid? TicketRestaurantId { get; private set; }
    public int? TicketYear { get; private set; }
    public int? TicketSequence { get; private set; }
    public DateTimeOffset? TicketIssuedAt { get; private set; }

    public string? TicketNumber => TicketSequence is { } sequence ? $"T-{TicketYear}-{sequence:D6}" : null;

    private Payment() { } // EF Core

    private Payment(Guid tenantId) : base(tenantId) { }

    /// <summary>A guest's payment towards the bill of a table, which may span several orders.</summary>
    public static Payment CreateForTableBill(
        Guid tenantId,
        Guid tableId,
        IReadOnlyCollection<Guid> orderIds,
        BillSplitMode splitMode,
        Money amount,
        Money tip,
        PaymentMethod method,
        string provider,
        int? splitParts = null,
        IReadOnlyCollection<Guid>? orderItemIds = null,
        Guid? customerId = null)
    {
        if (tableId == Guid.Empty) throw new ArgumentException("TableId cannot be empty.", nameof(tableId));
        if (orderIds.Count == 0) throw new ArgumentException("A bill has at least one order.", nameof(orderIds));
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(tip);
        if (amount.Amount <= 0) throw new ArgumentException("Amount must be positive.", nameof(amount));
        if (tip.Amount < 0) throw new ArgumentException("Tip cannot be negative.", nameof(tip));
        if (tip.Currency != amount.Currency) throw new ArgumentException("Tip and amount must share a currency.", nameof(tip));
        if (splitMode == BillSplitMode.Equal && splitParts is not (>= 2))
            throw new ArgumentException("An equal split needs at least two parts.", nameof(splitParts));
        if (splitMode == BillSplitMode.Items && (orderItemIds is null || orderItemIds.Count == 0))
            throw new ArgumentException("A split by dish needs at least one dish.", nameof(orderItemIds));
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        return new Payment(tenantId)
        {
            TableId = tableId,
            OrderIds = [.. orderIds],
            SplitMode = splitMode,
            SplitParts = splitMode == BillSplitMode.Equal ? splitParts : null,
            OrderItemIds = splitMode == BillSplitMode.Items ? [.. orderItemIds!] : [],
            Amount = amount,
            TipAmount = tip,
            Method = method,
            Provider = provider,
            CustomerId = customerId
        };
    }

    /// <summary>What the guest is charged: their part of the bill plus the tip.</summary>
    public Money ChargedAmount => Amount + TipAmount;

    public void RecordTakenBy(Guid userId)
    {
        if (userId == Guid.Empty) throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        if (Provider != TillProvider) throw new InvalidOperationException("Only money taken at the till has a cashier.");
        TakenByUserId = userId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AttachProviderPayment(string providerPaymentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerPaymentId);
        if (ProviderPaymentId is not null)
            throw new InvalidOperationException("The payment already has a provider payment.");
        ProviderPaymentId = providerPaymentId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // The provider has the final word: a charge it reports as taken is recorded even when the
    // guest gave up on it here first, because the money has moved.
    public void Complete(string providerPaymentId, string? receiptUrl = null)
    {
        if (Status is PaymentStatus.Completed or PaymentStatus.Refunded)
            throw new InvalidOperationException($"Cannot complete a payment in status {Status}.");
        ArgumentException.ThrowIfNullOrWhiteSpace(providerPaymentId);

        Status = PaymentStatus.Completed;
        ProviderPaymentId ??= providerPaymentId;
        ReceiptUrl = receiptUrl;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void IssueTicket(Guid restaurantId, int year, int sequence, DateTimeOffset at)
    {
        if (restaurantId == Guid.Empty) throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        if (sequence < 1) throw new ArgumentException("Tickets are numbered from 1.", nameof(sequence));
        if (Status != PaymentStatus.Completed)
            throw new InvalidOperationException("Only a completed payment has a ticket.");
        if (TicketSequence is not null)
            throw new InvalidOperationException("The payment already has a ticket.");

        TicketRestaurantId = restaurantId;
        TicketYear = year;
        TicketSequence = sequence;
        TicketIssuedAt = at;
    }

    public void Fail(string reason)
    {
        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException($"Cannot fail a payment in status {Status}.");
        Status = PaymentStatus.Failed;
        FailureReason = reason;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MarkReceiptEmailed()
    {
        if (Status != PaymentStatus.Completed)
            throw new InvalidOperationException("Only a completed payment has a receipt.");
        if (ReceiptEmailedAt is not null)
            throw new InvalidOperationException("The receipt was already sent.");
        ReceiptEmailedAt = DateTimeOffset.UtcNow;
        UpdatedAt = ReceiptEmailedAt.Value;
    }

    /// <summary>The guest gave up before paying, which frees their part of the bill for others.</summary>
    public void Cancel()
    {
        if (Status != PaymentStatus.Pending)
            throw new InvalidOperationException($"Cannot cancel a payment in status {Status}.");
        Status = PaymentStatus.Cancelled;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Refund()
    {
        if (Status != PaymentStatus.Completed)
            throw new InvalidOperationException("Only completed payments can be refunded.");
        Status = PaymentStatus.Refunded;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
