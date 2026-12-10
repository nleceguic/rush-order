namespace RushOrder.Desktop.Core.Configuration;

/// <summary>Where the API lives. Bound from the root <c>ApiBaseUrl</c> key, so it can come from
/// appsettings, an environment variable or the command line.</summary>
public sealed class ApiOptions
{
    public const string ApiBaseUrlKey = "ApiBaseUrl";

    public Uri? ApiBaseUrl { get; set; }

    /// <summary>The base URL with a trailing slash. Without it, <see cref="Uri"/> drops the last
    /// path segment when a relative request path is combined with a base like
    /// <c>https://host/rush</c>.</summary>
    public Uri BaseAddress
    {
        get
        {
            var url = ApiBaseUrl ?? throw new InvalidOperationException($"{ApiBaseUrlKey} is not configured.");
            return url.AbsoluteUri.EndsWith('/') ? url : new Uri(url.AbsoluteUri + "/");
        }
    }

    public Uri RestaurantHubUrl => new(BaseAddress, "ws/restaurant");

    internal bool IsValid() =>
        ApiBaseUrl is { IsAbsoluteUri: true } url && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
