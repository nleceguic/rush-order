using System.Net;
using System.Text.Json;
using Polly.CircuitBreaker;
using Polly.Timeout;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Http;

internal static class ApiErrors
{
    /// <summary>True when the exception means no HTTP answer came back at all.</summary>
    public static bool IsUnreachable(Exception ex) => ex switch
    {
        BrokenCircuitException => true,
        TimeoutRejectedException => true,
        HttpRequestException { StatusCode: null } => true,
        // HttpClient.Timeout surfaces as a TaskCanceledException that the caller did not request.
        TaskCanceledException => true,
        _ => false,
    };

    public static ApiError FromException(Exception ex) => ex switch
    {
        _ when IsUnreachable(ex) => new ApiError(ApiErrorKind.Offline, "The API could not be reached.", null, ex),
        JsonException or NotSupportedException =>
            new ApiError(ApiErrorKind.InvalidResponse, "The API response did not match the expected shape.", null, ex),
        HttpRequestException { StatusCode: { } status } => FromStatus(status, ex.Message),
        _ => new ApiError(ApiErrorKind.Server, ex.Message, null, ex),
    };

    public static ApiError FromStatus(HttpStatusCode status, string? message, string? code = null)
    {
        var kind = status switch
        {
            HttpStatusCode.Unauthorized => ApiErrorKind.Unauthorized,
            HttpStatusCode.Forbidden => ApiErrorKind.Forbidden,
            HttpStatusCode.NotFound => ApiErrorKind.NotFound,
            _ => ApiErrorKind.Server,
        };
        return new ApiError(kind, message ?? $"The API answered {(int)status} {status}.", (int)status, Code: code);
    }
}
