using CommunityToolkit.Mvvm.Input;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

/// <summary>"Entrar con email y contraseña" on a paired terminal: for staff without a PIN yet, or
/// who have forgotten it. The shift that starts is the same as with a PIN.</summary>
public sealed partial class EmailLoginViewModel
{
    private readonly IAccessFlow _flow;
    private readonly TerminalCredential _terminal;
    private readonly IReadOnlyList<TerminalStaffMemberDto> _staff;

    public CredentialsFormViewModel Credentials { get; }
    public string RestaurantName => _terminal.RestaurantName;
    public string TerminalName => _terminal.TerminalName;

    public EmailLoginViewModel(
        AuthApiClient auth, TerminalCredential terminal, IReadOnlyList<TerminalStaffMemberDto> staff, IAccessFlow flow)
    {
        _flow = flow;
        _terminal = terminal;
        _staff = staff;
        Credentials = new CredentialsFormViewModel(auth) { Authenticated = OnAuthenticatedAsync, ActionLabel = "Empezar turno" };
    }

    private Task<string?> OnAuthenticatedAsync(LoginResponse response)
    {
        var user = response.User!;
        if (user.Restaurants is { Count: > 0 } restaurants && !restaurants.Contains(_terminal.RestaurantId))
            return Task.FromResult<string?>($"Esta cuenta no trabaja en {_terminal.RestaurantName}.");

        // The sign-in answer carries no name; the staff list does, for anyone with a PIN.
        var member = _staff.FirstOrDefault(s => s.UserId == user.Id);
        var name = member?.DisplayName ?? user.Email;
        var initials = member?.Initials ?? InitialsOf(user.Email);
        return Task.FromResult(_flow.StartShift(response, name, initials));
    }

    [RelayCommand]
    private void Back() => _flow.ShowPinLogin();

    internal static string InitialsOf(string email)
    {
        var letters = email.Split('@')[0].Where(char.IsLetter).Take(2).ToArray();
        return letters.Length == 0 ? "?" : new string(letters).ToUpperInvariant();
    }
}
