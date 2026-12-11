using System.Globalization;
using FluentAssertions;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.Events;
using RushOrder.Domain.ValueObjects;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Domain.Tests.Orders;

public sealed class OrderTests
{
    // ── Create ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Create_OrderNumber_HasCorrectFormat()
    {
        var order = new OrderBuilder().Build();

        order.OrderNumber.Should().MatchRegex(@"^#\d{4}-\d{4}$");
    }

    [Fact]
    public void Create_RaisesOrderPlacedEvent()
    {
        var order = new OrderBuilder().Build();

        order.DomainEvents.Should().ContainSingle(e => e is OrderPlacedEvent);
    }

    [Fact]
    public void Create_WithSequenceNumber42_OrderNumberEnds0042()
    {
        var order = new OrderBuilder().WithSequenceNumber(42).Build();

        order.OrderNumber.Should().EndWith("-0042");
    }

    // ── AddItem ────────────────────────────────────────────────────────────────

    [Fact]
    public void AddItem_SingleItem_RecalculatesTotalsWithTax()
    {
        // taxRate=10%, price=11 EUR (VAT included), qty=2 → Subtotal=22, Tax=2, Total=22
        var order = new OrderBuilder().WithTaxRate(0.10m).Build();
        var productId = Guid.NewGuid();

        order.AddItem(productId, "Agua", new Money(11m, "EUR"), 2);

        order.Subtotal.Amount.Should().Be(22m);
        order.TaxAmount.Amount.Should().Be(2m);
        order.Total.Amount.Should().Be(22m);
    }

    [Fact]
    public void AddItem_SameDishWithSameOptions_MergesIntoOneLine()
    {
        var order = new OrderBuilder().Build();
        var productId = Guid.NewGuid();

        order.AddItem(productId, "Croquetas", new Money(15.50m, "EUR"), 1, modifiers: ["Ración: Ración"]);
        order.AddItem(productId, "Croquetas", new Money(15.50m, "EUR"), 2, modifiers: ["Ración: Ración"]);

        order.Items.Should().ContainSingle().Which.Quantity.Should().Be(3);
    }

    [Fact]
    public void AddItem_SameDishWithDifferentOptions_KeepsSeparateLines()
    {
        var order = new OrderBuilder().Build();
        var productId = Guid.NewGuid();

        order.AddItem(productId, "Croquetas", new Money(8.50m, "EUR"), 1, modifiers: ["Ración: Media ración"]);
        order.AddItem(productId, "Croquetas", new Money(15.50m, "EUR"), 1, modifiers: ["Ración: Ración"]);

        order.Items.Should().HaveCount(2);
        order.Subtotal.Amount.Should().Be(24.00m);
    }

    [Fact]
    public void AddItem_NegativeQuantity_ThrowsArgumentException()
    {
        var order = new OrderBuilder().Build();

        var act = () => order.AddItem(Guid.NewGuid(), "Item", new Money(5m, "EUR"), -1);

        act.Should().Throw<ArgumentException>().WithMessage("*positive*");
    }

    [Fact]
    public void AddItem_ZeroQuantity_ThrowsArgumentException()
    {
        var order = new OrderBuilder().Build();

        var act = () => order.AddItem(Guid.NewGuid(), "Item", new Money(5m, "EUR"), 0);

        act.Should().Throw<ArgumentException>().WithMessage("*positive*");
    }

    [Fact]
    public void AddItem_SameProductAndNotes_AccumulatesQuantity()
    {
        var order = new OrderBuilder().Build();
        var productId = Guid.NewGuid();

        order.AddItem(productId, "Café", new Money(1.50m, "EUR"), 2, "sin azúcar");
        order.AddItem(productId, "Café", new Money(1.50m, "EUR"), 3, "sin azúcar");

        order.Items.Should().HaveCount(1);
        order.Items[0].Quantity.Should().Be(5);
    }

    [Fact]
    public void AddItem_DifferentNotes_CreatesSeperateItems()
    {
        var order = new OrderBuilder().Build();
        var productId = Guid.NewGuid();

        order.AddItem(productId, "Café", new Money(1.50m, "EUR"), 1, "con leche");
        order.AddItem(productId, "Café", new Money(1.50m, "EUR"), 1, "sin leche");

        order.Items.Should().HaveCount(2);
    }

    // ── Confirm ────────────────────────────────────────────────────────────────

    [Fact]
    public void Confirm_FromPending_StatusBecomesConfirmed()
    {
        var order = new OrderBuilder().Build();

        order.Confirm();

        order.Status.Should().Be(OrderStatus.Confirmed);
    }

    [Fact]
    public void Confirm_FromPreparing_ThrowsInvalidOperationException()
    {
        var order = new OrderBuilder().Build();
        order.Confirm();
        order.StartPreparation();

        var act = () => order.Confirm();

        act.Should().Throw<InvalidOperationException>();
    }

