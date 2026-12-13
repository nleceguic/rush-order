using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Demo.Queries;

namespace RushOrder.API.Controllers;

[Route("api/v1/demo")]
public sealed class DemoController : ApiController
{
    // GET /api/v1/demo
    [HttpGet]
    [AllowAnonymous]
    [EndpointSummary("The public demo's tables")]
    [EndpointDescription(
        "The demo tables visitors can scan, with their menu address and QR code as a PNG in base64, " +
        "and the local time the demo data is reset. 404 when this deployment is not a demo.")]
    [ProducesResponseType(typeof(ApiResponse<DemoInfoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await Mediator.Send(new GetDemoTablesQuery(), ct);
        Response.Headers.CacheControl = "public, max-age=300";
        return OkData(result);
    }
}
