using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RushOrder.API.Common;
using RushOrder.API.RateLimiting;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Terminals;
using RushOrder.Application.Terminals.DTOs;
using RushOrder.Application.Terminals.Queries;

namespace RushOrder.API.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IMediator _mediator;

    public AuthController(IMediator mediator) => _mediator = mediator;

    // Local helper — AuthController can't inherit ApiController because that base
    // class applies [Authorize] at the class level, which would break these
    // anonymous endpoints. Wraps responses in the same ApiResponse<T> envelope
    // used everywhere else, so the frontend's response-unwrapping stays uniform.
    private IActionResult OkData<T>(T data) => Ok(ApiResponse<T>.Ok(data));

    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.StaffAuth)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new LoginCommand(
            request.Email,
            request.Password,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString()), ct);

        if (result.RequiresMfa)
            return OkData(new { requiresMfa = true, tempToken = result.TempToken });

        return OkData(new
        {
            requiresMfa = false,
            accessToken = result.Tokens!.AccessToken,
            refreshToken = result.Tokens.RefreshToken,
            expiresAt = result.Tokens.AccessTokenExpiry,
            user = result.User
        });
    }

    [HttpGet("terminal/staff")]
    [EnableRateLimiting(RateLimitPolicies.TerminalAuth)]
    [EndpointSummary("List the staff a paired terminal can sign in")]
    [EndpointDescription(
        "Active users of the terminal's restaurant who have set a PIN. Authenticated only by the " +
        "terminal token in the X-Terminal-Token header; 401 when it is unknown or revoked.")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TerminalStaffMemberDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> TerminalStaff(
        [FromHeader(Name = TerminalToken.HeaderName)] string? terminalToken,
        CancellationToken ct)
        => OkData(await _mediator.Send(new GetTerminalStaffQuery(terminalToken ?? string.Empty), ct));

    [HttpGet("terminal")]
    [EnableRateLimiting(RateLimitPolicies.TerminalAuth)]
    [EndpointSummary("Describe the terminal a token belongs to")]
    [EndpointDescription(
        "The terminal's and its restaurant's ids and names, for a device given its token in advance " +
        "instead of pairing. Authenticated only by the X-Terminal-Token header; 401 when it is unknown or revoked.")]
    [ProducesResponseType(typeof(ApiResponse<TerminalInfoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> TerminalInfo(
        [FromHeader(Name = TerminalToken.HeaderName)] string? terminalToken,
        CancellationToken ct)
        => OkData(await _mediator.Send(new GetTerminalInfoQuery(terminalToken ?? string.Empty), ct));

    [HttpPost("pin-login")]
    [EnableRateLimiting(RateLimitPolicies.TerminalAuth)]
    [EndpointSummary("Sign in with a PIN on a paired terminal")]
    [EndpointDescription(
        "Returns the same tokens as the email login. A wrong PIN and an unknown user give the same 422. " +
        "Five failures for one user on one terminal lock that pair out for five minutes.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> PinLogin(
        [FromHeader(Name = TerminalToken.HeaderName)] string? terminalToken,
        [FromBody] PinLoginRequest request,
        CancellationToken ct)
    {
        var result = await _mediator.Send(new PinLoginCommand(
            terminalToken ?? string.Empty,
            request.UserId,
            request.Pin,
            HttpContext.Connection.RemoteIpAddress?.ToString()), ct);

        return OkData(new
        {
            requiresMfa = false,
            accessToken = result.Tokens!.AccessToken,
            refreshToken = result.Tokens.RefreshToken,
            expiresAt = result.Tokens.AccessTokenExpiry,
            user = result.User
        });
    }

    [HttpPut("pin")]
    [Authorize]
    [EndpointSummary("Set my PIN")]
    [EndpointDescription("4 to 6 digits.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetOwnPin([FromBody] SetPinRequest request, CancellationToken ct)
    {
        await _mediator.Send(new SetOwnPinCommand(request.Pin), ct);
        return NoContent();
    }

    [HttpPut("users/{userId:guid}/pin")]
    [Authorize(Roles = "Owner,Manager")]
    [EndpointSummary("Reset a staff member's PIN")]
    [EndpointDescription("Owners can reset anyone's PIN in their business; managers anyone's but an owner's.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetStaffPin(Guid userId, [FromBody] SetPinRequest request, CancellationToken ct)
    {
        await _mediator.Send(new ResetStaffPinCommand(userId, request.Pin), ct);
        return NoContent();
    }

    [HttpPost("mfa/verify")]
    [EnableRateLimiting(RateLimitPolicies.StaffAuth)]
    public async Task<IActionResult> MfaVerify([FromBody] MfaVerifyRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new MfaVerifyCommand(
            request.TempToken,
            request.Code,
            HttpContext.Connection.RemoteIpAddress?.ToString()), ct);

        return OkData(new
        {
            accessToken = result.Tokens!.AccessToken,
            refreshToken = result.Tokens.RefreshToken,
            expiresAt = result.Tokens.AccessTokenExpiry,
            user = result.User
        });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest request, CancellationToken ct)
    {
        var result = await _mediator.Send(new RefreshTokenCommand(
            request.RefreshToken,
            HttpContext.Connection.RemoteIpAddress?.ToString()), ct);

        return OkData(new
        {
            accessToken = result.AccessToken,
            refreshToken = result.RefreshToken,
            expiresAt = result.AccessTokenExpiry
        });
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken ct)
    {
        var jti = User.FindFirstValue(JwtRegisteredClaimNames.Jti)!;
        var expClaim = User.FindFirstValue(JwtRegisteredClaimNames.Exp)!;
        var expiry = DateTimeOffset.FromUnixTimeSeconds(long.Parse(expClaim));

        await _mediator.Send(new LogoutCommand(jti, expiry, request.RefreshToken), ct);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimitPolicies.StaffAuth)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken ct)
    {
        await _mediator.Send(new ForgotPasswordCommand(request.Email), ct);
        return OkData(new { message = "If that email is registered, a reset link has been sent." });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimitPolicies.StaffAuth)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        await _mediator.Send(new ResetPasswordCommand(request.Token, request.NewPassword), ct);
        return OkData(new { message = "Password reset successfully." });
    }

    [HttpPost("mfa/setup")]
    [Authorize]
    public async Task<IActionResult> MfaSetup(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var result = await _mediator.Send(new MfaSetupCommand(userId), ct);
        return OkData(new
        {
            qrCodeImageBase64 = result.QrCodeImageBase64,
            secret = result.Secret,
            backupCodes = result.BackupCodes
        });
    }

    [HttpPost("mfa/confirm")]
    [Authorize]
    public async Task<IActionResult> MfaConfirm([FromBody] MfaCodeRequest request, CancellationToken ct)
    {
        await _mediator.Send(new MfaConfirmCommand(GetCurrentUserId(), request.Code), ct);
        return OkData(new { message = "MFA enabled successfully." });
    }

    [HttpPost("mfa/disable")]
    [Authorize]
    public async Task<IActionResult> MfaDisable([FromBody] MfaCodeRequest request, CancellationToken ct)
    {
        await _mediator.Send(new MfaDisableCommand(GetCurrentUserId(), request.Code), ct);
        return OkData(new { message = "MFA disabled." });
    }

    private Guid GetCurrentUserId() =>
        Guid.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new UnauthorizedAccessException("User ID not found in token."));

    // ── Request DTOs ──────────────────────────────────────────────────────────

    public sealed record LoginRequest(string Email, string Password);
    public sealed record MfaVerifyRequest(string TempToken, string Code);
    public sealed record RefreshRequest(string RefreshToken);
    public sealed record LogoutRequest(string RefreshToken);
    public sealed record ForgotPasswordRequest(string Email);
    public sealed record ResetPasswordRequest(string Token, string NewPassword);
    public sealed record MfaCodeRequest(string Code);
    public sealed record PinLoginRequest(Guid UserId, string Pin);
    public sealed record SetPinRequest(string Pin);
}
