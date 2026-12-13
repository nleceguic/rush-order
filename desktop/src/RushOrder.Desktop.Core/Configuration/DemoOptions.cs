namespace RushOrder.Desktop.Core.Configuration;

/// <summary>The public demo. Its installers ship an <c>appsettings.Demo.json</c> with the demo
/// terminal's token, so the app signs in as that terminal without anyone pairing it.</summary>
public sealed class DemoOptions
{
    public const string SectionName = "Demo";

    public string? TerminalToken { get; set; }

    public bool IsDemo => !string.IsNullOrWhiteSpace(TerminalToken);
}
