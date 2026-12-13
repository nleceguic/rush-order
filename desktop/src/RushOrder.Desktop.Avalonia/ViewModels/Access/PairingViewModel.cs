using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Results;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

public enum PairingStep { Credentials, Terminal, Demo }

/// <summary>First run of a terminal: an owner or manager signs in, names the terminal and picks
/// the restaurant, and the token the API returns is stored encrypted. The sign-in used here is
/// only for pairing; it is closed once the terminal is paired. A demo build already carries the
/// demo terminal's token: it only asks the API whose terminal that is.</summary>
public sealed partial class PairingViewModel : ObservableObject
{
    public const int MaxNameLength = 60;

    private readonly AuthApiClient _auth;
    private readonly TerminalApiClient _terminals;
    private readonly ITerminalCredentialStore _store;
    private readonly IAccessFlow _flow;
    private readonly ILogger<PairingViewModel> _logger;
    private readonly string? _demoToken;
    private LoginResponse? _pairingSession;

    public CredentialsFormViewModel Credentials { get; }

    [ObservableProperty] private PairingStep _step = PairingStep.Credentials;
    [ObservableProperty] private IReadOnlyList<RestaurantDto> _restaurants = [];
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PairCommand))] private RestaurantDto? _selectedRestaurant;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PairCommand))] private string _terminalName = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(PairCommand)), NotifyPropertyChangedFor(nameof(PairLabel))]
    private bool _isBusy;
    [ObservableProperty] private string? _error;

    public bool ChoosesRestaurant => Restaurants.Count > 1;
    public string PairLabel => IsBusy ? "Emparejando…" : "Emparejar terminal";
    public string ConnectDemoLabel => IsBusy ? "Conectando…" : "Reintentar";

    public PairingViewModel(
        AuthApiClient auth, TerminalApiClient terminals, ITerminalCredentialStore store, IAccessFlow flow,
        ILogger<PairingViewModel> logger, string? demoToken = null)
    {
        _auth = auth;
        _terminals = terminals;
        _store = store;
        _flow = flow;
        _logger = logger;
        _demoToken = string.IsNullOrWhiteSpace(demoToken) ? null : demoToken;
        Credentials = new CredentialsFormViewModel(auth) { Authenticated = OnAuthenticatedAsync, ActionLabel = "Continuar" };
        if (_demoToken is not null) Step = PairingStep.Demo;
    }

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(ConnectDemoLabel));

    /// <summary>Connects a demo build to the demo terminal; on any other build, does nothing.</summary>
    public Task StartAsync() => _demoToken is null ? Task.CompletedTask : ConnectDemoAsync();

    private bool CanConnectDemo() => !IsBusy && _demoToken is not null;

    [RelayCommand(CanExecute = nameof(CanConnectDemo))]
    private async Task ConnectDemoAsync()
    {
        IsBusy = true;
        ConnectDemoCommand.NotifyCanExecuteChanged();
        Error = null;
        try
        {
            var result = await _terminals.DescribeAsync(_demoToken!);
            if (!result.IsSuccess)
            {
                _logger.LogWarning("The demo terminal could not be reached: {Kind}", result.Error!.Kind);
                Error = result.Error!.Kind switch
                {
                    ApiErrorKind.Offline => AccessMessages.Offline,
                    ApiErrorKind.Unauthorized => "La demo ya no acepta este terminal. Descarga la última versión de la aplicación.",
                    _ => AccessMessages.Unexpected,
                };
                return;
            }

            var info = result.Value!;
            var credential = new TerminalCredential(_demoToken!, info.TerminalId, info.TerminalName, info.RestaurantId, info.RestaurantName);
            if (TrySave(credential)) _flow.CompletePairing(credential);
        }
        finally
        {
            IsBusy = false;
            ConnectDemoCommand.NotifyCanExecuteChanged();
        }
    }

    private bool TrySave(TerminalCredential credential)
    {
        try
        {
            _store.Save(credential);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _logger.LogError(ex, "The terminal credential could not be stored");
            Error = "El terminal se ha emparejado pero no se ha podido guardar en este equipo. Revisa los permisos de la carpeta de datos.";
            return false;
        }
    }

    partial void OnRestaurantsChanged(IReadOnlyList<RestaurantDto> value) => OnPropertyChanged(nameof(ChoosesRestaurant));

    private async Task<string?> OnAuthenticatedAsync(LoginResponse response)
    {
        if (StaffRoles.Parse(response.User?.Role) is not (StaffRole.Owner or StaffRole.Manager))
        {
            await CloseSessionAsync(response);
            return "Solo el propietario o un encargado pueden emparejar un terminal.";
        }

        var restaurants = await _auth.GetRestaurantsAsync(response.AccessToken!);
        if (!restaurants.IsSuccess)
            return restaurants.Error!.Kind == ApiErrorKind.Offline ? AccessMessages.Offline : AccessMessages.Unexpected;

        // An owner sees every restaurant of the business; a manager only those assigned to them.
        var assigned = response.User!.Restaurants ?? [];
        var available = restaurants.Value!.Where(r => assigned.Count == 0 || assigned.Contains(r.Id)).ToList();
        if (available.Count == 0)
        {
            await CloseSessionAsync(response);
            return "Esta cuenta no tiene ningún restaurante asignado.";
        }

        _pairingSession = response;
        Restaurants = available;
        SelectedRestaurant = available[0];
        Error = null;
        Step = PairingStep.Terminal;
        return null;
    }

    private bool CanPair() =>
        !IsBusy && SelectedRestaurant is not null && TerminalName.Trim().Length is > 0 and <= MaxNameLength;

    [RelayCommand(CanExecute = nameof(CanPair))]
    private async Task PairAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var restaurant = SelectedRestaurant!;
            var name = TerminalName.Trim();
            var result = await _terminals.PairAsync(_pairingSession!.AccessToken!, restaurant.Id, name);
            if (!result.IsSuccess)
            {
                Error = result.Error! switch
                {
                    { Kind: ApiErrorKind.Offline } => AccessMessages.Offline,
                    { Kind: ApiErrorKind.Unauthorized } => "La sesión ha caducado. Vuelve a introducir tus datos.",
                    { Kind: ApiErrorKind.Forbidden } => "Solo el propietario o un encargado pueden emparejar un terminal.",
                    _ => AccessMessages.Unexpected,
                };
                if (result.Error!.Kind == ApiErrorKind.Unauthorized) Back();
                return;
            }

            var paired = result.Value!;
            var credential = new TerminalCredential(paired.Token, paired.Terminal.Id, paired.Terminal.Name, restaurant.Id, restaurant.Name);
            if (!TrySave(credential)) return;

            await CloseSessionAsync(_pairingSession);
            _pairingSession = null;
            _flow.CompletePairing(credential);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Back()
    {
        if (_pairingSession is { } session) _ = CloseSessionAsync(session);
        _pairingSession = null;
        Credentials.RestartCommand.Execute(null);
        Step = PairingStep.Credentials;
    }

    /// <summary>Revokes the refresh token of the pairing sign-in; nothing else will use it. A failure
    /// leaves a token that expires on its own, so it is only logged.</summary>
    private async Task CloseSessionAsync(LoginResponse session)
    {
        if (session is not { AccessToken: { } access, RefreshToken: { } refresh }) return;
        var result = await _auth.LogoutAsync(access, refresh);
        if (!result.IsSuccess) _logger.LogInformation("Could not close the pairing session: {Kind}", result.Error!.Kind);
    }
}
