using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard;
using RushOrder.Desktop.Avalonia.ViewModels.Dashboard.AiDashboard;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Core;
using RushOrder.Desktop.Core.Storage;
using Serilog;

namespace RushOrder.Desktop.Avalonia;

internal static class AppHost
{
    public const string EnvironmentVariablePrefix = "RUSHORDER_";
    private const long LogFileSizeLimitBytes = 10 * 1024 * 1024;
    private const int RetainedLogFiles = 14;

    /// <summary>Configuration comes from appsettings.json, appsettings.{Environment}.json, then
    /// environment variables (plain or with the <c>RUSHORDER_</c> prefix), then the command line;
    /// later sources win. The environment is read from <c>DOTNET_ENVIRONMENT</c>.</summary>
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            // The app can be started from any folder; its settings ship next to the executable.
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddEnvironmentVariables(EnvironmentVariablePrefix);
        builder.Configuration.AddCommandLine(args);

        var paths = AppDataPaths.Create(builder.Configuration[AppDataPaths.DataDirectoryKey]);
        Log.Logger = new LoggerConfiguration()
            .ReadFrom.Configuration(builder.Configuration)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(paths.Logs, "rushorder-.log"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: RetainedLogFiles,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(dispose: true);

        builder.Services.AddRushOrderCore(builder.Configuration, paths);
        builder.Services.AddDesktopUi(builder.Configuration);
        return builder.Build();
    }

    /// <summary>Stops and disposes the host once the UI loop has ended. The calling thread still
    /// carries Avalonia's synchronization context, which no longer runs anything: a hosted
    /// service that awaits while stopping, such as the hub disconnecting, would resume on it and
    /// never finish. Running the shutdown on the thread pool leaves that context behind.</summary>
    public static void Shutdown(IHost host, TimeSpan timeout) =>
        Task.Run(async () =>
        {
            await host.StopAsync(timeout);
            if (host is IAsyncDisposable asyncDisposable) await asyncDisposable.DisposeAsync();
            else host.Dispose();
        }).GetAwaiter().GetResult();

    internal static void AddDesktopUi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ShiftOptions>()
            .Bind(configuration.GetSection(ShiftOptions.SectionName))
            .Validate(o => o.IdleTimeout > TimeSpan.Zero, $"{ShiftOptions.SectionName}:IdleTimeout must be positive.")
            .ValidateOnStart();

        // One navigation, and so one set of screens, per shift: the shell disposes the scope when
        // the shift ends, and every screen with it.
        services.AddScoped<INavigationService>(sp =>
        {
            var nav = new NavigationService();
            nav.Register(Routes.Home, _ => sp.GetRequiredService<DashboardViewModel>());
            return nav;
        });

        services.AddTransient<RevenueWidgetViewModel>();
        services.AddTransient<ActiveOrdersWidgetViewModel>();
        services.AddTransient<TablesWidgetViewModel>();
        services.AddTransient<AvgTicketWidgetViewModel>();
        services.AddTransient<AlertsWidgetViewModel>();
        services.AddTransient<ReservationsWidgetViewModel>();
        services.AddTransient<DashboardViewModel>();

        services.AddTransient<TodayForecastWidgetViewModel>();
        services.AddTransient<SuggestionOfTheDayWidgetViewModel>();
        services.AddTransient<KitchenEtaWidgetViewModel>();
        services.AddTransient<AiDashboardViewModel>();

        services.AddSingleton<ConnectivityStatusViewModel>();
        services.AddTransient<WorkspaceViewModel>();
        services.AddSingleton<ShellViewModel>();
    }
}
