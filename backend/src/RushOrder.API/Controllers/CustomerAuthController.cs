using System.IdentityModel.Tokens.Jwt;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RushOrder.API.Common;
using RushOrder.API.RateLimiting;
using RushOrder.Application.Customers.Accounts;
using RushOrder.Infrastructure.Identity;

namespace RushOrder.API.Controllers;

// Not an ApiController: its class-level [Authorize] uses the staff scheme, and these
// endpoints are either anonymous or authenticated with a customer token.
[ApiController]
[Route("api/v1")]
public sealed class CustomerAuthController : ControllerBase
{
    private readonly IMediator _mediator;

    public CustomerAuthController(IMediator mediator) => _mediator = mediator;

    private IActionResult OkData<T>(T data) => Ok(ApiResponse<T>.Ok(data));

    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    private Guid CurrentCustomerId => Guid.Parse(User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);

    [HttpPost("auth/customer/register")]
    [EnableRateLimiting(RateLimitPolicies.CustomerAuth)]
    public async Task<IActionResult> Register([FromBody] RegisterCustomerRequest request, CancellationToken ct)
        => OkData(await _mediator.Send(new RegisterCustomerCommand(
            request.RestaurantId, request.FullName, request.Email, request.Password,
            request.DeviceFingerprint, ClientIp), ct));

    [HttpPost("auth/customer/login")]
    [EnableRateLimiting(RateLimitPolicies.CustomerAuth)]
    public async Task<IActionResult> Login([FromBody] LoginCustomerRequest request, CancellationToken ct)
        => OkData(await _mediator.Send(new LoginCustomerCommand(
            request.RestaurantId, request.Email, request.Password, ClientIp), ct));

    [HttpPost("auth/customer/refresh")]
    [EnableRateLimiting(RateLimitPolicies.CustomerAuth)]
    public async Task<IActionResult> Refresh([FromBody] RefreshCustomerRequest request, CancellationToken ct)
        => OkData(await _mediator.Send(new RefreshCustomerTokenCommand(request.RefreshToken, ClientIp), ct));

    [HttpGet("auth/customer/me")]
    [Authorize(AuthenticationSchemes = CustomerAuthentication.Scheme, Roles = CustomerAuthentication.Role)]
    public async Task<IActionResult> Me(CancellationToken ct)
        => OkData(await _mediator.Send(new GetCustomerProfileQuery(CurrentCustomerId), ct));

    [HttpGet("loyalty/profile")]
    [Authorize(AuthenticationSchemes = CustomerAuthentication.Scheme, Roles = CustomerAuthentication.Role)]
    public async Task<IActionResult> LoyaltyProfile(CancellationToken ct)
        => OkData(await _mediator.Send(new GetLoyaltyDashboardQuery(CurrentCustomerId), ct));

    [HttpGet("profile/orders")]
    [Authorize(AuthenticationSchemes = CustomerAuthentication.Scheme, Roles = CustomerAuthentication.Role)]
    public async Task<IActionResult> OrderHistory(CancellationToken ct)
        => OkData(await _mediator.Send(new GetCustomerOrderHistoryQuery(CurrentCustomerId), ct));

    public sealed record RegisterCustomerRequest(
        Guid RestaurantId, string FullName, string Email, string Password, string DeviceFingerprint);

    public sealed record LoginCustomerRequest(Guid RestaurantId, string Email, string Password);

    public sealed record RefreshCustomerRequest(string RefreshToken);
}
