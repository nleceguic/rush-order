using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.ServiceRequests;
using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

/// <summary>"Requiere atención": tables calling the waiter or asking for the bill, orders the
/// kitchen is late with, dishes running out, and anything out of the ordinary. Late orders come from "Pedidos en curso", so they
/// follow its refreshes and its clock.</summary>
public sealed partial class AttentionViewModel : WidgetViewModelBase
{
    private readonly ServiceRequestsApiClient _requests;
    private readonly AnalyticsApiClient _analytics;
    private readonly ActiveOrdersViewModel _orders;
    private readonly SessionState _session;
    private readonly TimeProvider _time;
    private readonly INavigationService _nav;

    private IReadOnlyList<ServiceRequestDto> _openRequests = [];
    private IReadOnlyList<LowStockProduct> _lowStock = [];
    private IReadOnlyList<HomeAlert> _alerts = [];
    private bool _loaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems))]
    private int _count;

    public bool HasItems => Count > 0;

    /// <summary>Some table is waiting for someone to answer: what lights the bell.</summary>
    [ObservableProperty] private bool _hasUnanswered;

    public ObservableCollection<AttentionItemViewModel> Items { get; } = [];

    public AttentionViewModel(
        ServiceRequestsApiClient requests, AnalyticsApiClient analytics, ActiveOrdersViewModel orders,
        SessionState session, TimeProvider time, INavigationService nav)
    {
        _requests = requests;
        _analytics = analytics;
        _orders = orders;
        _session = session;
        _time = time;
        _nav = nav;
        _orders.Changed += Rebuild;
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var restaurantId = _session.CurrentRestaurant?.Id;
        var requests = _requests.GetOpenAsync(restaurantId);
        var lowStock = _analytics.GetLowStockAsync(restaurantId);
        var alerts = _analytics.GetAlertsAsync(restaurantId);
        var (requestsResult, lowStockResult, alertsResult) = (await requests, await lowStock, await alerts);

        // Half the list would read as "nothing else to do", so any source failing fails the block.
        var error = requestsResult.Error ?? lowStockResult.Error ?? alertsResult.Error;
        if (error is not null)
        {
            _loaded = false;
            ShowFailure(error);
            return;
        }

        _openRequests = requestsResult.Value!;
        _lowStock = lowStockResult.Value!;
        _alerts = alertsResult.Value!;
        _loaded = true;
        Rebuild();
    }

    /// <summary>Lays the list out again from what is known: after a load, a change in the open
    /// orders, or a clock tick.</summary>
    public void Rebuild()
    {
        if (!_loaded) return;
        var now = _time.GetUtcNow();
        var target = _orders.TargetMinutes;

        var entries = new List<(string Key, AttentionKind Kind, Action<AttentionItemViewModel> Fill)>();
        foreach (var r in _openRequests.OrderBy(r => r.CreatedAt))
            entries.Add(($"request:{r.Id}", AttentionKind.TableRequest, item => FillRequest(item, r, now)));

        var late = _orders.State == WidgetLoadState.Ready
            ? _orders.Orders
                .Where(o => ActiveOrderRowViewModel.IsOwedByKitchen(o.Status) && now - o.PlacedAt > TimeSpan.FromMinutes(target))
                .OrderBy(o => o.PlacedAt)
            : Enumerable.Empty<ActiveOrder>();
        foreach (var o in late)
            entries.Add(($"late:{o.Id}", AttentionKind.Delay, item => FillDelay(item, o, now, target)));

        foreach (var p in _lowStock)
            entries.Add(($"stock:{p.ProductId}", AttentionKind.Stock, item => FillStock(item, p)));

        foreach (var a in _alerts)
            entries.Add(($"alert:{a.Type}:{a.Message}", AttentionKind.Anomaly, item => FillAlert(item, a)));

        CollectionSync.Sync(Items, entries, e => e.Key, i => i.Key,
            e => { var item = new AttentionItemViewModel(e.Key, e.Kind); e.Fill(item); return item; },
            (item, e) => e.Fill(item));

        Count = Items.Count;
        HasUnanswered = _openRequests.Any(r => r.Status == "Pending");
        if (Items.Count == 0) ShowEmpty(); else ShowReady();
    }

    private void FillRequest(AttentionItemViewModel item, ServiceRequestDto r, DateTimeOffset now)
    {
        var title = r.Type == "RequestBill" ? $"{r.TableName} pide la cuenta" : $"{r.TableName} llama al camarero";
        if (r.Status == "Pending")
            item.Update(title, "Nadie lo ha atendido todavía", HomeFormat.Age(now - r.CreatedAt), "Atender",
                () => AnswerAsync(() => _requests.AcknowledgeAsync(r.Id)));
        else
            item.Update(title, "Alguien va de camino", HomeFormat.Age(now - r.CreatedAt), "Resolver",
                () => AnswerAsync(() => _requests.ResolveAsync(r.Id)));
    }

    private void FillDelay(AttentionItemViewModel item, ActiveOrder o, DateTimeOffset now, int target)
    {
        var elapsed = now - o.PlacedAt;
        item.Update(
            $"Pedido {o.OrderNumber} va con retraso",
            $"{HomeFormat.Minutes(elapsed)} en cocina · objetivo {target}",
            HomeFormat.Age(elapsed - TimeSpan.FromMinutes(target)),
            "Ver pedido",
            () => { _nav.NavigateTo(Routes.Orders, o.Id); return Task.FromResult(true); });
    }

    private void FillStock(AttentionItemViewModel item, LowStockProduct p)
    {
        var (title, detail) = p.Remaining > 0
            ? ($"{p.Name}: {(p.Remaining == 1 ? "queda 1 ración" : $"quedan {p.Remaining} raciones")}", "Se ocultará de la carta al llegar a 0")
            : ($"{p.Name}: agotado", p.IsAvailable ? "Sigue visible en la carta" : "Oculto en la carta");
        item.Update(title, detail, "", "Ver carta",
            () => { _nav.NavigateTo(Routes.Menu, p.ProductId); return Task.FromResult(true); });
    }

    private void FillAlert(AttentionItemViewModel item, HomeAlert a)
    {
        var (detail, action, route) = a.Type switch
        {
            "long_occupation" => ("Más de dos horas con pedidos sin cerrar", "Ver mesas", Routes.Tables),
            "negative_ratings_burst" => ("Comida valorada por debajo de 2 en la última hora", "Ver carta", Routes.Menu),
            _ => ("Frente a la semana anterior", "Ver carta", Routes.Menu),
        };
        item.Update(a.Message, detail, "", action, () => { _nav.NavigateTo(route); return Task.FromResult(true); });
    }

    /// <summary>Sends the answer, then reads the list again; the hub event that follows would too,
    /// but the person who pressed the button should see the change at once.</summary>
    private async Task<bool> AnswerAsync(Func<Task<Core.Results.Result<ServiceRequestDto>>> send)
    {
        var result = await send();
        if (result.IsSuccess) await RefreshAsync();
        return result.IsSuccess;
    }

    public void Detach() => _orders.Changed -= Rebuild;
}
