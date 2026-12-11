using System.Net;
using System.Net.Http.Json;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>A fake API at http://api.test/. Each route answers with a factory keyed by path;
/// unknown paths answer 404. Every request is recorded with the bearer token it carried.</summary>
public sealed class StubApi : HttpMessageHandler
{
    public static readonly Uri BaseAddress = new("http://api.test/");

    private readonly Dictionary<string, Func<HttpRequestMessage, Task<HttpResponseMessage>>> _routes = new();
    private readonly Lock _gate = new();
    private readonly List<RecordedRequest> _requests = [];

    /// <summary>When set, every request fails as if the API were down.</summary>
    public bool Unreachable { get; set; }

    public IReadOnlyList<RecordedRequest> Requests
    {
        get { lock (_gate) return [.. _requests]; }
    }

    public StubApi On(string path, Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        OnAsync(path, request => Task.FromResult(respond(request)));

    /// <summary>For a route that answers later, to keep a request in flight.</summary>
    public StubApi OnAsync(string path, Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
    {
        _routes[path] = respond;
        return this;
    }

    public StubApi OnData(string path, object data) => On(path, _ => Data(data));

    public HttpClient CreateClient() => new(this, disposeHandler: false) { BaseAddress = BaseAddress };

    public static HttpResponseMessage Data(object data, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(new { status = "success", data }) };

    public static HttpResponseMessage Status(HttpStatusCode status, string? message = null) =>
        new(status) { Content = JsonContent.Create(new { status = "error", message }) };

    /// <summary>The shape the API's global exception handler answers with.</summary>
    public static HttpResponseMessage Problem(HttpStatusCode status, string detail, string? code = null) =>
        new(status) { Content = JsonContent.Create(new { title = "Business rule violation", status = (int)status, detail, code }) };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        lock (_gate)
            _requests.Add(new RecordedRequest(request.Method, request.RequestUri!.AbsolutePath.TrimStart('/'),
                request.RequestUri.Query, request.Headers.Authorization?.Parameter,
                request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));

        if (Unreachable)
            throw new HttpRequestException("No connection could be made because the target machine actively refused it.");

        var path = request.RequestUri!.AbsolutePath.TrimStart('/');
        return _routes.TryGetValue(path, out var respond)
            ? respond(request)
            : Task.FromResult(Status(HttpStatusCode.NotFound));
    }
}

public sealed record RecordedRequest(
    HttpMethod Method, string Path, string Query, string? BearerToken, IReadOnlyDictionary<string, string> Headers)
{
    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
}
