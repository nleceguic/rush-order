using System.Collections.Concurrent;
using System.Net;

namespace RushOrder.Desktop.Core.Http;

/// <summary>Requests for the same resource that are still waiting for the API. Shared by every
/// client pipeline, which the HTTP client factory rebuilds from time to time.</summary>
internal sealed class InFlightGetRequests
{
    private readonly ConcurrentDictionary<string, Lazy<Task<BufferedResponse>>> _pending = new();

    internal Task<BufferedResponse> JoinOrStart(string key, Func<Task<BufferedResponse>> send)
    {
        var entry = _pending.GetOrAdd(key, _ => new Lazy<Task<BufferedResponse>>(() => RunAsync(key, send)));
        return entry.Value;
    }

    private async Task<BufferedResponse> RunAsync(string key, Func<Task<BufferedResponse>> send)
    {
        try
        {
            return await send();
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }
}

/// <summary>Screens load each block on its own, so several of them ask for the same resource at
/// the same moment: the dashboard's figures all come from one endpoint. Identical GETs in flight
/// at the same time share one request and each caller gets its own copy of the response.
/// The shared request is not tied to any caller's cancellation, so one caller leaving does not
/// fail the others; the resilience pipeline's timeout still bounds it.</summary>
internal sealed class GetRequestCoalescingHandler : DelegatingHandler
{
    private readonly InFlightGetRequests _inFlight;

    public GetRequestCoalescingHandler(InFlightGetRequests inFlight) => _inFlight = inFlight;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method != HttpMethod.Get || request.Content is not null)
            return await base.SendAsync(request, ct);

        var key = $"{request.RequestUri}|{request.Headers.Authorization}";
        var shared = await _inFlight.JoinOrStart(key, () => SendSharedAsync(Copy(request))).WaitAsync(ct);
        return shared.ToResponse(request);
    }

    private async Task<BufferedResponse> SendSharedAsync(HttpRequestMessage request)
    {
        using (request)
        using (var response = await base.SendAsync(request, CancellationToken.None))
        {
            var body = await response.Content.ReadAsByteArrayAsync(CancellationToken.None);
            return new BufferedResponse(
                response.StatusCode, response.ReasonPhrase, response.Version,
                [.. response.Headers], [.. response.Content.Headers], body);
        }
    }

    /// <summary>The caller disposes its own request when it is done or gives up, which may happen
    /// before the shared request finishes.</summary>
    private static HttpRequestMessage Copy(HttpRequestMessage request)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var header in request.Headers) copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        foreach (var option in request.Options) copy.Options.TryAdd(option.Key, option.Value);
        return copy;
    }
}

internal sealed record BufferedResponse(
    HttpStatusCode Status,
    string? ReasonPhrase,
    Version Version,
    KeyValuePair<string, IEnumerable<string>>[] Headers,
    KeyValuePair<string, IEnumerable<string>>[] ContentHeaders,
    byte[] Body)
{
    public HttpResponseMessage ToResponse(HttpRequestMessage request)
    {
        var response = new HttpResponseMessage(Status)
        {
            ReasonPhrase = ReasonPhrase,
            Version = Version,
            RequestMessage = request,
            Content = new ByteArrayContent(Body),
        };
        foreach (var header in Headers) response.Headers.TryAddWithoutValidation(header.Key, header.Value);
        foreach (var header in ContentHeaders) response.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return response;
    }
}
