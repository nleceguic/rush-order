using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Hubs;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Kitchen;

/// <summary>The kitchen screen: what is still to cook, oldest first, for the station this terminal
/// is set to. Which dishes are done is kept here only; the API hears about an order when all of it
/// is ready. Hub events reload the queue and a slower periodic refresh catches what the hub missed.</summary>
public sealed partial class KitchenViewModel : WidgetViewModelBase, INavigationTarget, IDisposable
{
    public static readonly TimeSpan FallbackRefresh = TimeSpan.FromSeconds(30);
    private const int ShortcutCount = 9;

    private readonly KitchenApiClient _kitchen;
    private readonly RestaurantGateway _gateway;
    private readonly SessionState _session;
    private readonly RealtimeService _realtime;
    private readonly TerminalPreferencesStore _preferences;
    private readonly StruckDishes _done;
    private readonly INotificationSound _sound;
    private readonly INavigationService _nav;
    private readonly TimeProvider _time;
    private readonly ITimer _clock;
    private readonly ITimer _fallback;

    private readonly HashSet<DishKey> _seen = [];
    private KitchenDisplayDto? _display;
    private KitchenRecallDto? _recall;
    private DateTimeOffset _loadedAt;
    private bool _announce;
    private bool _disposed;

    [ObservableProperty] private string _title = "Cocina";
    [ObservableProperty] private string _queueText = "0";
    [ObservableProperty] private string _averageText = "—";
    [ObservableProperty] private string _clockText = "";
    [ObservableProperty] private string _onTimeLegend = "";
    [ObservableProperty] private string _warningLegend = "";
    [ObservableProperty] private string _lateLegend = "";
    [ObservableProperty] private string _recallText = "Recuperar último ticket";
    [ObservableProperty] private string? _actionError;

    /// <summary>Why the tickets on screen may be out of date; null while they are not.</summary>
    [ObservableProperty] private string? _staleMessage;

