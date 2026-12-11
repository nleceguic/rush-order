using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.Views.Orders;
using RushOrder.Desktop.Core.Hubs;
using Xunit;
using static RushOrder.Desktop.Avalonia.Tests.Support.TestServices;
using static RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders.OrdersScreenData;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Orders;

public class OrdersViewModelTests
{
    private static async Task<OrdersViewModel> LoadedAsync(TestServices services)
    {
        var orders = services.Orders();
        await Eventually.UntilAsync(() => orders.State != WidgetLoadState.Loading);
        return orders;
    }

    private static TestServices Staff(string role = "Waiter") => new TestServices().SignedInAs(role);

    private static int[] Counts(OrdersViewModel orders) => [.. orders.Columns.Select(c => c.Count)];

    private static TestServices WithDetail(TestServices services, Guid id, string status, params object[] items)
    {
        services.Api.OnData($"api/v1/orders/{id}", new
        {
            id, orderNumber = "#2026-0851", restaurantId = RestaurantId, tableId = Mesa4, tableName = "Mesa 4",
            waiterId = (Guid?)null, waiterName = (string?)null, status, source = "QR", subtotal = 21m, taxAmount = 1.91m,
            discountAmount = 0m, tipAmount = 0m, total = 21m, currency = "EUR", notes = (string?)null,
            estimatedReadyAt = (DateTimeOffset?)null, cancellationReason = (string?)null, paidAt = (DateTimeOffset?)null,
            createdAt = Now, updatedAt = Now, items,
        });
        services.Api.OnData($"api/v1/orders/{id}/tracking", new
        {
            id,
            history = new[]
            {
                new { status = "Pending", changedAt = Now.AddMinutes(-3) },
                new { status = "Confirmed", changedAt = Now },
            },
        });
        return services;
    }

    [AvaloniaFact]
    public async Task Orders_sit_in_the_column_of_their_stage()
    {
        using var orders = await LoadedAsync(Staff().WithBoard(
            BoardOrder(Guid.NewGuid(), "Pending"), BoardOrder(Guid.NewGuid(), "Confirmed"),
            BoardOrder(Guid.NewGuid(), "Preparing"), BoardOrder(Guid.NewGuid(), "Served")));

        Assert.Equal(["Nuevos", "En cocina", "Listos para servir", "Servidos"], orders.Columns.Select(c => c.Title));
        Assert.Equal([2, 1, 0, 1], Counts(orders));
        Assert.True(orders.Columns[2].IsEmpty);
        Assert.Equal(["Enviar a cocina", "Marcar listo", "Cobrar"],
            orders.Columns.SelectMany(c => c.Cards).Select(c => c.ActionLabel).Distinct());
    }

    [AvaloniaFact]
    public async Task The_filter_splits_orders_from_the_QR_and_from_the_floor()
    {
        using var orders = await LoadedAsync(Staff().WithBoard(
            BoardOrder(Guid.NewGuid(), "Pending"), BoardOrder(Guid.NewGuid(), "Pending", "Manual")));

        orders.SelectedFilter = "Sala";
        Assert.Equal("Sala", Assert.Single(orders.Columns[0].Cards).SourceLabel);
        orders.SelectedFilter = "QR";
        Assert.Equal("QR", Assert.Single(orders.Columns[0].Cards).SourceLabel);
        Assert.Equal("Se actualiza en tiempo real · 1 llegó por QR en los últimos 5 min", orders.Summary);
    }

    [AvaloniaTheory]
    [InlineData("Pending", 3, "hace 3 min", false)]
    [InlineData("Preparing", 9, "9 min", false)]
    [InlineData("Preparing", 21, "21 min", true)]
    [InlineData("Ready", 21, "listo hace 21 min", false)]
    [InlineData("Served", 30, "servido 11:30", false)]
    public async Task A_card_says_how_long_its_stage_has_taken(string status, int minutes, string text, bool late)
    {
        using var orders = await LoadedAsync(Staff().WithBoard(BoardOrder(Guid.NewGuid(), status, minutesAgo: minutes)));

        var card = orders.Columns.SelectMany(c => c.Cards).Single();
        Assert.Equal((text, late), (card.TimeText, card.IsLate));
        Assert.Equal("22,50 €", Plain(card.TotalText));
    }

    [AvaloniaFact]
    public async Task Sending_a_new_order_to_the_kitchen_confirms_it_on_the_way()
    {
        var id = Guid.NewGuid();
        var services = Staff().WithBoard(BoardOrder(id, "Pending"));
        var sent = services.Api.Capture($"api/v1/orders/{id}/status", NoContent);
        using var orders = await LoadedAsync(services);

        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[0].Cards[0]);

