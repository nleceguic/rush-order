using FluentAssertions;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Payments.Bill;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;
using RushOrder.Domain.ValueObjects;
using RushOrder.Tests.Common.Builders;

namespace RushOrder.Application.Tests.Payments;

public sealed class TableBillTests
{
    private static readonly Guid TableId = TenantDefaults.TableId;

    // 34,50 € over two rounds, as on the bill screen.
    private readonly Order _first = new OrderBuilder()
        .WithItem(name: "Croquetas", price: Eur(8.50m))
        .WithItem(name: "Gazpacho", price: Eur(5.50m))
        .WithItem(name: "Pan con tomate", price: Eur(3.50m), qty: 2)
        .Build();

    private readonly Order _second = new OrderBuilder()
        .WithSequenceNumber(2)
        .WithItem(name: "Bravas", price: Eur(5.50m))
        .WithItem(name: "Caña", price: Eur(2.50m), qty: 2)
        .WithItem(name: "Tarta", price: Eur(3m))
        .Build();

    private static Money Eur(decimal amount) => new(amount, "EUR");

    private Order[] Orders => [_first, _second];

    private TableBill Bill(params Payment[] payments) => TableBill.Build(Orders, payments, DateTimeOffset.UtcNow);

    private Payment Pay(BillSplitMode mode, decimal amount, int? parts = null, Guid[]? items = null, bool complete = true)
    {
        var payment = Payment.CreateForTableBill(
            TenantDefaults.TenantId, TableId, Orders.Select(o => o.Id).ToList(), mode,
            Eur(amount), Eur(0), PaymentMethod.Card, "Stripe", parts, items);
        payment.AttachProviderPayment($"pi_{payment.Id:N}");
        if (complete) payment.Complete(payment.ProviderPaymentId!);
        return payment;
    }

    private Guid Line(string name) => Orders.SelectMany(o => o.Items).Single(i => i.Name == name).Id;

    [Fact]
    public void Total_AddsUpEveryRound()
    {
        var bill = Bill();

        bill.Total.Should().Be(34.50m);
        bill.Remaining.Should().Be(34.50m);
        bill.Lines.Should().HaveCount(6).And.OnlyContain(l => l.State == BillLineState.Unpaid);
    }

    [Fact]
    public void Full_PaysWhatIsLeft()
    {
        Bill().Quote(BillSplitMode.Full, null, null).Amount.Should().Be(34.50m);
    }

    [Fact]
    public void Full_WhileSomeoneIsPaying_IsRefused()
    {
        var bill = Bill(Pay(BillSplitMode.Items, 8.50m, items: [Line("Croquetas")], complete: false));

        var act = () => bill.Quote(BillSplitMode.Full, null, null);

        act.Should().Throw<BusinessRuleException>().Which.Code.Should().Be(TableBill.Codes.Busy);
    }

    [Fact]
    public void Equal_RoundsEachShareUpToTheCent()
    {
        // 34,50 / 4 = 8,625
        Bill().Quote(BillSplitMode.Equal, 4, null).Amount.Should().Be(8.63m);
    }

    [Fact]
    public void Equal_TheLastShareTakesWhatIsLeft()
    {
        var bill = Bill(
            Pay(BillSplitMode.Equal, 8.63m, parts: 4),
            Pay(BillSplitMode.Equal, 8.63m, parts: 4),
            Pay(BillSplitMode.Equal, 8.63m, parts: 4));

        bill.Quote(BillSplitMode.Equal, 4, null).Amount.Should().Be(8.61m);
    }

    [Fact]
    public void Equal_CountsSharesBeingPaid()
    {
        var bill = Bill(Pay(BillSplitMode.Equal, 17.25m, parts: 2, complete: false));

        bill.Quote(BillSplitMode.Equal, 2, null).Amount.Should().Be(17.25m);
        bill.EqualSharesTaken.Should().Be(1);
    }

    [Fact]
    public void Equal_WithAnotherNumberOfPeople_IsRefused()
    {
        var bill = Bill(Pay(BillSplitMode.Equal, 11.50m, parts: 3));

        var act = () => bill.Quote(BillSplitMode.Equal, 2, null);

        act.Should().Throw<BusinessRuleException>().Which.Code.Should().Be(TableBill.Codes.PartsLocked);
    }

