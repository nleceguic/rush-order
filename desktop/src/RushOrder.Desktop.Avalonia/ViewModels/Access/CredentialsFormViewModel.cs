using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

/// <summary>Email and password, then the authenticator code when the account has MFA on. Used to
/// pair the terminal and for the email sign-in; what happens with the tokens is up to the owner,
/// through <see cref="Authenticated"/>, which returns an error to show or null.</summary>
public sealed partial class CredentialsFormViewModel : ObservableObject
{
    private readonly AuthApiClient _auth;
    private string? _tempToken;

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SubmitCommand))] private string _email = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SubmitCommand))] private string _password = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SubmitCommand))] private string _mfaCode = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SubmitLabel))] private bool _isMfaStep;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SubmitCommand)), NotifyPropertyChangedFor(nameof(SubmitLabel))]
    private bool _isBusy;
    [ObservableProperty] private string? _error;

    public required Func<LoginResponse, Task<string?>> Authenticated { get; init; }

    /// <summary>Text of the submit button when not busy.</summary>
    public string ActionLabel { get; init; } = "Entrar";

    public string SubmitLabel => IsBusy ? "Comprobando…" : IsMfaStep ? "Verificar código" : ActionLabel;

    public CredentialsFormViewModel(AuthApiClient auth) => _auth = auth;

    private bool CanSubmit() => !IsBusy && (IsMfaStep
        ? MfaCode.Trim().Length > 0
        : Email.Trim().Length > 0 && Password.Length > 0);

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        IsBusy = true;
        Error = null;
        try
        {
            var result = IsMfaStep
                ? await _auth.VerifyMfaAsync(_tempToken!, MfaCode.Trim())
                : await _auth.LoginAsync(Email.Trim(), Password);

            if (!result.IsSuccess)
            {
                Error = Describe(result.Error!, IsMfaStep);
                return;
            }

            var response = result.Value!;
            if (response.RequiresMfa)
            {
                _tempToken = response.TempToken;
                IsMfaStep = true;
                return;
            }

            Error = await Authenticated(response);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Back to email and password, for a code that will not come or a mistyped account.</summary>
    [RelayCommand]
    private void Restart()
    {
        _tempToken = null;
        IsMfaStep = false;
        MfaCode = "";
        Password = "";
        Error = null;
    }

    private static string Describe(ApiError error, bool mfaStep) => error switch
    {
        { Kind: ApiErrorKind.Offline } => AccessMessages.Offline,
        { StatusCode: 429 } => AccessMessages.TooManyRequests,
        // Also an expired MFA step: the code screen is only valid for a few minutes.
        { StatusCode: 400 or 401 or 404 or 422 } => mfaStep
            ? "Código incorrecto o caducado. Vuelve a intentarlo."
            : "Email o contraseña incorrectos.",
        _ => AccessMessages.Unexpected,
    };
}

internal static class AccessMessages
{
    public const string Offline = "No hay conexión con el servidor. Comprueba la red e inténtalo de nuevo.";
    public const string TooManyRequests = "Demasiados intentos seguidos. Espera un minuto e inténtalo de nuevo.";
    public const string Unexpected = "El servidor no ha podido completar la operación. Inténtalo de nuevo.";
}
