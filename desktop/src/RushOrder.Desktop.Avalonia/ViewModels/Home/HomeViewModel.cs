using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.ServiceRequests;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>The Inicio screen. Each block loads on its own; hub events refresh only the blocks
/// they touch, and a slower periodic refresh catches anything the hub missed. A refresh keeps the
/// figures on screen while it runs, and lists are updated row by row.</summary>
public sealed partial class HomeViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan FallbackRefresh = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ClockTick = TimeSpan.FromSeconds(1);

    private readonly RealtimeService _realtime;
    private readonly TimeProvider _time;
    private readonly INavigationService _nav;
    private readonly ITimer _clock;
    private readonly ITimer _fallback;
    private int _lastMinute = -1;
    private bool _disposed;

    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private string _subtitle = "";

    public HomeKpisViewModel Kpis { get; }
    public ActiveOrdersViewModel Orders { get; }
    public ForecastViewModel Forecast { get; }
    public AttentionViewModel Attention { get; }
    public ReservationsViewModel Reservations { get; }
    public KitchenPaceViewModel Pace { get; }
    public HomeSearchViewModel Search { get; }

    public HomeViewModel(
        HomeKpisViewModel kpis, ActiveOrdersViewModel orders, ForecastViewModel forecast, AttentionViewModel attention,
        ReservationsViewModel reservations, KitchenPaceViewModel pace, HomeSearchViewModel search,
        RealtimeService realtime, TimeProvider time, INavigationService nav)
    {
        Kpis = kpis; Orders = orders; Forecast = forecast; Attention = attention;
        Reservations = reservations; Pace = pace; Search = search;
        _realtime = realtime;
        _time = time;
        _nav = nav;

        Kpis.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomeKpisViewModel.Service)) UpdateHeader();
        };
        UpdateHeader();

        _realtime.OrderReceived += OnOrderReceived;
        _realtime.OrderStatusUpdated += OnOrderStatusUpdated;
        _realtime.TableStatusChanged += OnTableStatusChanged;
        _realtime.ServiceRequestCreated += OnServiceRequestChanged;
        _realtime.ServiceRequestUpdated += OnServiceRequestChanged;
        _realtime.ProductAvailabilityChanged += OnProductAvailabilityChanged;
        _realtime.LowStockAlert += OnLowStockAlert;

        _clock = _time.CreateTimer(_ => Post(Tick), null, ClockTick, ClockTick);
        _fallback = _time.CreateTimer(_ => Post(() => _ = RefreshAllAsync()), null, FallbackRefresh, FallbackRefresh);

        _ = RefreshAllAsync();
    }

    public Task RefreshAllAsync() => Task.WhenAll(
        Kpis.RefreshAsync(), Orders.RefreshAsync(), Forecast.RefreshAsync(), Attention.RefreshAsync(),
        Reservations.RefreshAsync(), Pace.RefreshAsync());

    [RelayCommand]
    private void NewOrder() => _nav.NavigateTo(Routes.Orders, Routes.NewOrderParameter);

    // Hub events arrive on pool threads; each handler moves to the UI thread before touching a block.

    /// <summary>A new order changes the figures, the list, the forecast's sales, the kitchen and
    /// maybe stock. Internal so tests can raise it: the hub is not connected in tests.</summary>
    internal Task OnOrderReceived(OrderReceivedPayload _) => OnUi(() => Task.WhenAll(
        Kpis.RefreshAsync(), Orders.RefreshAsync(), Forecast.RefreshAsync(), Pace.RefreshAsync(), Attention.RefreshAsync()));

    internal Task OnOrderStatusUpdated(string _, string __, DateTimeOffset ___) => OnUi(() => Task.WhenAll(
        Kpis.RefreshAsync(), Orders.RefreshAsync(), Pace.RefreshAsync()));

    internal Task OnTableStatusChanged(string _, string __) => OnUi(Kpis.RefreshAsync);

    internal Task OnServiceRequestChanged(ServiceRequestDto _) => OnUi(Attention.RefreshAsync);

    internal Task OnProductAvailabilityChanged(string _, bool __) => OnUi(Attention.RefreshAsync);

    internal Task OnLowStockAlert(string _, string __, int ___) => OnUi(Attention.RefreshAsync);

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
        UpdateHeader();
        Orders.Tick();
    }

    private void UpdateHeader()
    {
        var now = _time.GetLocalNow();
        DateText = HomeFormat.LongDate(now);
        TimeText = HomeFormat.Clock(now);
        var service = HomeFormat.Service(Kpis.Service);
        Subtitle = string.Join(" · ", new[] { DateText, service, TimeText }.Where(s => s.Length > 0));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _realtime.OrderReceived -= OnOrderReceived;
        _realtime.OrderStatusUpdated -= OnOrderStatusUpdated;
        _realtime.TableStatusChanged -= OnTableStatusChanged;
        _realtime.ServiceRequestCreated -= OnServiceRequestChanged;
        _realtime.ServiceRequestUpdated -= OnServiceRequestChanged;
        _realtime.ProductAvailabilityChanged -= OnProductAvailabilityChanged;
        _realtime.LowStockAlert -= OnLowStockAlert;
        _clock.Dispose();
        _fallback.Dispose();
        Attention.Detach();
    }
}