    [Fact]
    public void Equal_WhenEveryShareIsTaken_IsRefused()
    {
        var bill = Bill(Pay(BillSplitMode.Equal, 17.25m, parts: 2), Pay(BillSplitMode.Equal, 17.25m, parts: 2, complete: false));

        var act = () => bill.Quote(BillSplitMode.Equal, 2, null);

        act.Should().Throw<BusinessRuleException>().Which.Code.Should().Be(TableBill.Codes.SharesTaken);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    public void Equal_OutsideTwoToTwelvePeople_IsRefused(int parts)
    {
        var act = () => Bill().Quote(BillSplitMode.Equal, parts, null);

        act.Should().Throw<BusinessRuleException>().Which.Code.Should().Be(TableBill.Codes.PartsOutOfRange);
    }

    [Fact]
    public void Items_PaysTheChosenDishes()
    {
        var quote = Bill().Quote(BillSplitMode.Items, null, [Line("Croquetas"), Line("Pan con tomate")]);

        quote.Amount.Should().Be(15.50m);
    }

    [Fact]
    public void Items_ShowsDishesPaidAndBeingPaid()
    {
        var bill = Bill(
            Pay(BillSplitMode.Items, 8.50m, items: [Line("Croquetas")]),
            Pay(BillSplitMode.Items, 3m, items: [Line("Tarta")], complete: false));

        bill.Lines.Single(l => l.Name == "Croquetas").State.Should().Be(BillLineState.Paid);
        bill.Lines.Single(l => l.Name == "Tarta").State.Should().Be(BillLineState.Reserved);
        bill.Paid.Should().Be(8.50m);
        bill.Reserved.Should().Be(3m);
    }

    [Fact]
    public void Items_AlreadyPaidOrBeingPaid_AreRefused()
    {
        var bill = Bill(Pay(BillSplitMode.Items, 3m, items: [Line("Tarta")], complete: false));

        var act = () => bill.Quote(BillSplitMode.Items, null, [Line("Tarta"), Line("Gazpacho")]);

        act.Should().Throw<BusinessRuleException>().Which.Code.Should().Be(TableBill.Codes.ItemsUnavailable);
    }

    [Fact]
    public void Items_WhileSplittingEqually_IsRefused()
    {
        var bill = Bill(Pay(BillSplitMode.Equal, 17.25m, parts: 2));

        var act = () => bill.Quote(BillSplitMode.Items, null, [Line("Tarta")]);

        act.Should().Throw<BusinessRuleException>().Which.Code.Should().Be(TableBill.Codes.ModeLocked);
    }

    [Fact]
    public void Items_TheLastDishesAbsorbAnOrderDiscount()
    {
        _second.ApplyDiscount(Eur(1m));
        var everythingButTarta = Orders.SelectMany(o => o.Items).Where(i => i.Name != "Tarta").Select(i => i.Id).ToArray();
        var bill = Bill(Pay(BillSplitMode.Items, 31.50m, items: everythingButTarta));

        bill.Quote(BillSplitMode.Items, null, [Line("Tarta")]).Amount.Should().Be(2m);
    }

    [Fact]
    public void FailedAndCancelledPayments_DoNotHoldTheirPart()
    {
        var failed = Pay(BillSplitMode.Items, 8.50m, items: [Line("Croquetas")], complete: false);
        failed.Fail("Your card was declined.");
        var dropped = Pay(BillSplitMode.Equal, 17.25m, parts: 2, complete: false);
        dropped.Cancel();

        var bill = Bill(failed, dropped);

        bill.Remaining.Should().Be(34.50m);
        bill.LockedMode.Should().BeNull();
        bill.Lines.Should().OnlyContain(l => l.State == BillLineState.Unpaid);
    }

    [Fact]
    public void PaymentsOfAnEarlierBill_AreIgnored()
    {
        var earlier = Payment.CreateForTableBill(
            TenantDefaults.TenantId, TableId, [Guid.NewGuid()], BillSplitMode.Full,
            Eur(20m), Eur(0), PaymentMethod.Card, "Stripe");
        earlier.Complete("pi_earlier");

        Bill(earlier).Paid.Should().Be(0);
    }

    [Fact]
    public void IsSettled_OnceCompletedPaymentsCoverTheTotal()
    {
        Bill(Pay(BillSplitMode.Full, 34.50m, complete: false)).IsSettled.Should().BeFalse();
        Bill(Pay(BillSplitMode.Full, 34.50m)).IsSettled.Should().BeTrue();
    }
}
