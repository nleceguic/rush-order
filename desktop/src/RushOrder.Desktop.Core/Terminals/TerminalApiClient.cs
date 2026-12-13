using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Terminals;

public sealed record TerminalStaffMemberDto(Guid UserId, string DisplayName, string Initials, string Role);

public sealed record TerminalDto(Guid Id, Guid RestaurantId, string Name);

/// <summary>Who a terminal token belongs to, for a terminal given its token rather than paired.</summary>
public sealed record TerminalInfoDto(Guid TerminalId, string TerminalName, Guid RestaurantId, string RestaurantName);

/// <summary>Body of <c>POST terminals</c>. The token is returned this once; the API keeps only its hash.</summary>
public sealed record PairedTerminalDto(TerminalDto Terminal, string Token);

/// <summary>The endpoints of a shared terminal. Registered without <see cref="AuthorizationHandler"/>:
/// the staff list and the PIN login are authenticated by the terminal token alone, and pairing
/// uses the access token of a sign-in that never becomes the terminal's session.</summary>
public sealed class TerminalApiClient : ApiClientBase
{
    public const string TerminalTokenHeader = "X-Terminal-Token";

    public TerminalApiClient(HttpClient http, ILogger<TerminalApiClient> logger) : base(http, logger) { }

    public Task<Result<IReadOnlyList<TerminalStaffMemberDto>>> GetStaffAsync(string terminalToken, CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<TerminalStaffMemberDto>>(
            HttpMethod.Get, "api/v1/auth/terminal/staff", null, ct, headers: [(TerminalTokenHeader, terminalToken)]);

    public Task<Result<TerminalInfoDto>> DescribeAsync(string terminalToken, CancellationToken ct = default) =>
        SendAsync<TerminalInfoDto>(
            HttpMethod.Get, "api/v1/auth/terminal", null, ct, headers: [(TerminalTokenHeader, terminalToken)]);

    public Task<Result<LoginResponse>> PinLoginAsync(string terminalToken, Guid userId, string pin, CancellationToken ct = default) =>
        SendAsync<LoginResponse>(
            HttpMethod.Post, "api/v1/auth/pin-login", new { userId, pin }, ct, headers: [(TerminalTokenHeader, terminalToken)]);

    public Task<Result<PairedTerminalDto>> PairAsync(string accessToken, Guid restaurantId, string name, CancellationToken ct = default) =>
        SendAsync<PairedTerminalDto>(HttpMethod.Post, "api/v1/terminals", new { restaurantId, name }, ct, accessToken);
}
