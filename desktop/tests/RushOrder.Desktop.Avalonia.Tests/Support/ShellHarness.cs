using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels.Access;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Terminals;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Support;

/// <summary>The app's own service registrations, Core and UI, over a <see cref="StubApi"/> that
/// plays the demo tenant, with a manual clock and the credential kept in memory.</summary>
public sealed class ShellHarness : IDisposable
{
    private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "rushorder-tests", Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _provider;

    public StubApi Api { get; } = new();
    public DemoTerminal Demo { get; }
    public ManualTimeProvider Time { get; } = new(TestServices.Now);
    public InMemoryCredentialStore Store { get; } = new();
    public FakeUpdater Updater { get; } = new();
    public FakeLifetime Lifetime { get; } = new();
    public ShellViewModel Shell { get; }
    public UpdateService Updates => _provider.GetRequiredService<UpdateService>();
    public IServiceProvider Services => _provider;
    public SessionState Session => _provider.GetRequiredService<SessionState>();
    public RealtimeService Realtime => _provider.GetRequiredService<RealtimeService>();

    public ShellHarness(bool paired = true, params (string Key, string Value)[] settings)
    {
        Demo = new DemoTerminal(Api);
        if (paired) Store.Stored = DemoTerminal.Credential;

        var values = new Dictionary<string, string?>
        {
            ["ApiBaseUrl"] = StubApi.BaseAddress.AbsoluteUri,
            ["Http:Resilience:Retry:MaxRetryAttempts"] = "1",
            ["Http:Resilience:Retry:Delay"] = "00:00:00.001",
            ["Http:Resilience:Retry:UseJitter"] = "false",
        };
        foreach (var (key, value) in settings) values[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Time);
        services.AddRushOrderCore(configuration, new AppDataPaths(_dataDir));
        services.AddSingleton<ITerminalCredentialStore>(Store);
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => Api));
        services.AddDesktopUi(configuration);
        services.AddSingleton<IAppUpdater>(Updater);
        services.AddSingleton<IHostApplicationLifetime>(Lifetime);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        Shell = _provider.GetRequiredService<ShellViewModel>();
        Shell.Start();
    }

    public LoginViewModel Login => Assert.IsType<LoginViewModel>(Shell.Current);
    public WorkspaceViewModel Workspace => Assert.IsType<WorkspaceViewModel>(Shell.Current);

    /// <summary>Picks <paramref name="who"/> on the PIN screen and types the PIN on the pad.</summary>
    public async Task SignInAsync(DemoTerminal.Staff who, string pin = DemoTerminal.Pin)
    {
        var login = Login;
        await Eventually.UntilAsync(() => login.StaffState == StaffListState.Ready);
        login.SelectedStaff = login.Staff.Single(s => s.UserId == who.Id);
        foreach (var digit in pin) login.PressDigitCommand.Execute(digit.ToString());
        await login.StartShiftCommand.ExecuteAsync(null);
    }

    public void Dispose()
    {
        Shell.Dispose();
        // RealtimeService is only IAsyncDisposable; with no hub connection it completes at once.
        _provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
        if (Directory.Exists(_dataDir)) Directory.Delete(_dataDir, recursive: true);
    }
}

public static class Eventually
{
    /// <summary>Pumps the UI dispatcher until <paramref name="condition"/> holds; the stubbed API
    /// answers on pool threads and the view models continue on the dispatcher.</summary>
    public static async Task UntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > deadline) throw new TimeoutException("The condition did not become true in time.");
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }
}
