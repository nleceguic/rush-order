using Avalonia.Threading;
using RushOrder.Desktop.Avalonia.Audio;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Orders;

/// <summary>The Pedidos screen: every open order in four columns, and the dialogs to look at one,
/// take a new one and charge a table. Hub events reload the board; a slower periodic refresh
/// catches anything the hub missed.</summary>
public sealed partial class OrdersViewModel : WidgetViewModelBase, INavigationTarget, IDisposable
{
    public static readonly TimeSpan FallbackRefresh = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RecentWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ClockTick = TimeSpan.FromSeconds(1);
    private const string AllSources = "Todos";

    private readonly RestaurantGateway _gateway;
    private readonly TicketPrinter _printer;
    private readonly RealtimeService _realtime;
    private readonly TimeProvider _time;
    private readonly INavigationService _nav;
    private readonly TerminalPreferencesStore _preferences;
    private readonly INotificationSound _sound;
    private readonly ITimer _clock;
    private readonly ITimer _fallback;
    private OrderBoardDto _board = new(0, []);
    private int _lastMinute = -1;
    private bool _disposed;

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string? _selectedFilter = AllSources;
    [ObservableProperty] private string? _actionError;

    public IReadOnlyList<string> Filters { get; } = [AllSources, "QR", "Sala"];
    public IReadOnlyList<OrderColumnViewModel> Columns { get; } = OrderColumnViewModel.Board();

    public OrderDetailDialogViewModel Detail { get; }
    public NewOrderDialogViewModel NewOrder { get; }
    public ChargeDialogViewModel Charge { get; }

    public OrdersViewModel(
        OrdersApiClient orders, TablesApiClient tables, RestaurantGateway gateway, TicketPrinter printer, SessionState session,
        RealtimeService realtime, TimeProvider time, INavigationService nav, TerminalPreferencesStore preferences,
        INotificationSound sound)
    {
        _nav = nav;
        _preferences = preferences;
        _sound = sound;
        _gateway = gateway;
        _printer = printer;
        _realtime = realtime;
        _time = time;

        Detail = new OrderDetailDialogViewModel(orders, printer, session, time);
        NewOrder = new NewOrderDialogViewModel(orders, gateway);
        Charge = new ChargeDialogViewModel(tables, printer, UnservedRounds);

        Detail.Changed += OnDialogChanged;
        Detail.AddDishesRequested += order => NewOrder.ShowAdd(order.Id, order.OrderNumber, order.TableName ?? "");
        Detail.ChargeRequested += order =>
        {
            Detail.Close();
            Charge.Show(order.TableId);
        };
        NewOrder.Placed += OnDialogChanged;
        Charge.Charged += OnDialogChanged;

        _gateway.Queue.Changed += OnQueueChanged;
        _realtime.OrderReceived += OnOrderReceived;
        _realtime.OrderStatusUpdated += OnOrderStatusUpdated;
        _realtime.OrderItemsChanged += OnOrderItemsChanged;
        _realtime.TableStatusChanged += OnTableStatusChanged;

        _clock = _time.CreateTimer(_ => Post(Tick), null, ClockTick, ClockTick);
        _fallback = _time.CreateTimer(_ => Post(() => _ = RefreshAsync()), null, FallbackRefresh, FallbackRefresh);

        _ = RefreshAsync();
    }

    public void OnNavigatedTo(object? parameter)
    {
        if (parameter is null) return;
        Detail.Close();
        NewOrder.Close();
        Charge.Close();
        switch (parameter)
        {
            case Routes.NewOrderParameter:
                NewOrder.ShowNew(null);
                break;
            case NewOrderForTable target:
                NewOrder.ShowNew(target.TableId);
                break;
            case ChargeTable target:
                Charge.Show(target.TableId);
                break;
            case Guid orderId:
                ShowOrder(orderId);
                break;
        }
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var result = await _gateway.GetBoardAsync();
        if (_disposed) return;
        if (result.Error is { } error)
        {
            ShowFailure(error);
            return;
        }

        _board = result.Value!;
        Apply();
        ShowReady();
    }

    private void Apply()
    {
        var now = _time.GetLocalNow();
        var shown = _board.Orders
            .Where(o => SelectedFilter == AllSources || OrderFormat.Source(o.Source) == SelectedFilter)
            .ToList();
        foreach (var column in Columns) column.Show(shown, now, _board.KitchenTargetMinutes);
        UpdateSummary(now);
        Charge.RoundsChanged();
    }

    private void UpdateSummary(DateTimeOffset now)
    {
        if (_gateway.IsShowingKept)
        {
            Summary = "Sin conexión · los cambios se enviarán cuando vuelva";
            return;
        }
        var recent = _board.Orders.Count(o => o.Source == "QR" && now - o.PlacedAt < RecentWindow);
        Summary = recent switch
        {
            0 => "Se actualiza en tiempo real",
            1 => "Se actualiza en tiempo real · 1 llegó por QR en los últimos 5 min",
            _ => $"Se actualiza en tiempo real · {recent} llegaron por QR en los últimos 5 min",
        };
    }

