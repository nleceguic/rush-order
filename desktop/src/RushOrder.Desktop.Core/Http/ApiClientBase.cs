using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Http;

/// <summary>Shared request/response handling for the typed API clients. Every call returns a
/// <see cref="Result{T}"/>: transport failures and error statuses become an <see cref="ApiError"/>
/// instead of an exception, so a screen can always show an error or offline state.</summary>
public abstract class ApiClientBase
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _http;
    private readonly ILogger _logger;

    protected ApiClientBase(HttpClient http, ILogger logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <param name="bearerToken">Only for clients registered without <see cref="AuthorizationHandler"/>;
    /// the handler sets the header itself on every other client.</param>
    protected Task<Result<T>> GetAsync<T>(string uri, CancellationToken ct, string? bearerToken = null) =>
        SendAsync<T>(CreateRequest(HttpMethod.Get, uri, null, bearerToken), ct);

    /// <param name="headers">Extra request headers, such as a terminal token.</param>
    protected Task<Result<T>> SendAsync<T>(
        HttpMethod method, string uri, object? body, CancellationToken ct, string? bearerToken = null,
        IReadOnlyList<(string Name, string Value)>? headers = null) =>
        SendAsync<T>(CreateRequest(method, uri, body, bearerToken, headers), ct);

    /// <summary>For a body that is not JSON, such as a file.</summary>
    protected Task<Result<T>> PostContentAsync<T>(string uri, HttpContent content, CancellationToken ct) =>
        SendAsync<T>(new HttpRequestMessage(HttpMethod.Post, uri) { Content = content }, ct);

    protected async Task<Result<Unit>> SendWithoutResultAsync(
        HttpMethod method, string uri, object? body, CancellationToken ct, string? bearerToken = null)
    {
        return await SendCoreAsync(
            CreateRequest(method, uri, body, bearerToken), (_, _) => Task.FromResult(Unit.Value), ct);
    }

    /// <summary>For an answer that is a file instead of the envelope.</summary>
    protected Task<Result<byte[]>> GetBytesAsync(string uri, CancellationToken ct) =>
        SendCoreAsync(
            CreateRequest(HttpMethod.Get, uri, null, null), (response, token) => response.Content.ReadAsByteArrayAsync(token), ct);

    private async Task<Result<T>> SendAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        var result = await SendCoreAsync(
            request, (response, token) => response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, token), ct);
        if (!result.IsSuccess) return Result<T>.Fail(result.Error!);

        try
        {
            var envelope = result.Value!.Deserialize<ApiEnvelope<T>>(JsonOptions);
            if (envelope is { Data: { } data }) return Result<T>.Ok(data);

            var error = new ApiError(ApiErrorKind.InvalidResponse, $"{request.RequestUri} returned no data.");
            _logger.LogWarning("{Method} {Uri} returned an empty payload", request.Method, request.RequestUri);
            return Result<T>.Fail(error);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "{Method} {Uri} returned a payload that does not match {Type}",
                request.Method, request.RequestUri, typeof(T).Name);
            return Result<T>.Fail(ApiErrors.FromException(ex));
        }
    }

    private async Task<Result<T>> SendCoreAsync<T>(
        HttpRequestMessage request, Func<HttpResponseMessage, CancellationToken, Task<T>> read, CancellationToken ct)
    {
        using (request)
        {
            try
            {
                using var response = await _http.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    var (message, code) = await ReadErrorAsync(response, ct);
                    var error = ApiErrors.FromStatus(response.StatusCode, message, code);
                    _logger.LogWarning("{Method} {Uri} failed with {Status}: {Message}",
                        request.Method, request.RequestUri, (int)response.StatusCode, error.Message);
                    return Result<T>.Fail(error);
                }

                return Result<T>.Ok(await read(response, ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var error = ApiErrors.FromException(ex);
                if (error.Kind == ApiErrorKind.Offline)
                    _logger.LogWarning("{Method} {Uri} could not reach the API: {Reason}",
                        request.Method, request.RequestUri, ex.Message);
                else
                    _logger.LogError(ex, "{Method} {Uri} failed", request.Method, request.RequestUri);
                return Result<T>.Fail(error);
            }
        }
    }

    private static HttpRequestMessage CreateRequest(
        HttpMethod method, string uri, object? body, string? bearerToken,
        IReadOnlyList<(string Name, string Value)>? headers = null)
    {
        var request = new HttpRequestMessage(method, uri);
        foreach (var (name, value) in headers ?? []) request.Headers.TryAddWithoutValidation(name, value);
        if (bearerToken is not null)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearerToken);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
        return request;
    }

    private static async Task<(string? Message, string? Code)> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            // Controllers answer with the envelope's message; exceptions that reach the global
            // handler answer with a ProblemDetails, whose detail carries the same text.
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
            if (body.ValueKind != JsonValueKind.Object) return default;

            // A refused business rule carries its code as the first error, or as the problem's code.
            string? code = null;
            if (body.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array
                && errors.GetArrayLength() > 0 && errors[0].ValueKind == JsonValueKind.String)
                code = errors[0].GetString();
            else if (body.TryGetProperty("code", out var problemCode) && problemCode.ValueKind == JsonValueKind.String)
                code = problemCode.GetString();

            foreach (var name in (string[])["message", "detail"])
                if (body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                    return (value.GetString(), code);
            return (null, code);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return default;
        }
    }

    /// <summary>Builds a relative URI, leaving out parameters whose value is null.</summary>
    protected static string Uri(string path, params (string Name, object? Value)[] query)
    {
        var parts = query
            .Where(q => q.Value is not null)
            .Select(q => $"{q.Name}={System.Uri.EscapeDataString(Format(q.Value!))}")
            .ToList();
        return parts.Count == 0 ? path : $"{path}?{string.Join('&', parts)}";
    }

    private static string Format(object value) => value switch
    {
        DateOnly d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString()!,
    };
}

/// <summary>The API wraps every body in <c>{ status, data, message, errors, meta }</c>.</summary>
internal sealed record ApiEnvelope<T>(string? Status, T? Data, string? Message, string[]? Errors);
