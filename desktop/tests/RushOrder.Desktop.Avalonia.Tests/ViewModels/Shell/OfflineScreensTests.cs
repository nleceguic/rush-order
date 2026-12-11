using System.Net;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.Views.Shell;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Terminals;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders.OrdersScreenData;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Shell;

/// <summary>What people see without the network, and when it comes back.</summary>
public class OfflineScreensTests
{
    private static readonly PrinterConfig Printer = new(PrinterKind.Network, Host: "10.0.0.5");

    private static TestServices Staff() => new TestServices().SignedInAs("Waiter");

    private static void GoOffline(TestServices services)
    {
        services.Api.Unreachable = true;
        services.Connectivity.ReportApiUnreachable();
    }

    private static async Task<OrdersViewModel> BoardAsync(TestServices services)
    {
        var orders = services.Orders();
        await Eventually.UntilAsync(() => orders.State != WidgetLoadState.Loading);
        return orders;
    }

    private static PendingChange Conflict(ConflictKind kind, OrderStatus to = OrderStatus.Served, OrderStatus? server = null) =>
        new(Guid.NewGuid(), TestServices.RestaurantId, PendingKind.ChangeStatus, Guid.NewGuid(), "Mesa 4 · #0851", TestServices.Now)
        {
            From = OrderStatus.Ready, To = to, Conflict = new PendingConflict(kind, server),
        };

    [AvaloniaFact]
    public async Task Offline_the_board_goes_on_and_marks_what_is_not_sent()
    {
        var id = Guid.NewGuid();
        var services = Staff().WithBoard(BoardOrder(id, "Ready"));
        using var orders = await BoardAsync(services);
        GoOffline(services);

        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[2].Cards.Single());

