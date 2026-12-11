using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Settings;
using RushOrder.Desktop.Avalonia.Views.Settings;
using RushOrder.Desktop.Core.Printing;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders.OrdersScreenData;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Settings;

/// <summary>The terminal, its printers and the fiscal data, in Ajustes.</summary>
public sealed class TerminalSettingsTests : IDisposable
{
    private static readonly string FiscalPath = $"api/v1/restaurants/{TestServices.RestaurantId}/fiscal";
    private static readonly string TerminalPath = $"api/v1/terminals/{DemoTerminal.TerminalId}";

    private readonly KitchenHarness _harness = new();

    private StubApi Api => _harness.Api;

    private async Task<SettingsViewModel> OpenAsync(string role = "Owner")
    {
        _harness.Services.SignedInAs(role);
        Api.OnData(FiscalPath, new { legalName = (string?)null, taxId = (string?)null, fiscalAddress = (string?)null });
        var settings = await _harness.SettingsAsync();
        await Eventually.UntilAsync(() => settings.Fiscal.State != WidgetLoadState.Loading && settings.Printers.Printers[0].Installed.Count > 0);
        return settings;
    }

    [AvaloniaFact]
    public async Task Renaming_the_terminal_is_kept_for_the_sign_in_screen()
    {
        var terminal = (await OpenAsync()).Terminal;
        Assert.False(terminal.RenameCommand.CanExecute(null));
        var sent = Api.Capture(TerminalPath, () => StubApi.Data(new
        {
            id = DemoTerminal.TerminalId, restaurantId = DemoTerminal.RestaurantId, name = "Barra",
        }));

        terminal.Name = " Barra ";
        await terminal.RenameCommand.ExecuteAsync(null);

        Assert.Equal("Barra", sent.Single().GetProperty("name").GetString());
        Assert.Equal("Barra", _harness.Credentials.Stored!.TerminalName);
        Assert.Equal("Nombre guardado.", terminal.Message);
    }

    [AvaloniaFact]
    public async Task Revoking_asks_first_and_warns_of_what_is_not_sent()
    {
        var terminal = (await OpenAsync()).Terminal;
        _harness.Services.Connectivity.ReportApiUnreachable();
        await _harness.Services.Gateway().OpenTableAsync(Guid.NewGuid(), "Mesa 4", 2);
        Api.On(TerminalPath + "/revoke", _ => NoContent());

        terminal.StartRevokeCommand.Execute(null);
        Assert.Contains("Hay 1 cambio sin enviar", terminal.RevokeWarning);
        Assert.NotNull(_harness.Credentials.Stored);

        await terminal.ConfirmRevokeCommand.ExecuteAsync(null);
        Assert.Null(_harness.Credentials.Stored);
        Assert.False(_harness.Services.Session.IsAuthenticated);
    }

    [AvaloniaFact]
    public async Task A_revocation_the_API_refuses_leaves_the_terminal_paired()
    {
        var terminal = (await OpenAsync()).Terminal;
        Api.On(TerminalPath + "/revoke", _ => StubApi.Status(HttpStatusCode.Forbidden));

        await terminal.ConfirmRevokeCommand.ExecuteAsync(null);

        Assert.NotNull(_harness.Credentials.Stored);
        Assert.Equal("Tu usuario no puede hacer este cambio.", terminal.Error);
    }

    [AvaloniaFact]
    public async Task What_is_chosen_here_is_there_the_next_time()
    {
        var settings = await OpenAsync();
        settings.Terminal.SelectedIdle = settings.Terminal.IdleChoices.Single(c => c.Minutes == 30);
        Assert.Equal(["Tickets de caja", "Comandas: pedido completo", "Comandas: Caliente", "Comandas: Fría"],
            settings.Printers.Printers.Select(p => p.Title));
        var till = settings.Printers.Printers[0];
        till.Kind = PrinterEditViewModel.Kinds.Single(k => k.Kind == PrinterKind.System);
        till.Name = "EPSON TM-T20";
        var cold = settings.Printers.Printers[3];
        cold.Kind = PrinterEditViewModel.Kinds.Single(k => k.Kind == PrinterKind.Network);
        cold.Host = "192.168.1.50";
        cold.Paper = PrinterEditViewModel.Papers.Single(p => p.Columns == 32);

        var kept = _harness.NewPreferences().Current;

        Assert.Equal(30, kept.IdleMinutes);
        Assert.Equal(new PrinterConfig(PrinterKind.System, "EPSON TM-T20"), kept.TicketPrinter);
        Assert.Equal(new KitchenPrinter(KitchenHarness.Cold, new PrinterConfig(PrinterKind.Network, Host: "192.168.1.50", Columns: 32)),
            Assert.Single(kept.KitchenPrinters!));
    }

    [AvaloniaFact]
    public async Task The_print_test_needs_a_printer_and_says_how_it_went()
    {
        var printer = (await OpenAsync()).Printers.Printers[0];
        Assert.False(printer.TestCommand.CanExecute(null));

        printer.Kind = PrinterEditViewModel.Kinds.Single(k => k.Kind == PrinterKind.Network);
        printer.Host = "192.168.1.50";
        await printer.TestCommand.ExecuteAsync(null);
        Assert.Single(_harness.Services.PrintedPaper.Sent);
        Assert.StartsWith("Enviado", printer.TestMessage);

        _harness.Services.PrintedPaper.IsOff = true;
        await printer.TestCommand.ExecuteAsync(null);
        Assert.StartsWith("No responde", printer.TestMessage);
    }

    [AvaloniaFact]
    public async Task The_owner_fills_in_the_fiscal_data()
    {
        var fiscal = (await OpenAsync()).Fiscal;
        Assert.True(fiscal.IsMissing);
        await fiscal.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Rellena", fiscal.Error);

        (fiscal.LegalName, fiscal.TaxId, fiscal.FiscalAddress) = ("Bar, S.L.", "B00000000", "Calle 1");
        Api.On(FiscalPath, _ => StubApi.Status(HttpStatusCode.BadRequest));
        await fiscal.SaveCommand.ExecuteAsync(null);
        Assert.Equal("El NIF no es válido. Revísalo.", fiscal.Error);

        Api.OnData(FiscalPath, new { legalName = "Bar, S.L.", taxId = "B12345674", fiscalAddress = "Calle 1" });
        await fiscal.SaveCommand.ExecuteAsync(null);
        Assert.Equal((false, "B12345674", (string?)null), (fiscal.IsMissing, fiscal.TaxId, fiscal.Error));
    }

    [AvaloniaFact]
    public async Task The_manager_only_reads_it()
    {
        var fiscal = (await OpenAsync("Manager")).Fiscal;

        Assert.False(fiscal.CanEdit);
        Assert.False(fiscal.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Every_section_is_on_the_screen()
    {
        var view = new SettingsView { DataContext = await OpenAsync() };
        var window = new Window { Width = 1280, Height = 4000, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        string[] parts = ["VersionText", "PrinterList", "LegalNameBox"];
        Assert.All(parts, name => Assert.True(
            view.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible), name));
        window.Close();
    }

    public void Dispose() => _harness.Dispose();
}
