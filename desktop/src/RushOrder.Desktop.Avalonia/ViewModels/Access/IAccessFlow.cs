using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Avalonia.ViewModels.Access;

/// <summary>The moves between the access screens, owned by the shell.</summary>
public interface IAccessFlow
{
    /// <summary>Starts a shift with the tokens of a sign-in. Returns the message to show when the
    /// account cannot work on this terminal, or null once the shift has started.</summary>
    string? StartShift(LoginResponse signIn, string displayName, string initials);

    void ShowPinLogin(string? notice = null);

    /// <param name="staff">The staff list already loaded, used to greet the account by name.</param>
    void ShowEmailLogin(IReadOnlyList<TerminalStaffMemberDto> staff);

    /// <summary>Forgets the stored credential and asks for a new pairing.</summary>
    void ShowPairing();

    void CompletePairing(TerminalCredential credential);
}