        var card = Assert.Single(orders.Columns[3].Cards);
        Assert.Equal((id, true), (card.Id, card.IsUnsent));
        Assert.Null(orders.ActionError);
        Assert.StartsWith("Sin conexión", orders.Summary);
    }

    [AvaloniaFact]
    public async Task The_sidebar_counts_what_is_pending()
    {
        var services = Staff();
        using var sidebar = new ConnectivityStatusViewModel(services.Connectivity, services.Queue, services.Time);
        GoOffline(services);
        await services.Gateway().OpenTableAsync(Mesa4, "Mesa 4", 2);
        sidebar.Render();
        Assert.Equal("Sin conexión · 1 cambio pendiente", sidebar.Label);

        await services.Gateway().OpenTableAsync(Guid.NewGuid(), "Mesa 5", 2);
        sidebar.Render();
        Assert.Equal("Sin conexión · 2 cambios pendientes", sidebar.Label);

        services.Queue.Add(Conflict(ConflictKind.OrderPaid));
        sidebar.Render();
        Assert.Equal("Revisar 1 cambio", sidebar.ReviewLabel);
    }

    [AvaloniaFact]
    public void A_cancelled_order_can_only_be_left_as_the_server_has_it()
    {
        var services = Staff();
        GoOffline(services);
        using var dialog = new ConflictDialogViewModel(services.Queue, services.Time);
        var change = Conflict(ConflictKind.OrderCancelled, server: OrderStatus.Cancelled);

        services.Queue.Add(change);
        Dispatcher.UIThread.RunJobs();

        Assert.True(dialog.IsOpen);
        Assert.Equal("Mesa 4 · #0851: elige qué se queda", dialog.Title);
        Assert.Equal(("Servido, a las 12:00.", "Cancelado.", false), (dialog.Mine, dialog.Theirs, dialog.CanInsist));

        dialog.DiscardCommand.Execute(null);
        Assert.False(dialog.IsOpen);
        Assert.Empty(services.Queue.Pending);
    }

    [AvaloniaFact]
    public void Conflicts_are_asked_one_at_a_time_and_can_wait()
    {
        var services = Staff();
        GoOffline(services);
        using var dialog = new ConflictDialogViewModel(services.Queue, services.Time);
        services.Queue.Add(Conflict(ConflictKind.OrderRecalled, server: OrderStatus.Preparing));
        services.Queue.Add(Conflict(ConflictKind.OrderPaid, server: OrderStatus.Paid));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("En cocina: ha vuelto a cocina.", true, "Queda otro cambio por revisar."), (dialog.Theirs, dialog.CanInsist, dialog.More));

        dialog.LaterCommand.Execute(null);
        Assert.False(dialog.IsOpen);
        dialog.ReviewCommand.Execute(null);
        Assert.True(dialog.IsOpen);

        dialog.InsistCommand.Execute(null);
        Assert.Equal(("La cuenta ya está cobrada.", null), (dialog.Theirs, dialog.More));
        Assert.True(services.Queue.Pending[0].Forced);
    }

    [AvaloniaFact]
    public async Task A_shift_is_not_closed_for_inactivity_without_the_network()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Waiter);
        var connectivity = app.Services.GetRequiredService<ConnectivityService>();
        app.Services.GetRequiredService<TerminalPreferencesStore>().Save(new TerminalPreferences(IdleMinutes: 5));
        var workspace = app.Workspace;

        connectivity.ReportApiUnreachable();
        app.Time.Advance(TimeSpan.FromMinutes(6));
        workspace.CheckIdle();
        Assert.Same(workspace, app.Shell.Current);

        connectivity.ReportApiReachable(synced: false);
        app.Time.Advance(TimeSpan.FromMinutes(4));
        workspace.CheckIdle();
        Assert.Same(workspace, app.Shell.Current);

        app.Time.Advance(TimeSpan.FromMinutes(1));
        workspace.CheckIdle();
        Assert.NotSame(workspace, app.Shell.Current);
    }

    [AvaloniaFact]
    public async Task Taking_the_pairing_away_leads_to_pairing_again()
    {
        using var app = new ShellHarness();
        await app.SignInAsync(DemoTerminal.Owner);

        app.Store.Clear();
        app.Session.SignOut();
        Dispatcher.UIThread.RunJobs();

        Assert.IsType<Avalonia.ViewModels.Access.PairingViewModel>(app.Shell.Current);
    }

    // ── Printing ─────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Sending_to_the_kitchen_prints_the_slip_once_even_offline()
    {
        var services = Staff().WithBoard(BoardOrder(Guid.NewGuid(), "Pending"));
        services.Preferences.Save(services.Preferences.Current with { KitchenPrinters = [new(null, Printer)] });
        using var orders = await BoardAsync(services);
        GoOffline(services);

        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[0].Cards.Single());
        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[1].Cards.Single());

        Assert.Single(services.PrintedPaper.Sent);
    }

    [AvaloniaFact]
    public async Task A_dead_kitchen_printer_is_said_and_the_order_goes_on()
    {
        var id = Guid.NewGuid();
        var services = Staff().WithBoard(BoardOrder(id, "Pending"));
        services.Api.On($"api/v1/orders/{id}/status", _ => NoContent());
        services.Preferences.Save(services.Preferences.Current with { KitchenPrinters = [new(null, Printer)] });
        services.PrintedPaper.IsOff = true;
        using var orders = await BoardAsync(services);

        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[0].Cards.Single());
        await Eventually.UntilAsync(() => orders.ActionError is not null);

        Assert.StartsWith("Mesa 4: no se ha podido imprimir la comanda", orders.ActionError);
    }

    private static async Task<ChargeDialogViewModel> ChargedAsync(TestServices services, string? ticketNumber)
    {
        var payment = Guid.NewGuid();
        services.Api.OnData($"api/v1/tables/{Mesa4}/bill", Bill());
        services.Api.OnData($"api/v1/tables/{Mesa4}/bill/till-payments", new
        {
            paymentId = payment, amount = 21m, tipAmount = 0m, chargedAmount = 21m, remaining = 0m, isSettled = true, ticketNumber,
        });
        services.Api.OnData($"api/v1/payments/{payment}/ticket", new
        {
            restaurantName = "El Rincón", restaurantPhone = "", paidAt = TestServices.Now, items = Array.Empty<object>(),
            taxableBase = 19.09m, taxAmount = 1.91m, taxRate = 0.1m, discountAmount = 0m, tipAmount = 0m, total = 21m, currency = "EUR",
            ticket = new { number = ticketNumber, legalName = "L", taxId = "B12345674", fiscalAddress = "C", tableName = "Mesa 4", method = "Efectivo" },
        });
        services.Api.On($"api/v1/payments/{payment}/ticket.pdf", _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent("%PDF-1.7"u8.ToArray()),
        });
        var charge = new ChargeDialogViewModel(services.TablesClient(), services.Printer(), _ => 0);
        charge.Show(Mesa4);
        await Eventually.UntilAsync(() => charge.State != WidgetLoadState.Loading);
        await charge.ConfirmCommand.ExecuteAsync(null);
        await Eventually.UntilAsync(() => !charge.IsPrinting);
        Assert.True(charge.IsDone);
        return charge;
    }

    [AvaloniaFact]
    public async Task Charging_prints_the_ticket_and_the_next_one_is_a_copy()
    {
        var services = Staff();
        services.Preferences.Save(services.Preferences.Current with { TicketPrinter = Printer });
        var charge = await ChargedAsync(services, "T-2026-000001");
        Assert.Equal(("Ticket impreso.", "Imprimir copia"), (charge.TicketMessage, charge.PrintLabel));

        await charge.PrintTicketCommand.ExecuteAsync(null);

        Assert.Equal([false, true], services.PrintedPaper.Sent.Select(s => s.Data.AsSpan().IndexOf("COPIA"u8) >= 0));
    }

    [AvaloniaFact]
    public async Task Without_a_printer_the_ticket_is_a_PDF()
    {
        var services = Staff();
        var charge = await ChargedAsync(services, "T-2026-000001");
        Assert.Equal((true, false), (charge.HasTicket, charge.CanPrintTicket));

        await charge.OpenTicketCommand.ExecuteAsync(null);

        Assert.Equal("%PDF", File.ReadAllText(Assert.Single(services.Opened.Paths))[..4]);
    }

    [AvaloniaFact]
    public async Task A_dead_till_printer_does_not_undo_the_charge()
    {
        var services = Staff();
        services.Preferences.Save(services.Preferences.Current with { TicketPrinter = Printer });
        services.PrintedPaper.IsOff = true;

        var charge = await ChargedAsync(services, "T-2026-000001");

        Assert.Equal("No se ha podido imprimir el ticket. El cobro está guardado.", charge.TicketMessage);
        Assert.Equal("Imprimir ticket", charge.PrintLabel);
    }

    [AvaloniaFact]
    public async Task Without_fiscal_data_it_says_why_there_is_no_ticket()
    {
        var charge = await ChargedAsync(Staff(), null);

        Assert.False(charge.HasTicket);
        Assert.Contains("datos fiscales", charge.TicketMessage);
    }

    [AvaloniaFact]
    public void The_dialog_shows_both_versions()
    {
        var services = Staff();
        GoOffline(services);
        using var model = new ConflictDialogViewModel(services.Queue, services.Time);
        services.Queue.Add(Conflict(ConflictKind.OrderPaid, server: OrderStatus.Paid));
        Dispatcher.UIThread.RunJobs();

        var window = new global::Avalonia.Controls.Window { Width = 1280, Height = 800, Content = new ConflictDialog { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.IsVisible);
        window.Close();
    }
}
