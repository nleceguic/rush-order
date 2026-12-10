using System.Globalization;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

public enum StaffListState { Loading, Ready, Empty, Error, Offline, TerminalRevoked }

public sealed partial class StaffMemberViewModel : ObservableObject
{
    public TerminalStaffMemberDto Member { get; }
    public Guid UserId => Member.UserId;
    public string DisplayName => Member.DisplayName;
    public string Initials => Member.Initials;
    public string RoleLabel { get; }

    public StaffMemberViewModel(TerminalStaffMemberDto member)
    {
        Member = member;
        RoleLabel = StaffRoles.Parse(member.Role) is { } role ? StaffRoles.Label(role) : member.Role;
    }
}

public sealed record PinDot(bool IsFilled);

/// <summary>"¿Quién empieza turno?": the terminal's staff, a PIN pad and the shift start. The PIN
/// is 4 to 6 digits; the shift can start from the fourth. The API locks a person out on this
/// terminal for five minutes after five wrong PINs, and the pad stays disabled for them meanwhile.</summary>
public sealed partial class LoginViewModel : ObservableObject, IObserver<ConnectivitySnapshot>, IDisposable
{
    public const int MinPinLength = 4;
    public const int MaxPinLength = 6;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    // The API's lockout message; any other refused PIN is a wrong one.
    private const string ApiLockoutMessage = "Too many failed attempts";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private readonly TerminalApiClient _terminals;
    private readonly TimeProvider _time;
    private readonly IAccessFlow _flow;
    private readonly IDisposable _connectivitySubscription;
    private readonly Dictionary<Guid, DateTimeOffset> _lockedUntil = new();
    private DispatcherTimer? _clock;
    private CancellationTokenSource? _staffLoad;

    public TerminalCredential Terminal { get; }
    public string RestaurantName => Terminal.RestaurantName;

    [ObservableProperty] private string _clockTime = "";
    [ObservableProperty] private string _clockDate = "";
    [ObservableProperty] private ConnectivityIndicator _connection = ConnectivityIndicator.Checking;
    [ObservableProperty] private string _connectionLabel = "";

