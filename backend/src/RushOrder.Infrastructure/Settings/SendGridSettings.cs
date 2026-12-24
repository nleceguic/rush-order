namespace RushOrder.Infrastructure.Settings;

public sealed class SendGridSettings
{
    public string ApiKey { get; set; } = string.Empty;
    // No default: the sender has to be an address the deployment owns and SendGrid has verified.
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "Rush Order";
}
