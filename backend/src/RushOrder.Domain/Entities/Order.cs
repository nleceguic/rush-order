using RushOrder.Domain.Common;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Domain.Loyalty;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Domain.Entities;

public sealed class Order : TenantEntity
{
    /// <summary>How long after being marked ready an order can still go back to the kitchen.</summary>
    public static readonly TimeSpan RecallWindow = TimeSpan.FromMinutes(2);

    private readonly List<OrderItem> _items = [];

    public Guid RestaurantId { get; private set; }
    public Guid TableId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Guid? WaiterId { get; private set; }
    public string OrderNumber { get; private set; } = string.Empty;
    public OrderSource Source { get; private set; }
    public OrderStatus Status { get; private set; } = OrderStatus.Pending;
    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();
    public Money Subtotal { get; private set; } = null!;
    public Money TaxAmount { get; private set; } = null!;
    public Money DiscountAmount { get; private set; } = null!;
    public Money TipAmount { get; private set; } = null!;
    public Money Total { get; private set; } = null!;
    public string? Notes { get; private set; }
    public DateTimeOffset? EstimatedReadyAt { get; private set; }
    public decimal TaxRate { get; private set; }
    public int RedeemedPoints { get; private set; }
    public string? CancellationReason { get; private set; }
    // Made up by the terminal that took the order, so sending it again never places it twice.
    public Guid? ClientRequestId { get; private set; }

    // Payment and kitchen run apart: guests may settle the bill while a round is still cooking,
    // and that round keeps going through the kitchen until it is served.
    public DateTimeOffset? PaidAt { get; private set; }
    public bool IsPaid => PaidAt.HasValue;

    private Order() { } // EF Core

    private Order(
        Guid tenantId,
        Guid restaurantId,
        Guid tableId,
        Guid? customerId,
        Guid? waiterId,
        string orderNumber,
        OrderSource source,
        decimal taxRate,
        string currency) : base(tenantId)
    {
        if (restaurantId == Guid.Empty) throw new ArgumentException("RestaurantId cannot be empty.", nameof(restaurantId));
        if (tableId == Guid.Empty) throw new ArgumentException("TableId cannot be empty.", nameof(tableId));
        if (taxRate < 0 || taxRate > 1) throw new ArgumentException("TaxRate must be between 0 and 1.", nameof(taxRate));

        RestaurantId = restaurantId;
        TableId = tableId;
        CustomerId = customerId;
        WaiterId = waiterId;
        OrderNumber = orderNumber;
        Source = source;
        TaxRate = taxRate;

        Subtotal = Money.Zero(currency);
        TaxAmount = Money.Zero(currency);
        DiscountAmount = Money.Zero(currency);
        TipAmount = Money.Zero(currency);
        Total = Money.Zero(currency);
    }

    public static Order Create(
        Guid tenantId,
        Guid restaurantId,
        Guid tableId,
        int sequenceNumber,
        OrderSource source,
        decimal taxRate = 0.21m,
        string currency = "EUR",
        Guid? customerId = null,
        Guid? waiterId = null,
        string? notes = null,
        Guid? clientRequestId = null)
    {
        var year = DateTimeOffset.UtcNow.Year;
        var orderNumber = $"#{year}-{sequenceNumber:D4}";
        var order = new Order(tenantId, restaurantId, tableId, customerId, waiterId, orderNumber, source, taxRate, currency)
        {
            Notes = notes?.Trim(),
            ClientRequestId = clientRequestId
        };
        order.RaiseDomainEvent(new OrderPlacedEvent(order.Id, tenantId, tableId, restaurantId, orderNumber));
        return order;
    }

    // --- State transitions ---

    public void Confirm()
    {
        EnsureStatus(OrderStatus.Pending);
        SetStatus(OrderStatus.Confirmed);
    }

    public void StartPreparation()
    {
        EnsureStatus(OrderStatus.Confirmed);
        SetStatus(OrderStatus.Preparing);
    }

