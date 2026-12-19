using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RushOrder.API.Health;

/// <summary>
/// The body of <c>/health</c>. Anyone can call it, so it only says the overall status; the checks,
/// with their timings, errors and free disk space, go to callers inside the API's own container.
/// </summary>
public static class HealthResponse
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var status = report.Status.ToString();
        object body = IsLocal(context)
            ? new
            {
                status,
                totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
                checks = report.Entries.Select(e => new
                {
                    name        = e.Key,
                    status      = e.Value.Status.ToString(),
                    description = e.Value.Description,
                    durationMs  = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                    tags        = e.Value.Tags,
                    error       = e.Value.Exception?.Message
                })
            }
            : new { status };

        return context.Response.WriteAsync(JsonSerializer.Serialize(body, Json));
    }

    // A proxy on the same machine also connects from loopback, but it names the client it speaks
    // for. X-Original-For is what is left when the forwarded headers middleware has used that name.
    private static bool IsLocal(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } caller
        && IPAddress.IsLoopback(caller)
        && !context.Request.Headers.ContainsKey("X-Forwarded-For")
        && !context.Request.Headers.ContainsKey("X-Original-For");
}
