using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

/// <summary>What the main window shows: pairing on a terminal that has no credential, then the
/// PIN sign-in, and a <see cref="WorkspaceViewModel"/> for each shift. A shift lives in its own
/// service scope; ending it disposes the scope (screens, badge counter, their hub handlers) and
/// signs the session out, which closes the hub connection.</summary>
public sealed partial class ShellViewModel : ObservableObject, IAccessFlow, IDisposable
{
    // Long enough for a working network to revoke the session, short enough not to hold up an update without one.
    private static readonly TimeSpan RevokeLimit = TimeSpan.FromSeconds(2);

    // Ample for the installer to replace the app and open it again; a shift saved earlier was
    // left behind by an install that never happened, and nobody is waiting for it.
    private static readonly TimeSpan ResumeLimit = TimeSpan.FromMinutes(5);

    private readonly ITerminalCredentialStore _store;
    private readonly SessionState _session;
    private readonly IServiceScopeFactory _scopes;
    private readonly AuthApiClient _auth;
    private readonly TerminalApiClient _terminals;
    private readonly ConnectivityService _connectivity;
    private readonly UpdateService _updates;
    private readonly ShiftResumeStore _resume;
    private readonly TimeProvider _time;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<ShellViewModel> _logger;
    private readonly string? _demoToken;
    private TerminalCredential? _terminal;
    private IServiceScope? _shiftScope;

    /// <summary>A <see cref="PairingViewModel"/>, <see cref="LoginViewModel"/>,
    /// <see cref="EmailLoginViewModel"/> or <see cref="WorkspaceViewModel"/>.</summary>
    [ObservableProperty] private object? _current;

    /// <summary>A demo build, connected to the public demo: every screen says its data is reset
    /// every night.</summary>
    public bool IsDemo => _demoToken is not null;

    /// <summary>The kitchen screen takes the whole monitor.</summary>
    [ObservableProperty] private bool _isFullScreen;

    public ShellViewModel(
        ITerminalCredentialStore store,
        SessionState session,
        IServiceScopeFactory scopes,
        AuthApiClient auth,
        TerminalApiClient terminals,
        ConnectivityService connectivity,
        UpdateService updates,
        ShiftResumeStore resume,
        TimeProvider time,
        ILoggerFactory loggerFactory,
        IOptions<DemoOptions> demo)
    {
        _demoToken = demo.Value.IsDemo ? demo.Value.TerminalToken : null;
        _store = store;
        _session = session;
        _scopes = scopes;
        _auth = auth;
        _terminals = terminals;
        _connectivity = connectivity;
        _updates = updates;
        _resume = resume;
        _time = time;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<ShellViewModel>();
        _session.Changed += OnSessionChanged;
        _updates.InstallDuringShiftRequested += OnInstallDuringShiftRequested;
    }

    public void Start()
    {
        _terminal = _store.Load();
        var resume = _resume.Take();
        // A demo build signs in as the demo terminal, whatever this machine was paired as before.
        if (_terminal is null || (_demoToken is not null && _terminal.Token != _demoToken)) ShowPairingScreen();
        else if (resume is not null && resume.TerminalId == _terminal.TerminalId && _time.GetUtcNow() - resume.SavedAt < ResumeLimit)
            _ = ResumeShiftAsync(resume);
        else ShowPinLogin();
    }

    /// <summary>Reopens the shift that was on screen when an update was installed during it.</summary>
    private async Task ResumeShiftAsync(ShiftResume resume)
    {
        ShowPinLogin("Actualización instalada. Recuperando el turno…");
        var refreshed = await _auth.RefreshAsync(resume.RefreshToken);
        // Someone may have signed in by hand meanwhile.
        if (Current is not LoginViewModel) return;

        if (refreshed.Value is not { } tokens)
        {
            _logger.LogInformation("Could not reopen the shift of {UserId} after the update: {Kind}", resume.User.Id, refreshed.Error?.Kind);
            ShowPinLogin("Actualización instalada. Vuelve a entrar.");
            return;
        }

        var user = resume.User;
        var signIn = new LoginResponse(false, null, tokens.AccessToken, tokens.RefreshToken, tokens.ExpiresAt,
            new AuthUserDto(user.Id, user.Email, user.Role, null));
        if (StartShift(signIn, user.DisplayName, user.Initials) is { } error) ShowPinLogin(error);
    }