        Assert.Equal(["Confirmed", "Preparing"], sent.Select(b => b.GetProperty("status").GetString()));
        Assert.Null(orders.ActionError);
    }

    [AvaloniaFact]
    public async Task A_step_someone_else_already_took_is_explained()
    {
        var id = Guid.NewGuid();
        var services = Staff().WithBoard(BoardOrder(id, "Ready"));
        services.Api.On($"api/v1/orders/{id}/status", _ => Refused("order.invalid_transition"));
        using var orders = await LoadedAsync(services);

        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[2].Cards[0]);

        Assert.Equal("Mesa 4: Alguien ya ha cambiado este pedido.", orders.ActionError);
        Assert.False(orders.Columns[2].Cards[0].IsBusy);
    }

    [AvaloniaFact]
    public async Task A_served_order_opens_the_bill_of_its_table()
    {
        var services = Staff().WithBoard(BoardOrder(Guid.NewGuid(), "Served"), BoardOrder(Guid.NewGuid(), "Preparing"));
        services.Api.OnData($"api/v1/tables/{Mesa4}/bill", Bill());
        using var orders = await LoadedAsync(services);

        await orders.AdvanceCommand.ExecuteAsync(orders.Columns[3].Cards[0]);
        await Eventually.UntilAsync(() => orders.Charge.State == WidgetLoadState.Ready);

        Assert.True(orders.Charge.IsOpen);
        Assert.Equal("Cobrar Mesa 4", orders.Charge.Title);
        Assert.Equal("Hay 1 ronda sin servir. Se cobra igual y sigue en el tablero hasta servirla.", orders.Charge.Warning);
    }

    [AvaloniaFact]
    public async Task An_order_arriving_reloads_the_board()
    {
        var services = Staff().WithBoard();
        using var orders = await LoadedAsync(services);
        services.WithBoard(BoardOrder(Guid.NewGuid(), "Pending"));

        await orders.OnOrderReceived(new OrderReceivedPayload(
            Guid.NewGuid(), "#1", RestaurantId, Mesa4, "Mesa 4", "Pending", "QR", [], 0, "EUR", null, Now));

        Assert.Equal([1, 0, 0, 0], Counts(orders));
    }

    [AvaloniaFact]
    public async Task An_order_arriving_sounds_on_the_board_but_not_elsewhere()
    {
        var services = Staff().WithBoard();
        services.Navigation.NavigateTo(Routes.Orders);
        using var orders = await LoadedAsync(services);
        var arrived = new OrderReceivedPayload(Guid.NewGuid(), "#1", RestaurantId, Mesa4, "Mesa 4", "Pending", "QR", [], 0, "EUR", null, Now);

        await orders.OnOrderReceived(arrived);
        services.Navigation.NavigateTo(Routes.Tables);
        await orders.OnOrderReceived(arrived);

        Assert.Equal([services.Preferences.Current.SoundVolume], services.Sound.Volumes);
    }

    [AvaloniaFact]
    public async Task Dishes_changing_on_another_terminal_reload_the_board()
    {
        var id = Guid.NewGuid();
        var services = Staff().WithBoard(BoardOrder(id, "Pending"));
        using var orders = await LoadedAsync(services);
        var requests = services.Api.Requests.Count(r => r.Path == "api/v1/orders/board");

        await orders.OnOrderItemsChanged(id.ToString());

        Assert.Equal(requests + 1, services.Api.Requests.Count(r => r.Path == "api/v1/orders/board"));
    }

    [AvaloniaFact]
    public async Task Each_visit_opens_what_it_asked_for_and_closes_the_rest()
    {
        var id = Guid.NewGuid();
        using var orders = await LoadedAsync(WithDetail(Staff().WithBoard(), id, "Pending", Item(Guid.NewGuid(), "Gazpacho")));

        (bool, bool, bool) Open() => (orders.NewOrder.IsOpen, orders.Detail.IsOpen, orders.Charge.IsOpen);

        orders.OnNavigatedTo(Routes.NewOrderParameter);
        Assert.Equal((true, false, false), Open());
        orders.OnNavigatedTo(id);
        Assert.Equal((false, true, false), Open());
        orders.OnNavigatedTo(new ChargeTable(Mesa4));
        Assert.Equal((false, false, true), Open());
        orders.OnNavigatedTo(new NewOrderForTable(Mesa4));
        Assert.Equal((true, false, false), Open());
    }

    [AvaloniaFact]
    public async Task A_waiter_edits_a_new_order_but_does_not_cancel_it()
    {
        Guid id = Guid.NewGuid(), keep = Guid.NewGuid(), drop = Guid.NewGuid();
        var services = WithDetail(Staff().WithBoard(), id, "Pending", Item(keep, "Gazpacho"), Item(drop, "Croquetas"));
        services.Api.On($"api/v1/orders/{id}/items/{drop}", _ => NoContent());
        using var orders = await LoadedAsync(services);
        orders.OnNavigatedTo(id);
        await Eventually.UntilAsync(() => orders.Detail.State == WidgetLoadState.Ready);

        Assert.Equal((true, false, true), (orders.Detail.CanEdit, orders.Detail.CanCancel, orders.Detail.CanCharge));
        Assert.Equal([("Recibido", "11:57"), ("Confirmado", "12:00")], orders.Detail.History.Select(h => (h.Label, h.Time)));

        WithDetail(services, id, "Pending", Item(keep, "Gazpacho"));
        await orders.Detail.RemoveCommand.ExecuteAsync(orders.Detail.Lines[1]);
        await Eventually.UntilAsync(() => orders.Detail.Lines.Count == 1);

        Assert.False(orders.Detail.Lines[0].CanRemove);
    }

    [AvaloniaFact]
    public async Task An_order_in_the_kitchen_is_read_only()
    {
        var id = Guid.NewGuid();
        using var orders = await LoadedAsync(WithDetail(
            Staff("Owner").WithBoard(), id, "Preparing", Item(Guid.NewGuid(), "Gazpacho"), Item(Guid.NewGuid(), "Caña")));
        orders.OnNavigatedTo(id);
        await Eventually.UntilAsync(() => orders.Detail.State == WidgetLoadState.Ready);

        Assert.False(orders.Detail.CanEdit || orders.Detail.CanCancel || orders.Detail.Lines.Any(l => l.CanRemove));
    }

    [AvaloniaFact]
    public async Task Cancelling_needs_a_reason()
    {
        var id = Guid.NewGuid();
        var services = WithDetail(Staff("Manager").WithBoard(), id, "Pending", Item(Guid.NewGuid(), "Gazpacho"));
        var sent = services.Api.Capture($"api/v1/orders/{id}/cancel", NoContent);
        using var orders = await LoadedAsync(services);
        orders.OnNavigatedTo(id);
        await Eventually.UntilAsync(() => orders.Detail.State == WidgetLoadState.Ready);

        orders.Detail.StartCancelCommand.Execute(null);
        Assert.False(orders.Detail.ConfirmCancelCommand.CanExecute(null));
        orders.Detail.Reason = " Pedido duplicado ";
        await orders.Detail.ConfirmCancelCommand.ExecuteAsync(null);

        Assert.Equal("Pedido duplicado", Assert.Single(sent).GetProperty("reason").GetString());
        Assert.False(orders.Detail.IsOpen);
    }

    [AvaloniaFact]
    public async Task A_board_that_cannot_load_offers_a_retry()
    {
        var services = Staff();
        services.Api.On("api/v1/orders/board", _ => StubApi.Status(HttpStatusCode.InternalServerError));
        using var orders = services.Orders();
        var window = new Window { Width = 1280, Height = 800, Content = new OrdersView { DataContext = orders } };
        window.Show();
        await Eventually.UntilAsync(() => orders.State == WidgetLoadState.Error);
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<OrdersView>().Single();
        Assert.True(view.FindControl<Button>("BoardRetry")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<ScrollViewer>("Board")!.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_screen_draws_the_cards_and_every_dialog()
    {
        var id = Guid.NewGuid();
        var services = WithDetail(Staff("Owner").WithBoard(BoardOrder(id, "Pending", notes: "Sin cebolla")), id, "Pending",
            Item(Guid.NewGuid(), "Gazpacho"), Item(Guid.NewGuid(), "Croquetas"));
        services.WithFloorPlan(FloorTable(Mesa4, "Mesa 4"));
        services.Api.OnData("api/v1/menu/categories", Array.Empty<object>());
        services.Api.OnData("api/v1/menu/products", Array.Empty<object>());
        services.Api.OnData($"api/v1/tables/{Mesa4}/bill", Bill(lines: [BillLine(Guid.NewGuid(), "Gazpacho", 21m)]));
        using var orders = await LoadedAsync(services);
        var window = new Window { Width = 1280, Height = 800, Content = new OrdersView { DataContext = orders } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        bool Shows(string text) => window.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.Text == text && t.IsEffectivelyVisible);
        bool Offers(string label) => window.GetVisualDescendants().OfType<Button>()
            .Any(b => Plain(b.Content as string) == label && b.IsEffectivelyVisible);

        Assert.True(Shows("Sin cebolla"));
        Assert.True(Offers("Enviar a cocina"));
        Assert.True(Shows("Nada por aquí"));

        orders.OnNavigatedTo(id);
        await Eventually.UntilAsync(() => orders.Detail.State == WidgetLoadState.Ready);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Offers("Cancelar pedido"));

        orders.OnNavigatedTo(new NewOrderForTable(Mesa4));
        await Eventually.UntilAsync(() => orders.NewOrder.State == WidgetLoadState.Ready);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Offers("Enviar pedido"));
        Assert.True(Shows("Comensales"));

        orders.OnNavigatedTo(new ChargeTable(Mesa4));
        await Eventually.UntilAsync(() => orders.Charge.State == WidgetLoadState.Ready);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Offers("Cobrar 21,00 €"));
        Assert.True(Shows("IVA (10 %)"));
        window.Close();
    }
}
