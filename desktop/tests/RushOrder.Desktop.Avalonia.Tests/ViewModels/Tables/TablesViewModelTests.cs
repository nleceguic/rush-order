using System.Net;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.ViewModels.Tables;
using RushOrder.Desktop.Avalonia.Views.Tables;
using RushOrder.Desktop.Core.Tables;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.TestServices;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Tables;

public class TablesViewModelTests
{
    private static readonly Guid Mesa1 = Guid.NewGuid();
    private static readonly Guid Mesa2 = Guid.NewGuid();
    private static readonly Guid Mesa3 = Guid.NewGuid();
    private static readonly Guid Mesa6 = Guid.NewGuid();
    private static readonly Guid Mesa7 = Guid.NewGuid();
    private static readonly Guid Mesa10 = Guid.NewGuid();
    private static readonly Guid Terraza = Guid.NewGuid();

    /// <summary>A small Salón like the design's, plus one table on the terrace.</summary>
    private static TestServices Room(string role = "Waiter") => new TestServices()
        .SignedInAs(role)
        .WithFloorPlan(
            FloorTable(Mesa1, "Mesa 1", x: 60, y: 80, capacity: 2),
            FloorTable(Mesa2, "Mesa 2", "Occupied", x: 200, y: 80, guests: 2, occupiedSince: Now.AddMinutes(-38)),
            FloorTable(Mesa3, "Mesa 3", "Reserved", x: 340, y: 80, nextReservationAt: Now.AddMinutes(45)),
            FloorTable(Mesa6, "Mesa 6", "Cleaning", x: 260, y: 272, capacity: 6, width: 140, height: 108),
            FloorTable(Mesa7, "Mesa 7", "Occupied", x: 460, y: 272, billRequested: true, guests: 4,
                occupiedSince: Now.AddMinutes(-64), width: 140, height: 108),
            FloorTable(Mesa10, "Mesa 10", x: 300, y: 476, shape: "Round", width: 110, height: 108),
            FloorTable(Terraza, "Mesa 13", "Occupied", zone: "Terraza", x: 60, y: 80))
        .WithReservations(
            Booking(Now.AddMinutes(30)), Booking(Now.AddMinutes(45)), Booking(Now.AddMinutes(90)),
            Booking(Now.AddMinutes(20), "Cancelled"));

    private static object Booking(DateTimeOffset at, string status = "Confirmed") => new
    {
        id = Guid.NewGuid(), tableId = (Guid?)null, guestName = "Elena", partySize = 4, reservedAt = at, status,
        notes = (string?)null,
    };

    private static object Summary(Guid id, string name, string status, bool billRequested = false, decimal total = 0,
        int? guests = null, DateTimeOffset? since = null, string? waiter = null, params object[] orders) => new
    {
        id, name, capacity = 4, zone = "Salón", status, guestCount = guests, occupiedSince = since,
        waiterName = waiter, billRequested, orders, total, currency = "EUR",
    };

    private static object Round(Guid id, params (int Qty, string Name, decimal Line)[] items) =>
        Round(id, "Served", isPaid: false, items);

    private static object Round(Guid id, string status, bool isPaid, params (int Qty, string Name, decimal Line)[] items) => new
    {
        id, orderNumber = "#2026-0007", status, isPaid, total = items.Sum(i => i.Line), currency = "EUR",
        createdAt = Now.AddMinutes(-30),
        items = items.Select(i => new
        {
            id = Guid.NewGuid(), productId = Guid.NewGuid(), name = i.Name, unitPrice = i.Line / i.Qty,
            currency = "EUR", quantity = i.Qty, notes = (string?)null, modifiers = Array.Empty<string>(), lineTotal = i.Line,
        }).ToArray(),
    };

    private static int Calls(TestServices services, string path) => services.Api.Requests.Count(r => r.Path == path);

    private static async Task<TablesViewModel> LoadedAsync(TestServices services)
    {
        var tables = services.Tables(services.Realtime());
        await Eventually.UntilAsync(() => tables.State != WidgetLoadState.Loading);
        return tables;
    }

    private static TableItemViewModel Table(TablesViewModel tables, Guid id) => tables.VisibleTables.Single(t => t.Id == id);