    // ── Cancel ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Cancel_FromPending_SetsCancellationReasonAndRaisesEvent()
    {
        var order = new OrderBuilder().Build();
        order.ClearDomainEvents();

        order.Cancel("Cliente se fue");

        order.CancellationReason.Should().Be("Cliente se fue");
        order.Status.Should().Be(OrderStatus.Cancelled);
        order.DomainEvents.OfType<OrderStatusChangedEvent>()
            .Should().ContainSingle(ev => ev.NewStatus == OrderStatus.Cancelled);
    }

    [Fact]
    public void Pay_RaisesOrderPaidEventCarryingTheTable()
    {
        var order = new OrderBuilder().Build();
        order.Confirm();
        order.ClearDomainEvents();

        order.Pay();

        order.DomainEvents.OfType<OrderPaidEvent>()
            .Should().ContainSingle(ev => ev.OrderId == order.Id && ev.TableId == order.TableId);
    }

    [Fact]
    public void Cancel_FromPaid_ThrowsInvalidOperationException()
    {
        var order = new OrderBuilder().Build();
        order.Confirm();
        order.Pay();

        var act = () => order.Cancel("razón");

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Cancel_FromCancelled_ThrowsInvalidOperationException()
    {
        var order = new OrderBuilder().Build();
        order.Cancel("primera vez");

        var act = () => order.Cancel("segunda vez");

        act.Should().Throw<InvalidOperationException>();
    }

    // ── Pay ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Pay_FromServed_StatusBecomesPaid()
    {
        var order = new OrderBuilder().Build();
        order.Confirm();
        order.StartPreparation();
        order.MarkReady();
        order.MarkServed();

        order.Pay();

        order.Status.Should().Be(OrderStatus.Paid);
    }

    [Fact]
    public void Pay_FromServed_RaisesStatusChangedToPaid()
    {
        var order = ServedOrder();
        order.ClearDomainEvents();

        order.Pay();

        order.DomainEvents.OfType<OrderStatusChangedEvent>()
            .Should().ContainSingle(ev => ev.NewStatus == OrderStatus.Paid && ev.TableId == order.TableId);
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Preparing)]
    [InlineData(OrderStatus.Ready)]
    public void Pay_BeforeServed_KeepsTheKitchenStatus(OrderStatus status)
    {
        var order = OrderIn(status);

        order.Pay();

        order.Status.Should().Be(status);
        order.IsPaid.Should().BeTrue();
    }

    [Fact]
    public void PaidRoundStillCooking_ClosesAsPaidWhenServed()
    {
        var order = OrderIn(OrderStatus.Preparing);
        order.Pay();
        order.MarkReady();

        order.MarkServed();

        order.Status.Should().Be(OrderStatus.Paid);
    }

