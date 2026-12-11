using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Velopack;

namespace RushOrder.Desktop.Avalonia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Installing and updating start this executable with their own arguments, and Run ends the
        // process for those, so it comes first. Opening the app must never be what installs an
        // update: it may be the middle of a service.
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();

        AppCulture.Apply();
        IHost? host = null;
        try
        {
            host = AppHost.Build(args);
            host.Start();
            Log.Information("Rush Order desktop started in {Environment} on {OS}",
                host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName,
                Environment.OSVersion);

            return AppBuilder.Configure(() => new App(host.Services))
                .UsePlatformDetect()
                .LogToTrace()
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Rush Order desktop terminated unexpectedly");
            return 1;
        }
        finally
        {
            if (host is not null) AppHost.Shutdown(host, TimeSpan.FromSeconds(5));
            Log.CloseAndFlush();
        }
    }

    /// <summary>Used by the XAML previewer, which starts the app without the host.</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        AppCulture.Apply();
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
    }
}
