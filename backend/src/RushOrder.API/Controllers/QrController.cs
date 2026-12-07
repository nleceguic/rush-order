using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RushOrder.API.Common;
using RushOrder.Application.Tables.DTOs;
using RushOrder.Application.Tables.Queries;

namespace RushOrder.API.Controllers;

[Route("api/v1/qr")]
public sealed class QrController : ApiController
{
    // GET /api/v1/qr/{qrCode}
    // Resolves a table QR code into the restaurant/table info the PWA needs and opens a table
    // session: the response carries the token the guest sends when ordering. The PWA calls it
    // right after scanning, and again to renew the session.
    [HttpGet("{qrCode}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<TablePublicDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByQrCode(string qrCode, CancellationToken ct)
    {
        var result = await Mediator.Send(new GetTableByQrCodeQuery(qrCode), ct);
        if (result is null) return NotFound();

        // The body carries a bearer token: no shared or browser cache may keep it.
        Response.Headers.CacheControl = "no-store";
        return OkData(result);
    }
}
