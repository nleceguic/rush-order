using System.Net;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Tables;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders.OrdersScreenData;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;

public class ChargeDialogViewModelTests
{
    private static readonly string BillPath = $"api/v1/tables/{Mesa4}/bill";
    private static readonly string PayPath = $"api/v1/tables/{Mesa4}/bill/till-payments";

    private static HttpResponseMessage Paid(decimal amount, decimal tip = 0, bool settled = true) => StubApi.Data(new
    {
        paymentId = Guid.NewGuid(), method = "Cash", amount, tipAmount = tip, chargedAmount = amount + tip, currency = "EUR",
        remaining = 0m, isSettled = settled,
    });

    private static async Task<ChargeDialogViewModel> OpenAsync(StubApi api, object bill)
    {
        api.OnData(BillPath, bill);
        var charge = new ChargeDialogViewModel(new TablesApiClient(api.CreateClient(), NullLogger<TablesApiClient>.Instance), new TestServices().Printer(), _ => 0);
        charge.Show(Mesa4);
        await Eventually.UntilAsync(() => charge.State != WidgetLoadState.Loading);
        return charge;
    }

    private static void Choose(ChargeDialogViewModel charge, BillSplitMode mode) =>
        charge.SelectedMode = charge.Modes.Single(m => m.Mode == mode);

    private static void ChooseTip(ChargeDialogViewModel charge, string label) =>
        charge.SelectedTip = charge.Tips.Single(t => t.Label == label);

    [AvaloniaFact]
    public async Task The_bill_shows_the_VAT_the_orders_recorded()
    {
        var charge = await OpenAsync(new StubApi(), Bill());

        Assert.Equal(("19,09 €", "IVA (10 %)", "1,91 €", "21,00 €"),
            (Plain(charge.BaseText), charge.TaxLabel, Plain(charge.TaxText), Plain(charge.TotalText)));
        Assert.Equal("Cobrar 21,00 €", Plain(charge.ConfirmLabel));
    }

    [AvaloniaFact]
    public async Task A_bill_of_nothing_is_closed_without_a_charge_or_a_tip()
    {
        var api = new StubApi();
        var sent = api.Capture(PayPath, () => Paid(0m));
        var charge = await OpenAsync(api, Bill(total: 0m));

        Assert.Equal("Cerrar cuenta sin cobro", charge.ConfirmLabel);
        ChooseTip(charge, "10 %");
        Assert.True(charge.ConfirmCommand.CanExecute(null));
        ChooseTip(charge, "Otra");
        charge.TipInput = "2";
        Assert.False(charge.ConfirmCommand.CanExecute(null));
        charge.TipInput = "";

        await charge.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(0m, Assert.Single(sent).GetProperty("expectedAmount").GetDecimal());
        Assert.Equal("Cuenta cerrada sin cobro. La mesa queda por limpiar.", charge.DoneText);
    }

    [AvaloniaFact]
    public async Task Cash_gives_change_over_the_tip_and_refuses_too_little()
    {
        var api = new StubApi();
        var sent = api.Capture(PayPath, () => Paid(21m, 2.10m));
        var charge = await OpenAsync(api, Bill());
        ChooseTip(charge, "10 %");

        charge.ReceivedInput = "20";
        Assert.Equal("Faltan 3,10 €", Plain(charge.ChangeText));
        Assert.False(charge.ConfirmCommand.CanExecute(null));

        charge.ReceiveCommand.Execute(charge.QuickAmounts[0]);
        Assert.Equal("50", charge.ReceivedInput);
        Assert.Equal("Cambio: 26,90 €", Plain(charge.ChangeText));
        await charge.ConfirmCommand.ExecuteAsync(null);

        var body = Assert.Single(sent);
        Assert.Equal("Full", body.GetProperty("mode").GetString());
        Assert.Equal("Cash", body.GetProperty("method").GetString());
        Assert.Equal((21m, 2.10m), (body.GetProperty("expectedAmount").GetDecimal(), body.GetProperty("tipAmount").GetDecimal()));
        Assert.True(charge.IsDone);
        Assert.Equal("23,10 € en efectivo. La mesa queda por limpiar.", Plain(charge.DoneText));
        Assert.Equal("Cambio: 26,90 €", Plain(charge.DoneChange));
    }

