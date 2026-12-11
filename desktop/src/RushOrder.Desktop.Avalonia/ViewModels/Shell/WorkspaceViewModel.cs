using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

public enum ShiftEndReason { SignedOut, Idle, SessionExpired }

public sealed partial class NavEntryViewModel : ObservableObject
{
    public Destination Destination { get; }
    public string RouteKey => Destination.RouteKey;
    public string Label => Destination.Label;
    public string IconKey => Destination.IconKey;

    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private int _badgeCount;

    public NavEntryViewModel(Destination destination) => Destination = destination;
}

/// <summary>The signed-in part of the app for one shift: the sidebar the role gets, the screen on
/// show and the inactivity timeout. Built in the shift's own service scope; when the shift ends
/// the scope is disposed, and with it every screen, the badge counter and their hub subscriptions.</summary>
public sealed partial class WorkspaceViewModel : ObservableObject, IDisposable
{
    // Often enough that a shift closes within a few seconds of its limit, rarely enough to cost nothing.
    private static readonly TimeSpan IdleCheckInterval = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan WarmInterval = TimeSpan.FromMinutes(10);

    private readonly INavigationService _nav;
    private readonly RestaurantGateway _gateway;
    private readonly TerminalPreferencesStore _preferences;
    private readonly PendingOrdersCounter _pendingOrders;
    private readonly TimeProvider _time;
    private readonly TimeSpan _idleTimeout;
    private DispatcherTimer? _idleTimer;
    private DispatcherTimer? _warmTimer;
    private DateTimeOffset _lastActivity;
    private bool _ended;

    public RoleLayout Layout { get; }
    public IReadOnlyList<NavEntryViewModel> NavEntries { get; }
    public ConnectivityStatusViewModel Connectivity { get; }
    public ConflictDialogViewModel Conflicts { get; }
    public string RestaurantName { get; }
    public string UserName { get; }
    public string UserInitials { get; }
    public string UserRoleLabel { get; }