    [AvaloniaFact]
    public async Task The_header_counts_occupied_tables_and_bookings_in_the_next_hour()
    {
        using var tables = await LoadedAsync(Room());

        Assert.Equal(WidgetLoadState.Ready, tables.State);
        Assert.Equal("3 de 7 ocupadas · 2 reservas en la próxima hora", tables.Summary);
    }

    [AvaloniaFact]
    public async Task Zones_come_from_the_tables_and_the_legend_counts_the_zone_shown()
    {
        using var tables = await LoadedAsync(Room());

        Assert.Equal(["Salón", "Terraza"], tables.Zones);
        Assert.Equal("Salón", tables.SelectedZone);
        Assert.Equal(6, tables.VisibleTables.Count);
        Assert.Equal([2, 1, 1, 1, 1], tables.Legend.Select(l => l.Count));
        Assert.Equal(["Libre", "Ocupada", "Pide la cuenta", "Reservada", "Por limpiar"], tables.Legend.Select(l => l.Label));

        tables.SelectedZone = "Terraza";

        Assert.Equal([Terraza], tables.VisibleTables.Select(t => t.Id));
        Assert.Equal([0, 1, 0, 0, 0], tables.Legend.Select(l => l.Count));
    }

    [AvaloniaFact]
    public async Task Each_table_shows_its_number_and_the_figure_its_state_calls_for()
    {
        using var tables = await LoadedAsync(Room());

        Assert.Equal(("1", "2 pax"), (Table(tables, Mesa1).Number, Table(tables, Mesa1).Detail));
        Assert.Equal("38 min", Table(tables, Mesa2).Detail);
        Assert.Equal("12:45", Table(tables, Mesa3).Detail);
        Assert.Equal("", Table(tables, Mesa6).Detail);
        Assert.Equal("1 h 04", Table(tables, Mesa7).Detail);
        Assert.Equal(StatusKind.BillRequested, Table(tables, Mesa7).Kind);
        Assert.True(Table(tables, Mesa10).IsRound);
        Assert.Equal("Mesa 7, Pide la cuenta, 1 h 04", Table(tables, Mesa7).AccessibleName);
    }