    /// <summary>A quiet kitchen screen is installing an update. The shift is not closed: its session
    /// is saved for the new version to reopen, and the token stays valid, so it is not revoked.</summary>
    private void OnInstallDuringShiftRequested()
    {
        if (Current is not WorkspaceViewModel || _terminal is null) return;
        if (_session is not { CurrentUser: { } user, Tokens: { } tokens }) return;

        try
        {
            _resume.Save(new ShiftResume(_terminal.TerminalId, user, tokens.RefreshToken, _time.GetUtcNow()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            // Restarting now would leave the kitchen on the sign-in screen; the update waits for the shift to end.
            _logger.LogWarning(ex, "Could not keep the shift across the update");
            return;
        }

        _logger.LogInformation("Installing the update during the shift of {UserId}", user.Id);
        if (!_updates.InstallAndRestart()) _resume.Clear();
    }

    /// <summary>Any touch, click or key press on the window.</summary>
    public void RegisterActivity() => (Current as WorkspaceViewModel)?.RegisterActivity();

    public string? StartShift(LoginResponse signIn, string displayName, string initials)
    {
        if (_terminal is null) throw new InvalidOperationException("A shift needs a paired terminal.");
        if (signIn is not { AccessToken: { } access, RefreshToken: { } refresh, ExpiresAt: { } expires, User: { } user })
            return AccessMessages.Unexpected;
        if (StaffRoles.Parse(user.Role) is null)
            return "Tu cuenta no tiene acceso a los terminales del restaurante.";

        _session.SetRestaurant(new RestaurantInfo(_terminal.RestaurantId, _terminal.RestaurantName, null));
        _session.SignIn(new UserInfo(user.Id, user.Email, displayName, initials, user.Role), new AuthTokens(access, refresh, expires));

        _shiftScope = _scopes.CreateScope();
        // Listens for the whole shift and goes with the scope when it ends.
        _shiftScope.ServiceProvider.GetRequiredService<NewOrderAlert>();
        var workspace = _shiftScope.ServiceProvider.GetRequiredService<WorkspaceViewModel>();
        workspace.EndRequested += EndShift;
        workspace.Start();

        _logger.LogInformation("Shift started for {Role} {UserId} on {Terminal}", user.Role, user.Id, _terminal.TerminalId);
        IsFullScreen = workspace.IsKitchenScreen;
        workspace.PropertyChanged += OnWorkspacePropertyChanged;
        Show(workspace);
        return null;
    }

    public void ShowPinLogin(string? notice = null)
    {
        var login = new LoginViewModel(_terminal!, _terminals, _connectivity, _time, this, notice);
        Show(login);
        _ = login.StartAsync();
    }

    public void ShowEmailLogin(IReadOnlyList<TerminalStaffMemberDto> staff) =>
        Show(new EmailLoginViewModel(_auth, _terminal!, staff, this));

    public void ShowPairing()
    {
        _logger.LogInformation("Forgetting terminal {Terminal} to pair it again", _terminal?.TerminalId);
        _store.Clear();
        _terminal = null;
        ShowPairingScreen();
    }

    public void CompletePairing(TerminalCredential credential)
    {
        _logger.LogInformation("Paired as terminal {Terminal} for restaurant {Restaurant}", credential.TerminalId, credential.RestaurantId);
        _terminal = credential;
        ShowPinLogin();
    }

    private void ShowPairingScreen()
    {
        var pairing = new PairingViewModel(
            _auth, _terminals, _store, this, _loggerFactory.CreateLogger<PairingViewModel>(), _demoToken);
        Show(pairing);
        _ = pairing.StartAsync();
    }

    internal void EndShift(ShiftEndReason reason)
    {
        if (Current is not WorkspaceViewModel workspace) return;
        workspace.PropertyChanged -= OnWorkspacePropertyChanged;
        _logger.LogInformation("Shift ended: {Reason}", reason);

        var tokens = _session.Tokens;
        _shiftScope?.Dispose();
        _shiftScope = null;
        _session.SignOut();
        IsFullScreen = false;

        // The shift may have renamed the terminal, or taken its pairing away.
        _terminal = _store.Load();
        if (_terminal is null)
        {
            ShowPairingScreen();
            return;
        }

        // An expired session interrupts someone who is working; they need to sign in again, not wait.
        var installsUpdate = _updates.IsReady && reason is not ShiftEndReason.SessionExpired;
        ShowPinLogin(installsUpdate ? "Instalando una actualización. La aplicación se reiniciará en unos segundos." : reason switch
        {
            ShiftEndReason.Idle => "Turno cerrado por inactividad.",
            ShiftEndReason.SessionExpired => "La sesión ha caducado. Vuelve a entrar.",
            _ => null,
        });

        var revoked = tokens is null ? Task.CompletedTask : RevokeAsync(tokens);
        if (installsUpdate) _ = InstallUpdateAsync(revoked);
    }

    private async Task InstallUpdateAsync(Task revoked)
    {
        await Task.WhenAny(revoked, Task.Delay(RevokeLimit));
        // Someone quick may have started the next shift; the update then waits for that one to end.
        if (Current is WorkspaceViewModel) return;
        if (!_updates.InstallAndRestart() && Current is LoginViewModel) ShowPinLogin();
    }

    /// <summary>Revokes the shift's refresh token so it cannot be replayed from this machine. Off
    /// the screen change: the next person should not wait on the network to see the sign-in.</summary>
    private async Task RevokeAsync(AuthTokens tokens)
    {
        var result = await _auth.LogoutAsync(tokens.AccessToken, tokens.RefreshToken);
        if (!result.IsSuccess) _logger.LogInformation("Could not revoke the shift's session: {Kind}", result.Error!.Kind);
    }

    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceViewModel.IsKitchenScreen))
            IsFullScreen = ((WorkspaceViewModel)sender!).IsKitchenScreen;
    }

    /// <summary>The session can also end without the workspace asking, when a token refresh is
    /// refused; the shift is closed the same way.</summary>
    private void OnSessionChanged()
    {
        if (_session.IsAuthenticated) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_session.IsAuthenticated) EndShift(ShiftEndReason.SessionExpired);
        });
    }

    private void Show(object screen)
    {
        var previous = Current;
        Current = screen;
        if (previous is not WorkspaceViewModel && previous is IDisposable disposable) disposable.Dispose();
    }

    public void Dispose()
    {
        _session.Changed -= OnSessionChanged;
        _updates.InstallDuringShiftRequested -= OnInstallDuringShiftRequested;
        (Current as IDisposable)?.Dispose();
        _shiftScope?.Dispose();
    }
}
