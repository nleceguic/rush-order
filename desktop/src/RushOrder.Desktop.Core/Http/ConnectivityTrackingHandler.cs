using RushOrder.Desktop.Core.Connectivity;

namespace RushOrder.Desktop.Core.Http;

/// <summary>Outermost handler of every API client: reports the final outcome of each call,
/// after retries, to <see cref="ConnectivityService"/>.</summary>
public sealed class ConnectivityTrackingHandler : DelegatingHandler
{
    private readonly ConnectivityService _connectivity;

    public ConnectivityTrackingHandler(ConnectivityService connectivity) => _connectivity = connectivity;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            var response = await base.SendAsync(request, ct);
            _connectivity.ReportApiReachable(synced: response.IsSuccessStatusCode);
            return response;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ApiErrors.IsUnreachable(ex))
        {
            _connectivity.ReportApiUnreachable();
            throw;
        }
    }
}