    [AvaloniaFact]
    public async Task A_table_that_paid_before_its_food_came_shows_the_round_and_has_nothing_to_charge()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa7}/summary", Summary(Mesa7, "Mesa 7", "Occupied", billRequested: true,
            total: 0m, guests: 2, since: Now.AddMinutes(-20),
            orders: Round(Guid.NewGuid(), "Confirmed", isPaid: true, (2, "Croquetas de jamón ibérico", 17m))));
        using var tables = await LoadedAsync(services);

        tables.SelectCommand.Execute(Table(tables, Mesa7));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);

        var detail = tables.Detail;
        Assert.True(detail.HasOrder);
        Assert.Equal(["Croquetas de jamón ibérico"], detail.Lines.Select(l => l.Name));
        Assert.Equal("Pagado", detail.TotalText);
        Assert.Equal(TablePrimaryAction.ViewOrder, detail.PrimaryAction);
    }

    [AvaloniaFact]
    public async Task A_table_asking_for_the_bill_shows_its_dishes_and_offers_to_charge_the_total()
    {
        var services = Room();
        var orderId = Guid.NewGuid();
        services.Api.OnData($"api/v1/tables/{Mesa7}/summary", Summary(Mesa7, "Mesa 7", "Occupied", billRequested: true,
            total: 52.5m, guests: 4, since: Now.AddMinutes(-64), waiter: "Miguel López",
            orders: Round(orderId, (2, "Croquetas de jamón ibérico", 17m), (1, "Tabla de ibéricos", 18m), (3, "Copa de vino tinto", 17.5m))));
        using var tables = await LoadedAsync(services);

        tables.SelectCommand.Execute(Table(tables, Mesa7));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);

        var detail = tables.Detail;
        Assert.True(Table(tables, Mesa7).IsSelected);
        Assert.Equal("Mesa 7", detail.Title);
        Assert.Equal("Pide la cuenta", detail.StateLabel);
        Assert.Equal("4 comensales · sentados a las 10:56 · Miguel L.", detail.Meta);
        Assert.Equal(["2×", "1×", "3×"], detail.Lines.Select(l => l.Quantity));
        Assert.Equal("17,00 €", detail.Lines[0].Price.Replace(' ', ' '));
        Assert.Equal("Cobrar 52,50 €", detail.PrimaryLabel.Replace(' ', ' '));
        Assert.True(detail.ShowsTableActions);

        await tables.PrimaryCommand.ExecuteAsync(null);

        Assert.Equal(Routes.Orders, services.Navigation.CurrentRoute);
        Assert.Equal(new ChargeTable(Mesa7), Assert.IsType<PlaceholderViewModel>(services.Navigation.CurrentViewModel).Parameter);
    }

    [AvaloniaFact]
    public async Task A_free_table_explains_there_is_no_bill_and_opens_with_the_guests_asked_for()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa1}/summary", Summary(Mesa1, "Mesa 1", "Free"));
        string? body = null;
        services.Api.On($"api/v1/tables/{Mesa1}/open", r =>
        {
            body = r.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa1));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);

        Assert.False(tables.Detail.HasOrder);
        Assert.Equal("Sin pedido abierto", tables.Detail.EmptyTitle);
        Assert.Equal("Capacidad 4 · zona Salón", tables.Detail.Meta);
        Assert.Equal("Abrir mesa", tables.Detail.PrimaryLabel);
        Assert.False(tables.Detail.ShowsTableActions);

        await tables.PrimaryCommand.ExecuteAsync(null);
        Assert.True(tables.OpenDialog.IsOpen);
        Assert.Equal(2, tables.OpenDialog.Guests);
        tables.OpenDialog.MoreCommand.Execute(null);
        var plans = Calls(services, "api/v1/tables/floorplan");
        await tables.OpenDialog.ConfirmCommand.ExecuteAsync(null);

        Assert.False(tables.OpenDialog.IsOpen);
        Assert.Equal(3, JsonDocument.Parse(body!).RootElement.GetProperty("guestCount").GetInt32());
        Assert.True(Calls(services, "api/v1/tables/floorplan") > plans);
    }

    [AvaloniaFact]
    public async Task Opening_a_table_someone_else_just_took_says_so_and_keeps_the_dialog()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa1}/summary", Summary(Mesa1, "Mesa 1", "Free"));
        services.Api.On($"api/v1/tables/{Mesa1}/open", _ => StubApi.Status(HttpStatusCode.UnprocessableEntity, "Table is not free."));
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa1));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);

        await tables.PrimaryCommand.ExecuteAsync(null);
        await tables.OpenDialog.ConfirmCommand.ExecuteAsync(null);

        Assert.True(tables.OpenDialog.IsOpen);
        Assert.Equal("La mesa ya no está libre.", tables.OpenDialog.Error);
    }

    [AvaloniaFact]
    public async Task A_table_waiting_for_cleaning_is_marked_clean()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa6}/summary", Summary(Mesa6, "Mesa 6", "Cleaning"));
        services.Api.On($"api/v1/tables/{Mesa6}/clean", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa6));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);

        Assert.Equal("Marcar limpia", tables.Detail.PrimaryLabel);
        Assert.Equal("Por limpiar", tables.Detail.StateLabel);
        await tables.PrimaryCommand.ExecuteAsync(null);

        Assert.Equal(1, Calls(services, $"api/v1/tables/{Mesa6}/clean"));
        Assert.Null(tables.ActionError);
    }

    [AvaloniaFact]
    public async Task Moving_offers_only_free_tables_and_selects_the_new_one()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa2}/summary", Summary(Mesa2, "Mesa 2", "Occupied", guests: 2));
        services.Api.OnData($"api/v1/tables/{Mesa10}/summary", Summary(Mesa10, "Mesa 10", "Occupied", guests: 2));
        string? body = null;
        services.Api.On($"api/v1/tables/{Mesa2}/move", r =>
        {
            body = r.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa2));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);

        tables.MoveCommand.Execute(null);
        Assert.Equal(["Mesa 1", "Mesa 10"], tables.MoveDialog.Options.Select(o => o.Name));
        Assert.False(tables.MoveDialog.ConfirmCommand.CanExecute(null));
        tables.MoveDialog.Target = tables.MoveDialog.Options[1];
        await tables.MoveDialog.ConfirmCommand.ExecuteAsync(null);

        Assert.False(tables.MoveDialog.IsOpen);
        Assert.Equal(Mesa10, JsonDocument.Parse(body!).RootElement.GetProperty("targetTableId").GetGuid());
        Assert.Equal(Mesa10, tables.Selected?.Id);
    }

    [AvaloniaFact]
    public async Task Moving_to_another_zone_shows_that_zone()
    {
        var services = Room().WithFloorPlan(
            FloorTable(Mesa2, "Mesa 2", "Occupied", guests: 2), FloorTable(Terraza, "Mesa 13", zone: "Terraza"));
        services.Api.OnData($"api/v1/tables/{Mesa2}/summary", Summary(Mesa2, "Mesa 2", "Occupied", guests: 2));
        services.Api.On($"api/v1/tables/{Mesa2}/move", _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa2));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);
        Assert.Equal(TablePrimaryAction.AddDishes, tables.Detail.PrimaryAction);
        Assert.False(tables.Detail.ShowsAddDishes);

        tables.MoveCommand.Execute(null);
        tables.MoveDialog.Target = tables.MoveDialog.Options.Single();
        await tables.MoveDialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Terraza", tables.SelectedZone);
        Assert.Equal(Terraza, tables.Selected?.Id);
    }

    [AvaloniaFact]
    public async Task Add_dishes_opens_the_orders_screen_for_the_table()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa2}/summary", Summary(Mesa2, "Mesa 2", "Occupied", guests: 2));
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa2));

        tables.AddDishesCommand.Execute(null);

        Assert.Equal(new NewOrderForTable(Mesa2),
            Assert.IsType<PlaceholderViewModel>(services.Navigation.CurrentViewModel).Parameter);
    }

    [AvaloniaFact]
    public async Task A_table_change_from_another_terminal_reloads_the_plan_and_the_detail()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa1}/summary", Summary(Mesa1, "Mesa 1", "Free"));
        using var tables = await LoadedAsync(services);
        tables.SelectCommand.Execute(Table(tables, Mesa1));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);
        var plans = Calls(services, "api/v1/tables/floorplan");
        var details = Calls(services, $"api/v1/tables/{Mesa1}/summary");

        services.WithFloorPlan(FloorTable(Mesa1, "Mesa 1", "Occupied", x: 60, y: 80, guests: 2, occupiedSince: Now));
        await tables.OnTableStatusChanged(Mesa1.ToString(), "Occupied");

        Assert.Equal(plans + 1, Calls(services, "api/v1/tables/floorplan"));
        Assert.Equal(details + 1, Calls(services, $"api/v1/tables/{Mesa1}/summary"));
        var mesa1 = Assert.Single(tables.VisibleTables);
        Assert.Same(tables.Selected, mesa1);
        Assert.Equal(StatusKind.Occupied, mesa1.Kind);
        Assert.Equal([0, 1, 0, 0, 0], tables.Legend.Select(l => l.Count));
    }

    [AvaloniaFact]
    public async Task Arrow_keys_move_to_the_nearest_table_in_that_direction()
    {
        using var tables = await LoadedAsync(Room());
        var mesa1 = Table(tables, Mesa1);

        Assert.Same(mesa1, tables.Neighbour(null, Key.Right));
        Assert.Equal(Mesa2, tables.Neighbour(mesa1, Key.Right)?.Id);
        Assert.Equal(Mesa3, tables.Neighbour(Table(tables, Mesa2), Key.Right)?.Id);
        Assert.Null(tables.Neighbour(mesa1, Key.Left));
        Assert.Equal(Mesa6, tables.Neighbour(Table(tables, Mesa2), Key.Down)?.Id);
        Assert.Equal(Mesa10, tables.Neighbour(Table(tables, Mesa6), Key.Down)?.Id);
        Assert.Equal(Mesa3, tables.Neighbour(Table(tables, Mesa6), Key.Up)?.Id);
    }

    [AvaloniaFact]
    public async Task Opening_the_screen_on_a_table_selects_it_in_its_zone()
    {
        using var tables = await LoadedAsync(Room());

        tables.OnNavigatedTo(Terraza);

        Assert.Equal("Terraza", tables.SelectedZone);
        Assert.Equal(Terraza, tables.Selected?.Id);
    }

    [AvaloniaFact]
    public async Task Waiters_cannot_edit_the_plan()
    {
        using var tables = await LoadedAsync(Room("Waiter"));

        Assert.False(tables.CanEdit);
        Assert.False(tables.StartEditCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task A_manager_saves_only_the_tables_that_changed()
    {
        var services = Room("Manager");
        string? body = null;
        services.Api.On("api/v1/tables/layout", r =>
        {
            body = r.Content!.ReadAsStringAsync().Result;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        using var tables = await LoadedAsync(services);
        tables.StartEditCommand.Execute(null);
        var mesa1 = Table(tables, Mesa1);
        tables.SelectCommand.Execute(mesa1);

        mesa1.MoveTo(103, 165);
        mesa1.ResizeTo(130, 20);
        tables.ToggleShapeCommand.Execute(null);
        Assert.True(tables.HasLayoutChanges);
        await tables.SaveLayoutCommand.ExecuteAsync(null);

        var request = JsonDocument.Parse(body!).RootElement;
        Assert.Equal(RestaurantId, request.GetProperty("restaurantId").GetGuid());
        var saved = Assert.Single(request.GetProperty("tables").EnumerateArray());
        Assert.Equal(Mesa1, saved.GetProperty("id").GetGuid());
        Assert.Equal(104, saved.GetProperty("x").GetDouble());
        Assert.Equal(168, saved.GetProperty("y").GetDouble());
        Assert.Equal(128, saved.GetProperty("width").GetDouble());
        Assert.Equal(FloorPlanLimits.MinSize, saved.GetProperty("height").GetDouble());
        Assert.Equal("Round", saved.GetProperty("shape").GetString());
        Assert.False(tables.IsEditing);
        Assert.False(tables.HasLayoutChanges);
    }

    [AvaloniaFact]
    public async Task Cancelling_an_edit_puts_every_table_back()
    {
        using var tables = await LoadedAsync(Room("Owner"));
        tables.StartEditCommand.Execute(null);
        var mesa1 = Table(tables, Mesa1);

        mesa1.MoveTo(400, 400);
        tables.CancelEditCommand.Execute(null);

        Assert.Equal((60d, 80d), (mesa1.X, mesa1.Y));
        Assert.False(tables.IsEditing);
    }

    [AvaloniaFact]
    public async Task A_plan_that_cannot_load_shows_the_error_with_a_retry()
    {
        var services = Room();
        services.Api.On("api/v1/tables/floorplan", _ => StubApi.Status(HttpStatusCode.InternalServerError));
        using var tables = services.Tables(services.Realtime());
        var window = new Window { Width = 1440, Height = 960, Content = new TablesView { DataContext = tables } };
        window.Show();

        await Eventually.UntilAsync(() => tables.State == WidgetLoadState.Error);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<TablesView>().Single();
        Assert.True(view.FindControl<Button>("PlanRetry")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<ScrollViewer>("PlanScroll")!.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_plan_draws_the_tables_of_the_zone_and_the_selected_table_detail()
    {
        var services = Room();
        services.Api.OnData($"api/v1/tables/{Mesa7}/summary", Summary(Mesa7, "Mesa 7", "Occupied", billRequested: true,
            total: 17m, guests: 4, orders: Round(Guid.NewGuid(), (2, "Croquetas", 17m))));
        using var tables = services.Tables(services.Realtime());
        var window = new Window { Width = 1440, Height = 960, Content = new TablesView { DataContext = tables } };
        window.Show();
        await Eventually.UntilAsync(() => tables.State == WidgetLoadState.Ready);
        tables.SelectCommand.Execute(Table(tables, Mesa7));
        await Eventually.UntilAsync(() => tables.Detail.State == WidgetLoadState.Ready);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<TablesView>().Single();
        var buttons = view.FindControl<ItemsControl>("PlanItems")!.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(6, buttons.Count);
        Assert.Contains(buttons, b => AutomationName(b) == "Mesa 7, Pide la cuenta, 1 h 04");
        Assert.Equal("Mesa 7", view.FindControl<TextBlock>("DetailTitle")!.Text);
        Assert.Equal("Cobrar 17,00 €", view.FindControl<Button>("PrimaryAction")!.Content!.ToString()!.Replace(' ', ' '));
        Assert.True(view.FindControl<Button>("MoveAction")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<Button>("EditButton")!.IsVisible);
        window.Close();
    }

    private static string? AutomationName(Control control) =>
        global::Avalonia.Automation.AutomationProperties.GetName(control);
}
