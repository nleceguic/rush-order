using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RushOrder.API.Common;
using RushOrder.Infrastructure.Push;

namespace RushOrder.API.Controllers;

[Route("api/v1/web-push")]
public sealed class WebPushController : ApiController
{
    private readonly WebPushOptions _options;

    public WebPushController(IOptions<WebPushOptions> options) => _options = options.Value;

    // GET /api/v1/web-push/public-key
    [HttpGet("public-key")]
    [AllowAnonymous]
    [EndpointSummary("The VAPID public key browsers subscribe with")]
    [EndpointDescription(
        "404 when this deployment has no VAPID keys: the app then explains that notifications are not " +
        "available instead of offering a switch that would never fire.")]
    [ProducesResponseType(typeof(ApiResponse<WebPushPublicKey>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public IActionResult GetPublicKey() =>
        _options.IsConfigured
            ? OkData(new WebPushPublicKey(_options.PublicKey))
            : NotFoundResponse("Web push is not configured.");

    public sealed record WebPushPublicKey(string PublicKey);
}
