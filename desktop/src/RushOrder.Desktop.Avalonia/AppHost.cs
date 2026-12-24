using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Avalonia.Attention;
using RushOrder.Desktop.Avalonia.Audio;
using RushOrder.Desktop.Avalonia.Navigation;
using RushOrder.Desktop.Avalonia.Photos;
using RushOrder.Desktop.Avalonia.Updates;
using RushOrder.Desktop.Avalonia.ViewModels.Home;
using RushOrder.Desktop.Avalonia.ViewModels.Kitchen;
using RushOrder.Desktop.Avalonia.ViewModels.Menu;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Avalonia.ViewModels.Settings;
using RushOrder.Desktop.Avalonia.ViewModels.Shell;
using RushOrder.Desktop.Avalonia.ViewModels.Tables;
using RushOrder.Desktop.Core;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Storage;
using Serilog;

namespace RushOrder.Desktop.Avalonia;

internal static class AppHost
{
    public const string EnvironmentVariablePrefix = "RUSHORDER_";
    private const long LogFileSizeLimitBytes = 10 * 1024 * 1024;
    private const int RetainedLogFiles = 14;

    /// <summary>Configuration comes from appsettings.json, appsettings.{Environment}.json,
    /// appsettings.Demo.json, then environment variables (plain or with the <c>RUSHORDER_</c>
    /// prefix), then the command line; later sources win. The environment is read from
    /// <c>DOTNET_ENVIRONMENT</c>.</summary>
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            // The app can be started from any folder; its settings ship next to the executable.
            ContentRootPath = AppContext.BaseDirectory,
        });
        AddDemoSettings(builder.Configuration, AppContext.BaseDirectory);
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

    public const string DemoSettingsFile = "appsettings.Demo.json";

    /// <summary>The demo installers ship appsettings.Demo.json next to the executable. It is read
    /// whatever the environment, since nobody sets one on an installed copy, and right after the
    /// other JSON files, so an environment variable or the command line still overrides it.</summary>
    internal static void AddDemoSettings(IConfigurationBuilder configuration, string directory)
    {
        var sources = configuration.Sources;
        var afterJson = sources.Select((source, index) => (source, index))
            .Where(s => s.source is JsonConfigurationSource)
            .Select(s => s.index + 1)
            .LastOrDefault();
        sources.Insert(afterJson, new JsonConfigurationSource
        {
            FileProvider = new PhysicalFileProvider(directory),
            Path = DemoSettingsFile,
            Optional = true,
        });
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
            nav.Register(Routes.Home, _ => sp.GetRequiredService<HomeViewModel>());
            nav.Register(Routes.Tables, _ => sp.GetRequiredService<TablesViewModel>());
            nav.Register(Routes.Orders, _ => sp.GetRequiredService<OrdersViewModel>());
            nav.Register(Routes.Kitchen, _ => sp.GetRequiredService<KitchenViewModel>());
            nav.Register(Routes.Menu, _ => sp.GetRequiredService<MenuViewModel>());
            nav.Register(Routes.Settings, _ => sp.GetRequiredService<SettingsViewModel>());
            return nav;
        });

        // Blocks of the home screen. Scoped, so the screen and the blocks it shares (the late
        // orders in "Requiere atención" come from "Pedidos en curso") are one set per shift.
        services.AddScoped<HomeKpisViewModel>();
        services.AddScoped<ActiveOrdersViewModel>();
        services.AddScoped<ForecastViewModel>();
        services.AddScoped<AttentionViewModel>();
        services.AddScoped<ReservationsViewModel>();
        services.AddScoped<KitchenPaceViewModel>();
        services.AddScoped<HomeSearchViewModel>();
        services.AddScoped<HomeViewModel>();
        services.AddScoped<TablesViewModel>();
        services.AddScoped<OrdersViewModel>();
        services.AddScoped<KitchenViewModel>();
        services.AddScoped<MenuViewModel>();
        services.AddScoped<TerminalSettingsViewModel>();
        services.AddScoped<PrinterSettingsViewModel>();
        services.AddScoped<FiscalSettingsViewModel>();
        services.AddScoped<SettingsViewModel>();
        services.AddScoped<NewOrderAlert>();

        services.AddHttpClient(PhotoLoader.HttpClientName, (sp, http) =>
        {
            http.BaseAddress = sp.GetRequiredService<IOptions<ApiOptions>>().Value.BaseAddress;
            http.Timeout = TimeSpan.FromSeconds(20);
            http.MaxResponseContentBufferSize = 10 * 1024 * 1024;
        });
        services.AddScoped(sp => new PhotoLoader(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(PhotoLoader.HttpClientName),
            sp.GetRequiredService<ILogger<PhotoLoader>>()));

        services.AddOptions<UpdateOptions>().Bind(configuration.GetSection(UpdateOptions.SectionName));
        services.AddSingleton<IAppUpdater, VelopackUpdater>();
        services.AddSingleton<UpdateService>();
        services.AddHostedService(sp => sp.GetRequiredService<UpdateService>());

        services.AddSingleton<StruckDishes>();
        services.AddSingleton<INotificationSound, NotificationSound>();
        services.AddSingleton<WindowAttention>();
        services.AddSingleton<IWindowAttention>(sp => sp.GetRequiredService<WindowAttention>());

        services.AddSingleton<ConnectivityStatusViewModel>();
        services.AddTransient<WorkspaceViewModel>();
        services.AddSingleton<ShellViewModel>();
    }
}
