using System.Net;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Configuration;
using RushOrder.Desktop.Avalonia.Tests.Support;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Core.Terminals;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.ViewModels.Access;

/// <summary>A demo build: it carries the demo terminal's token and signs in as that terminal.</summary>
public class DemoTerminalTests
{
    private static readonly (string, string) DemoSetting = ("Demo:TerminalToken", DemoTerminal.Token);

    private static void DescribeTerminal(StubApi api) =>
        api.On("api/v1/auth/terminal", request =>
            request.Headers.TryGetValues(TerminalApiClient.TerminalTokenHeader, out var token) && token.Single() == DemoTerminal.Token
                ? StubApi.Data(new
                {
                    terminalId = DemoTerminal.TerminalId, terminalName = "Terminal demo",
                    restaurantId = DemoTerminal.RestaurantId, restaurantName = "El Rincón del Chef",
                })
                : StubApi.Problem(HttpStatusCode.Unauthorized, "Invalid terminal token."));

    [AvaloniaFact]
    public async Task A_demo_build_pairs_itself_and_opens_on_the_PIN_screen()
    {
        using var app = new ShellHarness(paired: false, DemoSetting);
        DescribeTerminal(app.Api);
        // The harness starts the shell before the stub answers; start the connection again.
        await Assert.IsType<PairingViewModel>(app.Shell.Current).ConnectDemoCommand.ExecuteAsync(null);

        await Eventually.UntilAsync(() => app.Shell.Current is LoginViewModel);
        Assert.Equal(("Terminal demo", DemoTerminal.RestaurantId), (app.Store.Stored!.TerminalName, app.Store.Stored.RestaurantId));
        Assert.Equal(DemoTerminal.Token, app.Store.Stored.Token);
        Assert.True(app.Shell.IsDemo);
    }

    [AvaloniaFact]
    public void A_terminal_paired_with_another_token_connects_to_the_demo_instead()
    {
        using var app = new ShellHarness(paired: false, ("Demo:TerminalToken", "another-demo-token"));

        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);
        Assert.Equal(PairingStep.Demo, pairing.Step);
    }

    [AvaloniaFact]
    public async Task A_revoked_demo_token_says_so_and_offers_to_retry()
    {
        using var app = new ShellHarness(paired: false, ("Demo:TerminalToken", "revoked-token"));
        DescribeTerminal(app.Api);
        var pairing = Assert.IsType<PairingViewModel>(app.Shell.Current);

        await pairing.ConnectDemoCommand.ExecuteAsync(null);

        Assert.Contains("ya no acepta este terminal", pairing.Error);
        Assert.Null(app.Store.Stored);
        Assert.True(pairing.ConnectDemoCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Any_other_build_is_not_a_demo()
    {
        using var app = new ShellHarness();

        Assert.False(app.Shell.IsDemo);
        Assert.IsType<LoginViewModel>(app.Shell.Current);
    }

    [Fact]
    public void The_demo_settings_file_is_read_after_the_other_JSON_files_and_before_the_environment()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "appsettings.json"), """{ "ApiBaseUrl": "http://localhost:5143", "Demo": { "TerminalToken": "" } }""");
            File.WriteAllText(Path.Combine(dir, AppHost.DemoSettingsFile), """{ "ApiBaseUrl": "https://api.example.org", "Demo": { "TerminalToken": "from-file" } }""");
            var builder = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(dir, "appsettings.json"))
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Demo:TerminalToken"] = "from-environment" });

            AppHost.AddDemoSettings(builder, dir);
            var configuration = builder.Build();

            Assert.Equal("https://api.example.org", configuration["ApiBaseUrl"]);
            Assert.Equal("from-environment", configuration["Demo:TerminalToken"]);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
