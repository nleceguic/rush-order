namespace RushOrder.Application.Common.Options;

/// <summary>Where guests and owners open the web app. Every link the API hands out (emails, table
/// QR codes, the way back from Stripe) is built from here.</summary>
public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    public const string InvalidMessage =
        "Frontend:BaseUrl is missing or is not an absolute http(s) address. Set it to the web app's "
        + "public address, for example Frontend__BaseUrl=https://app.example.org.";

    /// <summary>Where the password reset email leads, with the token in the query.</summary>
    public const string ResetPasswordPath = "reset-password";

    /// <summary>Explains that the staff sign in on the desktop app and where to download it.</summary>
    public const string StaffPath = "staff";

    public string BaseUrl { get; set; } = string.Empty;

    public string UrlFor(string path) => $"{BaseUrl.TrimEnd('/')}/{path.TrimStart('/')}";

    public bool IsValid() =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var url)
        && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