    [Fact]
    public void Pay_Twice_ThrowsInvalidOperationException()
    {
        var order = OrderIn(OrderStatus.Confirmed);
        order.Pay();

        var act = () => order.Pay();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Pay_Cancelled_ThrowsInvalidOperationException()
    {
        var order = new OrderBuilder().Build();
        order.Cancel("razón");

        var act = () => order.Pay();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void PaidOrder_CannotChangeItsDishes()
    {
        var order = OrderIn(OrderStatus.Confirmed);
        order.Pay();

        var act = () => order.AddItem(Guid.NewGuid(), "Caña", new Money(2.5m, "EUR"), 1);

        act.Should().Throw<InvalidOperationException>();
    }

    private static Order ServedOrder() => OrderIn(OrderStatus.Served);

    private static Order OrderIn(OrderStatus status)
    {
        var order = new OrderBuilder().Build();
        if (status >= OrderStatus.Confirmed) order.Confirm();
        if (status >= OrderStatus.Preparing) order.StartPreparation();
        if (status >= OrderStatus.Ready) order.MarkReady();
        if (status >= OrderStatus.Served) order.MarkServed();
        return order;
    }

    // ── CalculateTotals ────────────────────────────────────────────────────────

    // Same figures as the customer app's VAT breakdown tests, so the cart and the
    // charged order can never disagree.
    [Theory]
    [InlineData("21.00", "0.10", "1.91")]
    [InlineData("8.50", "0.10", "0.77")]
    [InlineData("34.50", "0.10", "3.14")]
    [InlineData("0.01", "0.10", "0.00")]
    [InlineData("21.00", "0.21", "3.64")]
    [InlineData("8.50", "0.21", "1.48")]
    [InlineData("34.50", "0.21", "5.99")]
    [InlineData("21.00", "0", "0.00")]
    public void CalculateTotals_PricesIncludeVat_TaxIsExtractedNotAdded(string price, string rate, string tax)
    {
        var order = new OrderBuilder().WithTaxRate(Dec(rate)).Build();
        order.AddItem(Guid.NewGuid(), "Producto", new Money(Dec(price), "EUR"), 1);

        order.Subtotal.Amount.Should().Be(Dec(price));
        order.TaxAmount.Amount.Should().Be(Dec(tax));
        order.Total.Amount.Should().Be(Dec(price));
    }

    [Fact]
    public void CalculateTotals_WithDiscount_TaxIsExtractedFromTheDiscountedTotal()
    {
        // 21 EUR with VAT, 2 EUR points discount → 19 EUR paid, of which 1.73 EUR is VAT
        var order = new OrderBuilder().WithTaxRate(0.10m).Build();
        order.AddItem(Guid.NewGuid(), "Producto", new Money(21m, "EUR"), 1);
        order.ApplyDiscount(new Money(2m, "EUR"));

        order.Subtotal.Amount.Should().Be(21m);
        order.DiscountAmount.Amount.Should().Be(2m);
        order.TaxAmount.Amount.Should().Be(1.73m);
        order.Total.Amount.Should().Be(19m);
    }

    [Fact]
    public void CalculateTotals_DiscountAboveSubtotal_TotalIsZeroNotNegative()
    {
        var order = new OrderBuilder().WithTaxRate(0.10m).Build();
        order.AddItem(Guid.NewGuid(), "Producto", new Money(5m, "EUR"), 1);
        order.ApplyDiscount(new Money(8m, "EUR"));

        order.TaxAmount.Amount.Should().Be(0m);
        order.Total.Amount.Should().Be(0m);
    }

    [Fact]
    public void CalculateTotals_WithTip_TipIsAddedOutsideTheTaxableBase()
    {
        var order = new OrderBuilder().WithTaxRate(0.10m).Build();
        order.AddItem(Guid.NewGuid(), "Producto", new Money(21m, "EUR"), 1);
        order.SetTip(new Money(2m, "EUR"));

        order.TaxAmount.Amount.Should().Be(1.91m);
        order.Total.Amount.Should().Be(23m);
    }

    [Fact]
    public void CalculateTotals_MultipleItems_SumsAllLineTotals()
    {
        var order = new OrderBuilder().WithTaxRate(0m).Build();
        order.AddItem(Guid.NewGuid(), "A", new Money(5m, "EUR"), 2);
        order.AddItem(Guid.NewGuid(), "B", new Money(3m, "EUR"), 1);

        order.Subtotal.Amount.Should().Be(13m);
        order.Total.Amount.Should().Be(13m);
    }

    // ── MoveToTable ────────────────────────────────────────────────────────────

    [Fact]
    public void MoveToTable_OpenOrder_ChangesTable()
    {
        var order = new OrderBuilder().Build();
        var newTable = Guid.NewGuid();

        order.MoveToTable(newTable);

        order.TableId.Should().Be(newTable);
    }

    [Fact]
    public void MoveToTable_PaidOrder_Throws()
    {
        var order = new OrderBuilder().Build();
        order.AddItem(Guid.NewGuid(), "A", new Money(5m, "EUR"), 1);
        order.Pay();

        var act = () => order.MoveToTable(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>();
    }

    private static decimal Dec(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    // ── Recall ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Recall_ReadyOrder_GoesBackToTheKitchen_AndRaisesTheChange()
    {
        var order = new OrderBuilder().WithItem().Build();
        order.Confirm();
        order.StartPreparation();
        order.MarkReady();
        order.ClearDomainEvents();

        order.Recall();

        order.Status.Should().Be(OrderStatus.Preparing);
        order.DomainEvents.OfType<OrderStatusChangedEvent>().Should().ContainSingle(e =>
            e.PreviousStatus == OrderStatus.Ready && e.NewStatus == OrderStatus.Preparing);
    }

    [Fact]
    public void Recall_ServedOrder_IsRefused()
    {
        var order = new OrderBuilder().WithItem().Build();
        order.Confirm();
        order.StartPreparation();
        order.MarkReady();
        order.MarkServed();

        var act = () => order.Recall();

        act.Should().Throw<InvalidOperationException>();
        order.Status.Should().Be(OrderStatus.Served);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(119, true)]
    [InlineData(120, false)]
    public void CanRecall_OnlyWithinTwoMinutes(int seconds, bool expected)
    {
        var readyAt = new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

        Order.CanRecall(readyAt, readyAt.AddSeconds(seconds)).Should().Be(expected);
    }

    // ── Items changed ──────────────────────────────────────────────────────────

    [Fact]
    public void AddItem_WhilePlacing_IsToldByTheOrderPlacedEvent()
    {
        var order = new OrderBuilder().WithItem().Build();

        order.DomainEvents.Should().NotContain(e => e is OrderItemsChangedEvent);
    }

    [Fact]
    public void AddingAndRemovingDishesOfAPlacedOrder_IsToldOncePerSave()
    {
        var order = new OrderBuilder().WithItem().Build();
        order.ClearDomainEvents();

        var added = order.AddItem(Guid.NewGuid(), "Flan", new Money(4m, "EUR"), 1);
        order.AddItem(added.ProductId, "Flan", new Money(4m, "EUR"), 1);
        order.RemoveItem(added.Id);

        order.DomainEvents.OfType<OrderItemsChangedEvent>().Should().ContainSingle()
            .Which.OrderId.Should().Be(order.Id);
    }
}