    /// <summary>The sidebar's small-caps heading, "GESTIÓN" or "SALA".</summary>
    public string SectionHeading => Layout.SectionLabel.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("es-ES"));

    public object? CurrentContent => _nav.CurrentViewModel;
    public string? ActiveRoute => _nav.CurrentRoute;

    /// <summary>The kitchen screen takes the whole monitor, whoever opens it.</summary>
    public bool IsKitchenScreen => ActiveRoute == Routes.Kitchen;

    public bool ShowsSidebar => Layout.ShowsSidebar && !IsKitchenScreen;

    /// <summary>The shift is over: the shell disposes this workspace and shows the sign-in screen.</summary>
    public event Action<ShiftEndReason>? EndRequested;

    public WorkspaceViewModel(
        SessionState session,
        INavigationService nav,
        ConnectivityStatusViewModel connectivity,
        PendingOrdersCounter pendingOrders,
        RestaurantGateway gateway,
        TerminalPreferencesStore preferences,
        IOptions<ShiftOptions> options,
        TimeProvider time)
    {
        var user = session.CurrentUser ?? throw new InvalidOperationException("A shift needs a signed-in user.");
        var role = StaffRoles.Parse(user.Role)
            ?? throw new InvalidOperationException($"Role {user.Role} has no screens on a terminal.");

        _nav = nav;
        _pendingOrders = pendingOrders;
        _gateway = gateway;
        _preferences = preferences;
        Conflicts = new ConflictDialogViewModel(gateway.Queue, time);
        _time = time;
        _idleTimeout = options.Value.IdleTimeout;
        Connectivity = connectivity;
        Layout = Routes.For(role);
        NavEntries = Layout.ShowsSidebar ? [.. Layout.Destinations.Select(d => new NavEntryViewModel(d))] : [];
        RestaurantName = session.CurrentRestaurant?.Name ?? "";
        UserName = user.DisplayName;
        UserInitials = user.Initials;
        UserRoleLabel = StaffRoles.Label(role);

        _nav.Navigated += OnNavigated;
        _pendingOrders.Changed += OnPendingOrdersChanged;
    }

    /// <summary>Opens the role's home screen, starts the badge count and the inactivity timer.</summary>
    public void Start()
    {
        _lastActivity = _time.GetUtcNow();
        _nav.NavigateTo(Layout.HomeRoute);
        if (Layout.ShowsSidebar) _ = _pendingOrders.StartAsync();

        _idleTimer = new DispatcherTimer(IdleCheckInterval, DispatcherPriority.Background, (_, _) => CheckIdle());
        _idleTimer.Start();

        _ = _gateway.WarmAsync();
        _warmTimer = new DispatcherTimer(WarmInterval, DispatcherPriority.Background, (_, _) => _ = _gateway.WarmAsync());
        _warmTimer.Start();
    }

    [RelayCommand]
    private void Navigate(NavEntryViewModel entry)
    {
        RegisterActivity();
        if (entry.RouteKey != ActiveRoute) _nav.NavigateTo(entry.RouteKey);
    }

    [RelayCommand]
    private void EndShift() => End(ShiftEndReason.SignedOut);

    /// <summary>"Salir" on the kitchen screen: the kitchen's own shift ends; anyone else goes back
    /// to their home screen.</summary>
    [RelayCommand]
    private void ExitKitchen()
    {
        RegisterActivity();
        if (Layout.IsKitchenMode) End(ShiftEndReason.SignedOut);
        else _nav.NavigateTo(Layout.HomeRoute);
    }

    /// <summary>Someone touched the terminal: the inactivity countdown starts again.</summary>
    public void RegisterActivity() => _lastActivity = _time.GetUtcNow();

    /// <summary>Kitchen staff work with their hands full and the kitchen screen has to stay up, so
    /// neither a kitchen shift nor anyone looking at the kitchen screen is closed for inactivity.
    /// Nor is any shift without the network: nobody could sign in again.</summary>
    public bool ClosesWhenIdle => !Layout.IsKitchenMode && !IsKitchenScreen && !_gateway.IsOffline;

    private TimeSpan IdleTimeout => _preferences.Current.IdleMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : _idleTimeout;

    internal void CheckIdle()
    {
        if (!ClosesWhenIdle)
        {
            // Leaving the kitchen screen, or the network coming back, gives a full timeout, not whatever was left before.
            RegisterActivity();
            return;
        }
        if (_time.GetUtcNow() - _lastActivity >= IdleTimeout) End(ShiftEndReason.Idle);
    }

    private void End(ShiftEndReason reason)
    {
        if (_ended) return;
        _ended = true;
        _idleTimer?.Stop();
        _warmTimer?.Stop();
        EndRequested?.Invoke(reason);
    }

    private void OnNavigated(object? _)
    {
        foreach (var entry in NavEntries) entry.IsActive = entry.RouteKey == ActiveRoute;
        OnPropertyChanged(nameof(CurrentContent));
        OnPropertyChanged(nameof(ActiveRoute));
        OnPropertyChanged(nameof(IsKitchenScreen));
        OnPropertyChanged(nameof(ShowsSidebar));
    }

    private void OnPendingOrdersChanged()
    {
        // Counts arrive from HTTP continuations and hub callbacks on pool threads.
        if (Dispatcher.UIThread.CheckAccess()) ApplyPendingOrders();
        else Dispatcher.UIThread.Post(ApplyPendingOrders);
    }

    private void ApplyPendingOrders()
    {
        var entry = NavEntries.FirstOrDefault(e => e.RouteKey == Routes.Orders);
        if (entry is not null) entry.BadgeCount = _pendingOrders.Count ?? 0;
    }

    public void Dispose()
    {
        _ended = true;
        _idleTimer?.Stop();
        _warmTimer?.Stop();
        Conflicts.Dispose();
        _nav.Navigated -= OnNavigated;
        _pendingOrders.Changed -= OnPendingOrdersChanged;
        EndRequested = null;
    }
}