    public void MarkReady(DateTimeOffset? estimatedAt = null)
    {
        EnsureStatus(OrderStatus.Preparing);
        EstimatedReadyAt = estimatedAt;
        SetStatus(OrderStatus.Ready);
    }

    /// <summary>Takes an order marked ready by mistake back to the kitchen. Whoever calls it checks
    /// <see cref="CanRecall"/> first: the order does not keep when it became ready.</summary>
    public void Recall()
    {
        EnsureStatus(OrderStatus.Ready);
        SetStatus(OrderStatus.Preparing);
    }

    public static bool CanRecall(DateTimeOffset readyAt, DateTimeOffset now) => now - readyAt < RecallWindow;

    public void MarkServed()
    {
        EnsureStatus(OrderStatus.Ready);
        SetStatus(OrderStatus.Served);
        if (IsPaid) SetStatus(OrderStatus.Paid);
    }

    /// <summary>
    /// Records that the order is paid for. A served order closes as Paid at once; any other
    /// keeps its kitchen status and closes when it is served.
    /// </summary>
    public void Pay()
    {
        if (Status == OrderStatus.Cancelled)
            throw new InvalidOperationException("Cannot pay a cancelled order.");
        if (IsPaid)
            throw new InvalidOperationException("The order is already paid.");

        PaidAt = DateTimeOffset.UtcNow;
        UpdatedAt = PaidAt.Value;
        RaiseDomainEvent(new OrderPaidEvent(Id, TenantId, RestaurantId, TableId));
        if (Status == OrderStatus.Served) SetStatus(OrderStatus.Paid);
    }