    [AvaloniaTheory]
    [InlineData("2,50", "Cobrar 23,50 €", true)]
    [InlineData("2.5", "Cobrar 23,50 €", true)]
    [InlineData("", "Cobrar 21,00 €", true)]
    [InlineData("2,555", "Cobrar 21,00 €", false)]
    [InlineData("-1", "Cobrar 21,00 €", false)]
    [InlineData("501", "Cobrar 21,00 €", false)]
    public async Task A_typed_tip_is_read_or_refused(string typed, string label, bool accepted)
    {
        var charge = await OpenAsync(new StubApi(), Bill());
        charge.IsCard = true;
        ChooseTip(charge, "Otra");

        charge.TipInput = typed;

        Assert.Equal(label, Plain(charge.ConfirmLabel));
        Assert.Equal(accepted, charge.ConfirmCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Equal_shares_are_charged_one_by_one_until_the_last_takes_the_rest()
    {
        var api = new StubApi();
        var sent = api.Capture(PayPath, () => Paid(3.34m, settled: false));
        var charge = await OpenAsync(api, Bill(total: 10m));
        Choose(charge, BillSplitMode.Equal);
        charge.MorePartsCommand.Execute(null);
        Assert.Equal("Parte 1 de 3: 3,34 €", Plain(charge.ShareText));

        api.OnData(BillPath, Bill(total: 10m, paid: 3.34m, splitMode: "Equal", splitParts: 3, sharesTaken: 1));
        await charge.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Cobrados 3,34 €.", Plain(charge.PartMessage));
        Assert.Equal("Parte 2 de 3: 3,34 €", Plain(charge.ShareText));
        Assert.False(charge.MorePartsCommand.CanExecute(null));
        Assert.Equal([BillSplitMode.Full, BillSplitMode.Equal], charge.Modes.Select(m => m.Mode));

        api.OnData(BillPath, Bill(total: 10m, paid: 6.68m, splitMode: "Equal", splitParts: 3, sharesTaken: 2));
        await charge.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Parte 3 de 3: 3,32 €", Plain(charge.ShareText));
        Assert.Equal(2, sent.Select(b => b.GetProperty("requestId").GetGuid()).Distinct().Count());
    }

    [AvaloniaFact]
    public async Task Dishes_add_up_and_the_last_ones_take_what_is_left()
    {
        Guid gazpacho = Guid.NewGuid(), beers = Guid.NewGuid();
        var api = new StubApi();
        var sent = api.Capture(PayPath, () => Paid(6m, settled: false));
        // A discount of one euro lowers the bill but not its lines.
        var charge = await OpenAsync(api, Bill(total: 20m, lines:
        [
            BillLine(gazpacho, "Gazpacho", 6m), BillLine(beers, "Cañas", 15m), BillLine(Guid.NewGuid(), "Pan", 2m, "Paid"),
        ]));
        Choose(charge, BillSplitMode.Items);
        Assert.False(charge.ConfirmCommand.CanExecute(null));

        charge.Lines[0].IsChosen = true;
        Assert.Equal("Cobrar 6,00 €", Plain(charge.ConfirmLabel));
        charge.Lines[1].IsChosen = true;
        Assert.Equal("Cobrar 20,00 €", Plain(charge.ConfirmLabel));
        Assert.False(charge.Lines[2].IsPayable);

        charge.Lines[1].IsChosen = false;
        await charge.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal([gazpacho], Assert.Single(sent).GetProperty("orderItemIds").EnumerateArray().Select(e => e.GetGuid()));
    }

    [AvaloniaFact]
    public async Task Trying_again_after_a_lost_answer_sends_the_same_charge()
    {
        var api = new StubApi();
        var fail = true;
        var sent = api.Capture(PayPath, () => fail ? StubApi.Status(HttpStatusCode.BadGateway) : Paid(21m));
        var charge = await OpenAsync(api, Bill());

        await charge.ConfirmCommand.ExecuteAsync(null);
        Assert.Contains("no se cobra dos veces", charge.Error);
        fail = false;
        await charge.ConfirmCommand.ExecuteAsync(null);

        Assert.True(charge.IsDone);
        Assert.Equal(2, sent.Count);
        Assert.Single(sent.Select(b => b.GetProperty("requestId").GetGuid()).Distinct());
    }

    [AvaloniaFact]
    public async Task A_bill_that_changed_is_shown_again_before_charging()
    {
        var api = new StubApi();
        api.On(PayPath, _ => Refused("bill.amount_changed"));
        var charge = await OpenAsync(api, Bill());
        api.OnData(BillPath, Bill(total: 25m));

        await charge.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("La cuenta ha cambiado. Revisa el importe.", charge.Error);
        Assert.Equal("Cobrar 25,00 €", Plain(charge.ConfirmLabel));
        Assert.False(charge.IsDone);
    }

    [AvaloniaFact]
    public async Task Everything_cannot_be_charged_while_a_phone_is_paying()
    {
        var charge = await OpenAsync(new StubApi(), Bill(reserved: 10m));

        Assert.False(charge.ConfirmCommand.CanExecute(null));
        Assert.Equal("Un cliente está pagando 10,00 € desde el móvil.", Plain(charge.ReservedText));
    }

    [AvaloniaFact]
    public async Task A_table_with_nothing_to_pay_says_so()
    {
        var charge = await OpenAsync(new StubApi(), Bill(total: 0, rounds: 0));

        Assert.Equal(WidgetLoadState.Empty, charge.State);
    }
}
