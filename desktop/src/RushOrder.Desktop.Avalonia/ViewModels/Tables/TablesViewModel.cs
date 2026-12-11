using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Controls;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.ServiceRequests;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Tables;

namespace RushOrder.Desktop.Avalonia.ViewModels.Tables;

public sealed partial class LegendItem(StatusKind kind) : ObservableObject
{
    public StatusKind Kind { get; } = kind;
    public string Label { get; } = TableFormat.Label(kind);
    [ObservableProperty] private int _count;
}

/// <summary>The Mesas screen: the floor plan of one zone at a time, the selected table's detail
/// and what staff can do with it. Hub events reload the plan and the detail; a slower periodic
/// refresh catches anything the hub missed. Owners and managers can rearrange the plan.</summary>
public sealed partial class TablesViewModel : WidgetViewModelBase, INavigationTarget, IDisposable
{
    public static readonly TimeSpan FallbackRefresh = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ClockTick = TimeSpan.FromSeconds(1);
    public const double MinZoom = 0.5;
    public const double MaxZoom = 2;
    private const double ZoomStep = 0.1;
    // Room around the furthest table, so it can be dragged further out.
    private const double PlanMargin = 160;
    private const string NoZone = "Sin zona";

    private readonly TablesApiClient _tables;
    private readonly RestaurantGateway _gateway;
    private readonly ReservationsApiClient _reservations;
    private readonly SessionState _session;
    private readonly RealtimeService _realtime;
    private readonly TimeProvider _time;
    private readonly INavigationService _nav;
    private readonly ITimer _clock;
    private readonly ITimer _fallback;
    private readonly List<TableItemViewModel> _all = [];
    private IReadOnlyList<ReservationSummaryDto>? _bookings;
    private Guid? _pendingSelection;
    private int _lastMinute = -1;
    private bool _disposed;

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string? _selectedZone;
    [ObservableProperty] private TableItemViewModel? _selected;
    [ObservableProperty] private string? _actionError;
    [ObservableProperty] private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartEditCommand), nameof(ToggleShapeCommand), nameof(PrimaryCommand),
        nameof(AddDishesCommand), nameof(MoveCommand))]
    private bool _isEditing;

    [ObservableProperty] private bool _isSavingLayout;
    [ObservableProperty] private string? _editError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand), nameof(ZoomOutCommand))]
    private double _zoom = 1;

    [ObservableProperty] private double _planWidth = 800;
    [ObservableProperty] private double _planHeight = 640;

    public ObservableCollection<string> Zones { get; } = [];
    public ObservableCollection<TableItemViewModel> VisibleTables { get; } = [];
    public ObservableCollection<LegendItem> Legend { get; } = new(TableFormat.States.Select(k => new LegendItem(k)));

    public TableDetailViewModel Detail { get; }
    public OpenTableDialogViewModel OpenDialog { get; }
    public MoveTableDialogViewModel MoveDialog { get; }

    public bool CanEdit { get; }
    public bool HasLayoutChanges => _all.Any(t => t.HasLayoutChanges);
    public string ZoomText => $"{Math.Round(Zoom * 100)} %";

    public TablesViewModel(
        TablesApiClient tables, RestaurantGateway gateway, ReservationsApiClient reservations, SessionState session, RealtimeService realtime,
        TimeProvider time, INavigationService nav)
    {
        _tables = tables;
        _gateway = gateway;
        _reservations = reservations;
        _session = session;
        _realtime = realtime;
        _time = time;
        _nav = nav;
        CanEdit = StaffRoles.Parse(session.CurrentUser?.Role) is StaffRole.Owner or StaffRole.Manager;

        Detail = new TableDetailViewModel(gateway, time);
        OpenDialog = new OpenTableDialogViewModel(OpenTableAsync);
        MoveDialog = new MoveTableDialogViewModel(MoveTableAsync);

        _gateway.Queue.Changed += OnQueueChanged;
        _realtime.TableStatusChanged += OnTableStatusChanged;
        _realtime.OrderReceived += OnOrderReceived;
        _realtime.OrderStatusUpdated += OnOrderStatusUpdated;
        _realtime.ServiceRequestCreated += OnServiceRequestChanged;
        _realtime.ServiceRequestUpdated += OnServiceRequestChanged;

        _clock = _time.CreateTimer(_ => Post(Tick), null, ClockTick, ClockTick);
        _fallback = _time.CreateTimer(_ => Post(() => _ = RefreshAllAsync()), null, FallbackRefresh, FallbackRefresh);

        _ = RefreshAsync();
    }

    /// <summary>The plan and the selected table's detail.</summary>
    public Task RefreshAllAsync() => Task.WhenAll(RefreshAsync(), Detail.RefreshAsync());

    public void OnNavigatedTo(object? parameter)
    {
        if (parameter is not Guid tableId) return;
        _pendingSelection = tableId;
        ApplyPendingSelection();
    }

    protected override async Task LoadAsync()
    {
        BeginLoad();
        var restaurantId = _session.CurrentRestaurant?.Id;
        var now = _time.GetLocalNow();
        var plan = _gateway.GetFloorPlanAsync();
        // The header can do without bookings, and says so; without the network they would only make
        // the plan wait.
        var bookings = _gateway.IsOffline
            ? null
            : _reservations.GetReservationsAsync(restaurantId, new DateTimeOffset(now.Date, now.Offset));
        var planResult = await plan;
        _bookings = bookings is null ? null : (await bookings).Value;

        if (planResult.Error is { } error)
        {
            ShowFailure(error);
            return;
        }

        Apply(planResult.Value!, now);
        if (_all.Count == 0) ShowEmpty();
        else ShowReady();
    }

    private void Apply(IReadOnlyList<FloorPlanTableDto> plan, DateTimeOffset now)
    {
        var byId = _all.ToDictionary(t => t.Id);
        var ordered = plan.OrderBy(t => t.Name, Comparer<string>.Create(TableFormat.CompareNames)).ToList();
        _all.Clear();
        foreach (var dto in ordered)
        {
            if (byId.Remove(dto.Id, out var item))
            {
                // An edit in progress keeps its layout; states still follow the room.
                item.Update(dto, now, keepLayout: IsEditing);
            }
            else
            {
                item = new TableItemViewModel(dto, now);
                item.PropertyChanged += OnTablePropertyChanged;
            }
            _all.Add(item);
        }
        foreach (var gone in byId.Values) gone.PropertyChanged -= OnTablePropertyChanged;

        // The main room, the one with most tables, opens first; the bar or terrace follow.
        var zones = _all.GroupBy(ZoneOf)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCulture)
            .Select(g => g.Key).ToList();
        CollectionSync.Sync(Zones, zones, z => z, z => z, z => z, (_, _) => { });
        if (SelectedZone is null || !zones.Contains(SelectedZone)) SelectedZone = zones.FirstOrDefault();
        else SyncVisible();

        if (Selected is not null && !_all.Contains(Selected)) Select(null);
        ApplyPendingSelection();
        UpdateHeader(now);
        OnPropertyChanged(nameof(HasLayoutChanges));
    }

    private static string ZoneOf(TableItemViewModel table) => table.Zone is { Length: > 0 } zone ? zone : NoZone;

    partial void OnSelectedZoneChanged(string? value) => SyncVisible();

    private void SyncVisible()
    {
        var visible = _all.Where(t => ZoneOf(t) == SelectedZone).ToList();
        CollectionSync.Sync(VisibleTables, visible, t => t.Id, t => t.Id, t => t, (_, _) => { });
        foreach (var legend in Legend) legend.Count = visible.Count(t => t.Kind == legend.Kind);
        UpdateExtent();
    }

    private void ApplyPendingSelection()
    {
        if (_pendingSelection is not { } id) return;
        var table = _all.FirstOrDefault(t => t.Id == id);
        if (table is null) return;
        _pendingSelection = null;
        SelectedZone = ZoneOf(table);
        Select(table);
    }

    private void UpdateHeader(DateTimeOffset now)
    {
        var occupied = _all.Count(t => t.Status == "Occupied");
        var text = $"{occupied} de {_all.Count} ocupadas";
        if (_bookings is null)
        {
            Summary = text + " · reservas no disponibles";
            return;
        }

        var soon = _bookings.Count(b => b.Status is "Pending" or "Confirmed"
                                        && b.ReservedAt >= now && b.ReservedAt <= now.AddHours(1));
        Summary = text + (soon == 1 ? " · 1 reserva en la próxima hora" : $" · {soon} reservas en la próxima hora");
    }

    private void UpdateExtent()
    {
        var tables = IsEditing ? _all : VisibleTables.ToList();
        var right = tables.Count == 0 ? 0 : tables.Max(t => t.X + t.Width);
        var bottom = tables.Count == 0 ? 0 : tables.Max(t => t.Y + t.Height);
        PlanWidth = Math.Max(800, right + PlanMargin);
        PlanHeight = Math.Max(640, bottom + PlanMargin);
    }

    private void OnTablePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TableItemViewModel.HasLayoutChanges):
                OnPropertyChanged(nameof(HasLayoutChanges));
                break;
            case nameof(TableItemViewModel.X) or nameof(TableItemViewModel.Y)
                or nameof(TableItemViewModel.Width) or nameof(TableItemViewModel.Height):
                UpdateExtent();
                break;
            case nameof(TableItemViewModel.Kind):
                foreach (var legend in Legend) legend.Count = VisibleTables.Count(t => t.Kind == legend.Kind);
                break;
        }
    }

    // ── Selection and keyboard ───────────────────────────────────────────────

    [RelayCommand]
    private void Select(TableItemViewModel? table)
    {
        if (Selected is { } previous) previous.IsSelected = false;
        Selected = table;
        if (table is not null) table.IsSelected = true;
        ActionError = null;
        _ = Detail.ShowAsync(table);
    }

    /// <summary>The table an arrow key leads to from <paramref name="from"/>: the nearest one in
    /// that direction, favouring the same row or column. From nowhere, the top-left table.</summary>
    public TableItemViewModel? Neighbour(TableItemViewModel? from, Key direction)
    {
        if (VisibleTables.Count == 0) return null;
        if (from is null || !VisibleTables.Contains(from))
            return VisibleTables.OrderBy(t => t.Y + t.X).First();

        var (fx, fy) = Centre(from);
        TableItemViewModel? best = null;
        var bestScore = double.MaxValue;
        foreach (var table in VisibleTables)
        {
            if (ReferenceEquals(table, from)) continue;
            var (x, y) = Centre(table);
            var (along, across) = direction switch
            {
                Key.Right => (x - fx, y - fy),
                Key.Left => (fx - x, y - fy),
                Key.Down => (y - fy, x - fx),
                Key.Up => (fy - y, x - fx),
                _ => (-1d, 0d),
            };
            if (along <= 0) continue;
            var score = along + 2 * Math.Abs(across);
            if (score >= bestScore) continue;
            bestScore = score;
            best = table;
        }
        return best;
    }

    private static (double X, double Y) Centre(TableItemViewModel t) => (t.X + t.Width / 2, t.Y + t.Height / 2);

    // ── Actions ──────────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task Primary()
    {
        if (Selected is not { } table) return;
        switch (Detail.PrimaryAction)
        {
            case TablePrimaryAction.Open:
                OpenDialog.Show(table);
                break;
            case TablePrimaryAction.Charge:
                _nav.NavigateTo(Routes.Orders, new ChargeTable(table.Id));
                break;
            case TablePrimaryAction.ViewOrder when Detail.CurrentOrderId is { } orderId:
                _nav.NavigateTo(Routes.Orders, orderId);
                break;
            case TablePrimaryAction.AddDishes:
                AddDishes();
                break;
            case TablePrimaryAction.MarkClean:
                await RunAsync(() => _tables.MarkCleanAsync(table.Id), "La mesa ya no está por limpiar.");
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private void AddDishes()
    {
        if (Selected is { } table) _nav.NavigateTo(Routes.Orders, new NewOrderForTable(table.Id));
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Move()
    {
        if (Selected is not { } table) return;
        MoveDialog.Show(table, _all.Where(t => t.IsFree));
    }

    private bool CanAct() => !IsEditing;

    private async Task<string?> OpenTableAsync(TableItemViewModel table, int guests)
    {
        var result = await _gateway.OpenTableAsync(table.Id, table.Name, guests);
        if (result.Error is { } error) return Explain(error, "La mesa ya no está libre.");
        await RefreshAllAsync();
        return null;
    }

    private async Task<string?> MoveTableAsync(TableItemViewModel table, Guid targetId)
    {
        var result = await _tables.MoveAsync(table.Id, targetId);
        if (result.Error is { } error)
        {
            await RefreshAsync();
            return Explain(error, "Esa mesa ya no está libre. Elige otra.");
        }

        await RefreshAsync();
        if (_all.FirstOrDefault(t => t.Id == targetId) is { } target)
        {
            SelectedZone = ZoneOf(target);
            Select(target);
        }
        return null;
    }

    private async Task RunAsync(Func<Task<Result<Unit>>> action, string conflict)
    {
        IsBusy = true;
        ActionError = null;
        var result = await action();
        IsBusy = false;
        if (result.Error is { } error) ActionError = Explain(error, conflict);
        await RefreshAllAsync();
    }

    // A refused change (422) means someone else changed the table first.
    private static string Explain(ApiError error, string conflict) =>
        error.StatusCode == 422 ? conflict : WidgetMessages.For(error);

    // ── Edit mode ────────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanStartEdit))]
    private void StartEdit()
    {
        EditError = null;
        IsEditing = true;
        UpdateExtent();
    }

    private bool CanStartEdit() => CanEdit && !IsEditing;

    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void ToggleShape() => Selected?.ToggleShape();

    [RelayCommand]
    private async Task SaveLayout()
    {
        if (_session.CurrentRestaurant?.Id is not { } restaurantId) return;
        var changed = _all.Where(t => t.HasLayoutChanges).ToList();
        if (changed.Count == 0)
        {
            IsEditing = false;
            return;
        }

        IsSavingLayout = true;
        EditError = null;
        var result = await _tables.SaveLayoutAsync(restaurantId, changed.Select(t => t.Layout()).ToList());
        IsSavingLayout = false;
        if (result.Error is { } error)
        {
            EditError = error.StatusCode == 422
                ? "El plano tiene medidas que no se pueden guardar."
                : WidgetMessages.For(error);
            return;
        }

        foreach (var table in changed) table.MarkLayoutSaved();
        IsEditing = false;
        await RefreshAsync();
    }

    [RelayCommand]
    private void CancelEdit()
    {
        foreach (var table in _all) table.RevertLayout();
        EditError = null;
        IsEditing = false;
        UpdateExtent();
    }

    // ── Zoom ─────────────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanZoomIn))]
    private void ZoomIn() => SetZoom(Zoom + ZoomStep);

    private bool CanZoomIn() => Zoom < MaxZoom;

    [RelayCommand(CanExecute = nameof(CanZoomOut))]
    private void ZoomOut() => SetZoom(Zoom - ZoomStep);

    private bool CanZoomOut() => Zoom > MinZoom;

    [RelayCommand]
    private void ResetZoom() => SetZoom(1);

    public void SetZoom(double zoom) => Zoom = Math.Round(Math.Clamp(zoom, MinZoom, MaxZoom), 2);

    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomText));

    // ── Real time ────────────────────────────────────────────────────────────

    // Hub events arrive on pool threads; internal so tests can raise them: the hub is not connected there.
    internal Task OnTableStatusChanged(string _, string __) => OnUi(RefreshAllAsync);

    internal Task OnOrderReceived(OrderReceivedPayload _) => OnUi(RefreshAllAsync);

    internal Task OnOrderStatusUpdated(string _, string __, DateTimeOffset ___) => OnUi(RefreshAllAsync);

    internal Task OnServiceRequestChanged(ServiceRequestDto _) => OnUi(RefreshAllAsync);

    private void OnQueueChanged() => Post(() => _ = RefreshAllAsync());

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
        foreach (var table in _all) table.Tick(now);
        UpdateHeader(now);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gateway.Queue.Changed -= OnQueueChanged;
        _realtime.TableStatusChanged -= OnTableStatusChanged;
        _realtime.OrderReceived -= OnOrderReceived;
        _realtime.OrderStatusUpdated -= OnOrderStatusUpdated;
        _realtime.ServiceRequestCreated -= OnServiceRequestChanged;
        _realtime.ServiceRequestUpdated -= OnServiceRequestChanged;
        _clock.Dispose();
        _fallback.Dispose();
        foreach (var table in _all) table.PropertyChanged -= OnTablePropertyChanged;
    }
}