    // The list box clears its selection while its items load.
    partial void OnSelectedFilterChanged(string? value)
    {
        if (value is not null) Apply();
    }

    private int UnservedRounds(Guid tableId) =>
        _board.Orders.Count(o => o.TableId == tableId && !o.IsPaid && o.Status != OrderStatus.Served);

    // ── Actions ──────────────────────────────────────────────────────────────

    [RelayCommand]
    private void OpenNewOrder() => NewOrder.ShowNew(null);

    [RelayCommand]
    private void OpenOrder(OrderCardViewModel card) => ShowOrder(card.Id);

    private void ShowOrder(Guid orderId)
    {
        ActionError = null;
        if (_gateway.Queue.Pending.Any(c => c.Id == orderId))
            ActionError = "Este pedido todavía no se ha enviado. Podrás abrirlo cuando vuelva la conexión.";
        else Detail.Show(orderId);
    }

    [RelayCommand]
    private void DismissError() => ActionError = null;

    /// <summary>The button of a card: the next step of its order.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Advance(OrderCardViewModel card)
    {
        ActionError = null;
        if (card.Status == OrderStatus.Served)
        {
            Charge.Show(card.TableId);
            return;
        }
        if (card.IsBusy) return;

        card.IsBusy = true;
        var order = card.Order;
        var next = NextOf(order.Status);
        var result = await _gateway.ChangeStatusAsync(order.Id, OrderFormat.ChangeLabel(order.TableName, order.OrderNumber), order.Status, next);
        if (result.Error is { } error) ActionError = $"{order.TableName}: {OrderFormat.Explain(error)}";
        else if (next == OrderStatus.Preparing) _ = PrintKitchenAsync(order);
        await RefreshAsync();
        card.IsBusy = false;
    }

    private async Task PrintKitchenAsync(BoardOrderDto order)
    {
        if (!await _printer.PrintKitchenAsync(order.TableName, order.OrderNumber, order.Items, order.Notes))
            ActionError = $"{order.TableName}: no se ha podido imprimir la comanda. Ábrelo para imprimirla otra vez.";
    }

    // An order is confirmed before it is cooked; from the board both are one step.
    private static OrderStatus NextOf(OrderStatus status) => status switch
    {
        OrderStatus.Pending or OrderStatus.Confirmed => OrderStatus.Preparing,
        OrderStatus.Preparing => OrderStatus.Ready,
        _ => OrderStatus.Served,
    };

    private void OnQueueChanged() => Post(() => _ = RefreshAllAsync());

    private void OnDialogChanged() => _ = RefreshAllAsync();

    private Task RefreshAllAsync() => Task.WhenAll(
        RefreshAsync(), Detail.IsOpen ? Detail.RefreshAsync() : Task.CompletedTask);

    // ── Real time ────────────────────────────────────────────────────────────

    // Hub events arrive on pool threads; internal so tests can raise them: the hub is not connected there.
    internal Task OnOrderReceived(OrderReceivedPayload _) => OnUi(() =>
    {
        // Heard on the board only: the kitchen screen sounds on its own.
        if (_nav.CurrentRoute == Routes.Orders) _sound.PlayNewOrder(_preferences.Current.SoundVolume);
        return RefreshAllAsync();
    });

    internal Task OnOrderItemsChanged(string _) => OnUi(RefreshAllAsync);

    internal Task OnOrderStatusUpdated(string _, string __, DateTimeOffset ___) => OnUi(RefreshAllAsync);

    internal Task OnTableStatusChanged(string _, string __) => OnUi(RefreshAllAsync);

    private Task OnUi(Func<Task> refresh) =>
        _disposed ? Task.CompletedTask : Dispatcher.UIThread.InvokeAsync(refresh);

    private void Post(Action action)
    {
        if (!_disposed) Dispatcher.UIThread.Post(() => { if (!_disposed) action(); });
    }

    private void Tick()
    {
        var now = _time.GetLocalNow();
        if (now.Minute == _lastMinute) return;
        _lastMinute = now.Minute;
        foreach (var card in Columns.SelectMany(c => c.Cards)) card.Tick(now, _board.KitchenTargetMinutes);
        UpdateSummary(now);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gateway.Queue.Changed -= OnQueueChanged;
        _realtime.OrderReceived -= OnOrderReceived;
        _realtime.OrderStatusUpdated -= OnOrderStatusUpdated;
        _realtime.OrderItemsChanged -= OnOrderItemsChanged;
        _realtime.TableStatusChanged -= OnTableStatusChanged;
        _clock.Dispose();
        _fallback.Dispose();
    }
}