    [ObservableProperty] private bool _isEmpty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecallCommand))]
    private bool _canRecall;

    public ObservableCollection<KitchenTicketViewModel> Tickets { get; } = [];

    public QuietUpdateViewModel Update { get; }

    public KitchenViewModel(
        KitchenApiClient kitchen, RestaurantGateway gateway, SessionState session, RealtimeService realtime,
        TerminalPreferencesStore preferences, StruckDishes done, INotificationSound sound, INavigationService nav, TimeProvider time,
        UpdateService updates)
    {
        _kitchen = kitchen;
        _gateway = gateway;
        _session = session;
        _realtime = realtime;
        _preferences = preferences;
        _done = done;
        _sound = sound;
        _nav = nav;
        _time = time;
        Update = new QuietUpdateViewModel(updates);

        _gateway.Queue.Changed += OnQueueChanged;
        _realtime.OrderReceived += OnOrderReceived;
        _realtime.OrderStatusUpdated += OnOrderStatusUpdated;
        _realtime.OrderItemsChanged += OnOrderItemsChanged;
        _preferences.Changed += OnPreferencesChanged;

        _clock = _time.CreateTimer(_ => Post(Tick), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        _fallback = _time.CreateTimer(_ => Post(() => _ = RefreshAsync()), null, FallbackRefresh, FallbackRefresh);

        Tick();
        _ = RefreshAsync();
    }

    /// <summary>The stations may have changed in Ajustes since the last visit.</summary>
    public void OnNavigatedTo(object? parameter)
    {
        if (_display is not null) _ = RefreshAsync();
    }

    protected override async Task LoadAsync()
    {
        if (_session.CurrentRestaurant?.Id is not { } restaurantId) return;

        // Tickets already on screen stay there while they reload, and when reloading fails:
        // a kitchen goes on cooking without the network.
        if (_display is null) BeginLoad();
        var result = await _gateway.GetKitchenAsync(restaurantId);
        if (_disposed) return;

        if (result.Error is { } error)
        {
            if (_display is null) ShowFailure(error);
            else StaleMessage = $"{WidgetMessages.For(error)} Los tickets pueden no estar al día.";
            return;
        }

        _display = result.Value!;
        _loadedAt = _time.GetUtcNow();
        StaleMessage = _gateway.IsShowingKept
            ? "Sin conexión. Los tickets pueden no estar al día; lo que marques se enviará cuando vuelva."
            : null;
        Apply();
        ShowReady();
    }

    private void Apply()
    {
        if (_display is not { } display) return;
        var station = display.Settings.Stations.FirstOrDefault(s => s.Id == _preferences.Current.KitchenStationId);

        Title = $"Cocina · {station?.Name ?? "Todas las partidas"}";
        AverageText = display.AverageSecondsToday is { } seconds ? KitchenFormat.Timer(TimeSpan.FromSeconds(seconds)) : "—";
        OnTimeLegend = $"Menos de {display.Settings.WarnAfterMinutes} min";
        WarningLegend = $"{display.Settings.WarnAfterMinutes} a {display.Settings.LateAfterMinutes} min";
        LateLegend = $"Más de {display.Settings.LateAfterMinutes} min";

        var owned = display.Tickets
            .Select(t => (Ticket: t, Lines: t.Lines.Where(l => Cooks(station, l.CategoryId)).ToList()))
            .Where(t => t.Lines.Count > 0)
            .ToList();

        ForgetClosedOrders(display);
        CollectionSync.Sync(
            Tickets, owned, t => t.Ticket.Id, row => row.Id,
            t => Fill(new KitchenTicketViewModel(t.Ticket), t.Ticket, t.Lines, station, display.Settings),
            (row, t) => Fill(row, t.Ticket, t.Lines, station, display.Settings));
        for (var i = 0; i < Tickets.Count; i++) Tickets[i].Shortcut = i < ShortcutCount ? $"{i + 1}" : null;

        QueueText = Tickets.Count.ToString();
        IsEmpty = Tickets.Count == 0;
        // Nobody knows how old what the terminal kept is, nor could the API be told.
        _recall = _gateway.IsShowingKept ? null : display.Recallable.FirstOrDefault(r => station is null || r.CategoryIds.Any(id => Cooks(station, id)));
        Announce(owned.SelectMany(t => t.Lines).Select(KitchenLineViewModel.KeyOf));
        Tick();
    }

    private KitchenTicketViewModel Fill(
        KitchenTicketViewModel row, KitchenTicketDto ticket, IReadOnlyList<KitchenLineDto> lines,
        KitchenStationDto? station, KitchenSettingsDto settings)
    {
        var elsewhere = station is null ? [] : ticket.Lines.Except(lines).ToList();
        var others = settings.Stations
            .Where(s => s.Id != station?.Id && elsewhere.Any(l => l.CategoryId is { } id && s.CategoryIds.Contains(id)))
            .Select(s => s.Name)
            .ToList();
        row.Update(ticket, lines, others, _done, line => OnLineToggled(row, line));
        return row;
    }

    /// <summary>A dish that left the menu has no category; every station sees it, so nobody misses it.</summary>
    private static bool Cooks(KitchenStationDto? station, Guid? categoryId) =>
        station is null || categoryId is null || station.CategoryIds.Contains(categoryId.Value);

    private void OnLineToggled(KitchenTicketViewModel ticket, KitchenLineViewModel line)
    {
        _done.Set(line.Key, line.IsDone);
        ticket.CheckAllDone();
    }

    /// <summary>The marks of an order outlive its ticket only while it can still be recalled.</summary>
    private void ForgetClosedOrders(KitchenDisplayDto display)
    {
        if (display.Recallable.Count > 0) return;
        _done.Keep(display.Tickets.SelectMany(t => t.Lines).Select(KitchenLineViewModel.KeyOf).ToHashSet());
    }

    /// <summary>Sounds when a dish shows up that was not there before, while the kitchen screen is
    /// the one on show and the terminal has not silenced it: a new ticket, or more of a dish on one
    /// already there. The dishes found on opening it, and those of a ticket taken back, are not news.</summary>
    private void Announce(IEnumerable<DishKey> dishes)
    {
        var news = false;
        foreach (var dish in dishes) news |= _seen.Add(dish);
        if (news && _announce && _nav.CurrentRoute == Routes.Kitchen && _preferences.Current.SoundsOn(Routes.Kitchen))
            _sound.PlayNewOrder(_preferences.Current.SoundVolume);
        _announce = true;
    }

    private void OnPreferencesChanged() => Post(() =>
    {
        _announce = false;
        Apply();
    });

    // ── Actions ──────────────────────────────────────────────────────────────

    /// <summary>The whole order is ready: the floor and the guest are told.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task MarkReady(KitchenTicketViewModel ticket)
    {
        if (ticket.IsBusy) return;
        ticket.IsBusy = true;
        ticket.IsSelected = false;
        ActionError = null;
        try
        {
            // A new order can be cooked straight away, without waiting for the floor to send it.
            var result = await _gateway.ChangeStatusAsync(
                ticket.Id, OrderFormat.ChangeLabel(ticket.TableName, ticket.OrderNumber), ticket.Status, OrderStatus.Ready);
            if (result.Error is { } error) ActionError = $"{ticket.TableName}: {Explain(error)}";
            if (!_disposed) await RefreshAsync();
        }
        finally
        {
            ticket.IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRecall))]
    private async Task Recall()
    {
        if (_recall is not { } recall) return;
        ActionError = null;
        var result = await _kitchen.RecallAsync(recall.OrderId);
        if (_disposed) return;
        if (result.Error is { } error) ActionError = $"{recall.TableName}: {Explain(error)}";
        await RefreshAsync();
    }

    [RelayCommand]
    private void DismissError() => ActionError = null;

    private static string Explain(ApiError error) => error.Code == "order.recall_expired"
        ? "Han pasado más de 2 minutos y ya no se puede recuperar."
        : OrderFormat.Explain(error);

    // ── Bump bar ─────────────────────────────────────────────────────────────

    /// <summary>Selects the ticket whose number was pressed; pressing it again lets it go.</summary>
    /// <returns>Whether a ticket has that number.</returns>
    public bool SelectTicket(int number)
    {
        if (Tickets.ElementAtOrDefault(number - 1) is not { } pressed) return false;
        foreach (var ticket in Tickets) ticket.IsSelected = ticket == pressed && !ticket.IsSelected;
        return true;
    }

    /// <returns>Whether a ticket was selected.</returns>
    public bool BumpSelected()
    {
        if (Tickets.FirstOrDefault(t => t.IsSelected) is not { } selected) return false;
        MarkReadyCommand.Execute(selected);
        return true;
    }

    // ── Real time ────────────────────────────────────────────────────────────

    // Hub events arrive on pool threads; internal so tests can raise them: the hub is not connected there.
    internal Task OnOrderReceived(OrderReceivedPayload _) => OnUi(RefreshAsync);

    internal Task OnOrderStatusUpdated(string _, string __, DateTimeOffset ___) => OnUi(RefreshAsync);

    internal Task OnOrderItemsChanged(string _) => OnUi(RefreshAsync);

    private void OnQueueChanged() => Post(() => _ = RefreshAsync());

    private Task OnUi(Func<Task> refresh) =>
        _disposed ? Task.CompletedTask : Dispatcher.UIThread.InvokeAsync(refresh);

    private void Post(Action action)
    {
        if (!_disposed) Dispatcher.UIThread.Post(() => { if (!_disposed) action(); });
    }

    internal void Tick()
    {
        var now = _time.GetLocalNow();
        ClockText = HomeFormat.Clock(now);
        if (_display is not { } display) return;

        foreach (var ticket in Tickets) ticket.Tick(now, display.Settings);

        // Counted from when the answer came, so a terminal with a wrong clock still counts right.
        var left = _recall is { } recall ? TimeSpan.FromSeconds(recall.SecondsLeft) - (now - _loadedAt) : TimeSpan.Zero;
        CanRecall = left > TimeSpan.Zero;
        RecallText = CanRecall
            ? $"Recuperar último ticket · {_recall!.TableName} ({KitchenFormat.Timer(left)})"
            : "Recuperar último ticket";

        Update.Tick(_time.GetUtcNow(), IsQuiet);
    }

    /// <summary>Nothing would be lost by restarting: a kitchen shift showing this screen with no
    /// ticket, none that can be taken back, nothing waiting to be sent and an answer from the API.
    /// Anyone else's shift ends on its own and installs the update then.</summary>
    private bool IsQuiet =>
        StaffRoles.Parse(_session.CurrentUser?.Role) == StaffRole.Kitchen
        && _nav.CurrentRoute == Routes.Kitchen
        && State is (WidgetLoadState.Ready or WidgetLoadState.Empty)
        && Tickets.Count == 0
        && !CanRecall
        && StaleMessage is null
        && ActionError is null
        && !_gateway.IsOffline
        && _gateway.Queue.Pending.Count == 0;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _gateway.Queue.Changed -= OnQueueChanged;
        _realtime.OrderReceived -= OnOrderReceived;
        _realtime.OrderStatusUpdated -= OnOrderStatusUpdated;
        _realtime.OrderItemsChanged -= OnOrderItemsChanged;
        _preferences.Changed -= OnPreferencesChanged;
        _clock.Dispose();
        _fallback.Dispose();
    }
}