    [ObservableProperty] private StaffListState _staffState = StaffListState.Loading;
    [ObservableProperty] private IReadOnlyList<StaffMemberViewModel> _staff = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanType), nameof(StartLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartShiftCommand), nameof(PressDigitCommand), nameof(BackspaceCommand))]
    private StaffMemberViewModel? _selectedStaff;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Dots), nameof(StartLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartShiftCommand), nameof(BackspaceCommand))]
    private string _pin = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanType), nameof(StartLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartShiftCommand), nameof(PressDigitCommand), nameof(BackspaceCommand))]
    private bool _isBusy;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanType), nameof(StartLabel))]
    [NotifyCanExecuteChangedFor(nameof(StartShiftCommand), nameof(PressDigitCommand), nameof(BackspaceCommand))]
    private bool _isSelectedLocked;

    [ObservableProperty] private string? _error;

    /// <summary>Shown above the profiles until someone starts typing, e.g. why the last shift closed.</summary>
    [ObservableProperty] private string? _notice;

    public LoginViewModel(
        TerminalCredential terminal, TerminalApiClient terminals, ConnectivityService connectivity,
        TimeProvider time, IAccessFlow flow, string? notice = null)
    {
        Terminal = terminal;
        _terminals = terminals;
        _time = time;
        _flow = flow;
        _notice = notice;
        UpdateClock();
        _connectivitySubscription = connectivity.Subscribe(this);
    }

    /// <summary>Four dots, or as many as the PIN has digits once it goes past four.</summary>
    public IReadOnlyList<PinDot> Dots =>
        [.. Enumerable.Range(0, Math.Max(MinPinLength, Pin.Length)).Select(i => new PinDot(i < Pin.Length))];

    public bool CanType => SelectedStaff is not null && !IsBusy && !IsSelectedLocked;

    public string StartLabel => IsBusy ? "Comprobando…" : CanStartShift() ? "Empezar turno" : "Introduce tu PIN";

    /// <summary>Loads the staff and starts the clock; the view calls it once it is on screen.</summary>
    public Task StartAsync()
    {
        _clock ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Tick());
        _clock.Start();
        return LoadStaffAsync();
    }

    [RelayCommand]
    private async Task LoadStaffAsync()
    {
        _staffLoad?.Cancel();
        var load = _staffLoad = new CancellationTokenSource();

        StaffState = StaffListState.Loading;
        Result<IReadOnlyList<TerminalStaffMemberDto>> result;
        try
        {
            result = await _terminals.GetStaffAsync(Terminal.Token, load.Token);
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            return;
        }

        if (!result.IsSuccess)
        {
            StaffState = result.Error!.Kind switch
            {
                ApiErrorKind.Offline => StaffListState.Offline,
                ApiErrorKind.Unauthorized => StaffListState.TerminalRevoked,
                _ => StaffListState.Error,
            };
            return;
        }

        var previous = SelectedStaff?.UserId;
        Staff = [.. result.Value!.Select(m => new StaffMemberViewModel(m))];
        SelectedStaff = Staff.FirstOrDefault(s => s.UserId == previous);
        StaffState = Staff.Count == 0 ? StaffListState.Empty : StaffListState.Ready;
    }

    partial void OnSelectedStaffChanged(StaffMemberViewModel? value)
    {
        Pin = "";
        Error = null;
        RefreshLock();
        if (IsSelectedLocked) Error = LockedMessage;
    }

    private bool CanPressDigit() => CanType && Pin.Length < MaxPinLength;

    [RelayCommand(CanExecute = nameof(CanPressDigit))]
    private void PressDigit(string digit)
    {
        if (digit is not { Length: 1 } || !char.IsAsciiDigit(digit[0])) return;
        Pin += digit;
        Error = null;
        Notice = null;
    }

    private bool CanBackspace() => CanType && Pin.Length > 0;

    [RelayCommand(CanExecute = nameof(CanBackspace))]
    private void Backspace() => Pin = Pin[..^1];

    private bool CanStartShift() => CanType && Pin.Length >= MinPinLength;

    [RelayCommand(CanExecute = nameof(CanStartShift))]
    private async Task StartShiftAsync()
    {
        var member = SelectedStaff!;
        IsBusy = true;
        Error = null;
        try
        {
            var result = await _terminals.PinLoginAsync(Terminal.Token, member.UserId, Pin);
            if (!ReferenceEquals(member, SelectedStaff)) return;

            if (result.IsSuccess)
            {
                var refusal = _flow.StartShift(result.Value!, member.DisplayName, member.Initials);
                if (refusal is not null)
                {
                    Pin = "";
                    Error = refusal;
                }
                return;
            }

            Pin = "";
            var error = result.Error!;
            switch (error)
            {
                case { Kind: ApiErrorKind.Unauthorized }:
                    StaffState = StaffListState.TerminalRevoked;
                    break;
                case { StatusCode: 422 } when error.Message.StartsWith(ApiLockoutMessage, StringComparison.Ordinal):
                    _lockedUntil[member.UserId] = _time.GetUtcNow() + LockoutDuration;
                    RefreshLock();
                    Error = LockedMessage;
                    break;
                case { StatusCode: 400 or 422 }:
                    Error = "PIN incorrecto. Vuelve a intentarlo.";
                    break;
                case { StatusCode: 429 }:
                    Error = AccessMessages.TooManyRequests;
                    break;
                case { Kind: ApiErrorKind.Offline }:
                    Error = AccessMessages.Offline;
                    break;
                default:
                    Error = AccessMessages.Unexpected;
                    break;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SignInWithEmail() => _flow.ShowEmailLogin([.. Staff.Select(s => s.Member)]);

    [RelayCommand]
    private void PairAgain() => _flow.ShowPairing();

    /// <summary>The physical keyboard: digits on either row or the numpad, Backspace, Enter to start
    /// and Escape to clear. Returns whether the key was used.</summary>
    public bool HandleKey(Key key)
    {
        var digit = key switch
        {
            >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
            >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (key - Key.NumPad0)),
            _ => (char?)null,
        };

        if (digit is { } d)
        {
            if (PressDigitCommand.CanExecute(d.ToString())) PressDigitCommand.Execute(d.ToString());
            return true;
        }

        switch (key)
        {
            case Key.Back:
                if (BackspaceCommand.CanExecute(null)) BackspaceCommand.Execute(null);
                return true;
            case Key.Escape:
                if (CanType) Pin = "";
                return true;
            case Key.Enter:
                // Left alone when there is nothing to start, so Enter still presses a focused button.
                if (!StartShiftCommand.CanExecute(null)) return false;
                StartShiftCommand.Execute(null);
                return true;
            default:
                return false;
        }
    }

    private string LockedMessage
    {
        get
        {
            var left = _lockedUntil.TryGetValue(SelectedStaff?.UserId ?? Guid.Empty, out var until)
                ? until - _time.GetUtcNow()
                : TimeSpan.Zero;
            var minutes = Math.Max(1, (int)Math.Ceiling(left.TotalMinutes));
            return $"Demasiados intentos fallidos. Podrás volver a intentarlo en {minutes} min.";
        }
    }

    internal void Tick()
    {
        UpdateClock();
        var wasLocked = IsSelectedLocked;
        RefreshLock();
        if (IsSelectedLocked) Error = LockedMessage;
        else if (wasLocked) Error = null;
    }

    private void RefreshLock()
    {
        var now = _time.GetUtcNow();
        foreach (var expired in _lockedUntil.Where(l => l.Value <= now).Select(l => l.Key).ToList())
            _lockedUntil.Remove(expired);
        IsSelectedLocked = SelectedStaff is { } member && _lockedUntil.ContainsKey(member.UserId);
    }

    private void UpdateClock()
    {
        var now = _time.GetLocalNow();
        ClockTime = now.ToString("HH:mm", Spanish);
        var date = now.ToString("dddd, d 'de' MMMM", Spanish);
        ClockDate = char.ToUpper(date[0], Spanish) + date[1..];
    }

    void IObserver<ConnectivitySnapshot>.OnNext(ConnectivitySnapshot value)
    {
        // Reported from HTTP handlers and the health probe on pool threads.
        if (Dispatcher.UIThread.CheckAccess()) ApplyConnectivity(value);
        else Dispatcher.UIThread.Post(() => ApplyConnectivity(value));
    }

    private void ApplyConnectivity(ConnectivitySnapshot value)
    {
        (Connection, var label) = value.Api switch
        {
            ApiConnectionStatus.Online => (ConnectivityIndicator.Online, "Conectado al servidor"),
            ApiConnectionStatus.Offline => (ConnectivityIndicator.Offline, "Sin conexión con el servidor"),
            _ => (ConnectivityIndicator.Checking, "Conectando…"),
        };
        ConnectionLabel = $"{label} · {Terminal.TerminalName}";

        // The list could not load for lack of a network; load it as soon as the API answers again.
        if (value.Api == ApiConnectionStatus.Online && StaffState == StaffListState.Offline && _clock is not null)
            LoadStaffCommand.Execute(null);
    }

    void IObserver<ConnectivitySnapshot>.OnError(Exception error) { }
    void IObserver<ConnectivitySnapshot>.OnCompleted() { }

    public void Dispose()
    {
        _staffLoad?.Cancel();
        _clock?.Stop();
        _connectivitySubscription.Dispose();
    }
}