    /// <summary>Moves an open order to another table when its guests change tables.</summary>
    public void MoveToTable(Guid tableId)
    {
        if (tableId == Guid.Empty) throw new ArgumentException("TableId cannot be empty.", nameof(tableId));
        if (IsPaid || Status is OrderStatus.Paid or OrderStatus.Cancelled)
            throw new InvalidOperationException($"Cannot move an order in status {Status}.");
        TableId = tableId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Cancel(string reason)
    {
        if (IsPaid || Status is OrderStatus.Paid or OrderStatus.Cancelled)
            throw new InvalidOperationException($"Cannot cancel an order in status {Status}.");
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        CancellationReason = reason;
        SetStatus(OrderStatus.Cancelled);
    }

    // --- Item management ---

    public OrderItem AddItem(
        Guid productId,
        string name,
        Money unitPrice,
        int quantity,
        string? notes = null,
        IEnumerable<string>? modifiers = null,
        IEnumerable<Guid>? optionIds = null)
    {
        if (IsPaid || Status is OrderStatus.Paid or OrderStatus.Cancelled)
            throw new InvalidOperationException($"Cannot add items to an order in status {Status}.");

        // A half portion and a full one of the same dish are different lines in the kitchen.
        var modifierList = modifiers?.Where(m => !string.IsNullOrWhiteSpace(m)).ToList() ?? [];
        var optionIdList = optionIds?.ToList() ?? [];
        var existing = _items.FirstOrDefault(i =>
            i.ProductId == productId
            && i.Notes == notes?.Trim()
            && i.UnitPrice == unitPrice
            && i.Modifiers.SequenceEqual(modifierList)
            && i.OptionIds.SequenceEqual(optionIdList));
        if (existing is not null)
        {
            existing.UpdateQuantity(existing.Quantity + quantity);
            CalculateTotals();
            UpdatedAt = DateTimeOffset.UtcNow;
            RaiseItemsChanged();
            return existing;
        }

        var item = new OrderItem(productId, name, unitPrice, quantity, notes, modifierList, optionIdList);
        _items.Add(item);
        CalculateTotals();
        UpdatedAt = DateTimeOffset.UtcNow;
        RaiseItemsChanged();
        return item;
    }

    public void RemoveItem(Guid orderItemId)
    {
        if (IsPaid || Status is OrderStatus.Paid or OrderStatus.Cancelled)
            throw new InvalidOperationException($"Cannot remove items from an order in status {Status}.");

        var item = _items.FirstOrDefault(i => i.Id == orderItemId)
            ?? throw new InvalidOperationException($"Item {orderItemId} not found in order.");

        // The lines are stored as one JSON document that tracks each by its position, and EF Core
        // cannot move a line it already tracks: the ones that stay are written again as copies.
        var remaining = _items.Where(i => i != item).Select(i => i.Copy()).ToList();
        _items.Clear();
        _items.AddRange(remaining);
        CalculateTotals();
        UpdatedAt = DateTimeOffset.UtcNow;
        RaiseItemsChanged();
    }

    // Initial kitchen ETA prediction, set right after the order is created —
    // distinct from MarkReady's estimatedAt, which is a status transition.
    public void SetEstimatedReadyAt(DateTimeOffset estimatedAt)
    {
        EstimatedReadyAt = estimatedAt;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetTip(Money tip)
    {
        ArgumentNullException.ThrowIfNull(tip);
        TipAmount = tip;
        CalculateTotals();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Points come off the order as a discount. The caller has already taken them
    // from the customer's balance; RedeemedPoints keeps the count so a cancellation
    // can give them back.
    public void RedeemPoints(int points, int customerBalance)
    {
        if (points <= 0) throw new ArgumentException("Points must be positive.", nameof(points));
        if (RedeemedPoints > 0) throw new InvalidOperationException("Points have already been redeemed on this order.");
        if (CustomerId is null) throw new InvalidOperationException("Only an order with a customer can redeem points.");

        var max = LoyaltyPolicy.MaxRedeemablePoints(Subtotal, customerBalance);
        if (points > max)
            throw new InvalidOperationException($"At most {max} points can be redeemed on this order.");

        RedeemedPoints = points;
        ApplyDiscount(LoyaltyPolicy.DiscountFor(points, Subtotal.Currency));
    }

    public void ApplyDiscount(Money discount)
    {
        ArgumentNullException.ThrowIfNull(discount);
        DiscountAmount = discount;
        CalculateTotals();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Menu prices are consumer prices, so they already include VAT: the tax is the
    // part of the discounted amount that belongs to the treasury, not a surcharge.
    // A voluntary tip is outside the taxable base.
    public void CalculateTotals()
    {
        var currency = Subtotal.Currency;
        Subtotal = _items.Aggregate(
            Money.Zero(currency),
            (acc, item) => acc + item.LineTotal);

        var discount = DiscountAmount.Amount > Subtotal.Amount ? Subtotal : DiscountAmount;
        var taxableTotal = Subtotal - discount;

        TaxAmount = new Money(
            Math.Round(taxableTotal.Amount * TaxRate / (1 + TaxRate), 2, MidpointRounding.AwayFromZero),
            currency);
        Total = taxableTotal + TipAmount;
    }

    // --- Private helpers ---

    private void SetStatus(OrderStatus newStatus)
    {
        var previous = Status;
        Status = newStatus;
        UpdatedAt = DateTimeOffset.UtcNow;
        RaiseDomainEvent(new OrderStatusChangedEvent(Id, TenantId, RestaurantId, previous, newStatus, TableId));
    }

    // The dishes of an order being placed travel with OrderPlacedEvent; once placed, a change is
    // told once per save however many dishes it touches.
    private void RaiseItemsChanged()
    {
        if (DomainEvents.Any(e => e is OrderPlacedEvent or OrderItemsChangedEvent)) return;
        RaiseDomainEvent(new OrderItemsChangedEvent(Id, TenantId, RestaurantId));
    }

    private void EnsureStatus(OrderStatus expected)
    {
        if (Status != expected)
            throw new InvalidOperationException($"Expected order status {expected}, but was {Status}.");
    }
}
