namespace RushOrder.Infrastructure.Settings;

/// <summary>How the connection to the mail server is protected.</summary>
public enum SmtpSecurity
{
    /// <summary>No encryption: only for a local server such as MailHog.</summary>
    None,

    /// <summary>TLS from the first byte, usually on port 465.</summary>
    Tls,

    /// <summary>Starts in the clear and switches to TLS before signing in, usually on port 587. A
    /// server that does not offer it is refused, never used without encryption.</summary>
    StartTls
}

public sealed class SmtpSettings
{
    public const string SectionName = "Smtp";

    public const string InvalidSecurityMessage = "Smtp:Security must be none, tls or starttls.";
    public const string MissingSupportMessage = "Smtp:SupportAddress must be set: customers are told to write to it.";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 587;
    public string FromName { get; set; } = "Rush Order";
    public string FromAddress { get; set; } = "noreply@rushorder.local";
    public SmtpSecurity Security { get; set; } = SmtpSecurity.StartTls;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string AdminEmail { get; set; } = "admin@rushorder.local";

    /// <summary>Where the welcome and suspension emails tell an owner to write. It has no default
    /// here: an address on a domain the deployment does not own would send customers elsewhere.</summary>
    public string SupportAddress { get; set; } = string.Empty;
}
