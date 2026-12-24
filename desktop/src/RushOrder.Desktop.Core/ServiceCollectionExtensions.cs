using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RushOrder.Desktop.Core.Analytics;
using RushOrder.Desktop.Core.Auth;
using RushOrder.Desktop.Core.Configuration;
using RushOrder.Desktop.Core.Connectivity;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Kitchen;
using RushOrder.Desktop.Core.Menu;
using RushOrder.Desktop.Core.Offline;
using RushOrder.Desktop.Core.Orders;
using RushOrder.Desktop.Core.Payments;
using RushOrder.Desktop.Core.Printing;
using RushOrder.Desktop.Core.Realtime;
using RushOrder.Desktop.Core.Reservations;
using RushOrder.Desktop.Core.Restaurants;
using RushOrder.Desktop.Core.ServiceRequests;
using RushOrder.Desktop.Core.Session;
using RushOrder.Desktop.Core.Storage;
using RushOrder.Desktop.Core.Tables;
using RushOrder.Desktop.Core.Terminals;

namespace RushOrder.Desktop.Core;

public static class ServiceCollectionExtensions
{
    public const string ResilienceSection = "Http:Resilience";

    public static IServiceCollection AddRushOrderCore(
        this IServiceCollection services, IConfiguration configuration, AppDataPaths paths)
    {
        services.AddSingleton(paths);
        services.TryAddTimeProvider();

        services.AddOptions<ApiOptions>()
            .Bind(configuration)
            .Validate(o => o.IsValid(), $"{ApiOptions.ApiBaseUrlKey} must be an absolute http or https URL.")
            .ValidateOnStart();
        services.AddOptions<ConnectivityOptions>()
            .Bind(configuration.GetSection(ConnectivityOptions.SectionName));
        services.AddOptions<DemoOptions>()
            .Bind(configuration.GetSection(DemoOptions.SectionName));

        services.AddSingleton<SessionState>();
        services.AddSingleton<ITerminalCredentialStore, TerminalCredentialStore>();
        services.AddSingleton<ShiftResumeStore>();
        services.AddSingleton<TerminalPreferencesStore>();
        services.AddSingleton<ConnectivityService>();
        services.AddSingleton<ITokenRefresher>(sp => new TokenRefresher(
            sp.GetRequiredService<SessionState>(),
            () => sp.GetRequiredService<AuthApiClient>(),
            sp.GetRequiredService<ILogger<TokenRefresher>>()));

        services.AddSingleton<OfflineStore>();
        services.AddSingleton(sp => new OfflineQueue(
            sp.GetRequiredService<OfflineStore>(), sp.GetRequiredService<ConnectivityService>(),
            sp.GetRequiredService<SessionState>(), sp.GetRequiredService<TimeProvider>(),
            () => new OfflineClients(
                sp.GetRequiredService<OrdersApiClient>(), sp.GetRequiredService<TablesApiClient>(),
                sp.GetRequiredService<MenuApiClient>()),
            sp.GetRequiredService<ILogger<OfflineQueue>>()));
        services.AddTransient<RestaurantGateway>();
        services.AddSingleton<IPrinterTransport, PrinterTransport>();
        services.AddSingleton<IDocumentOpener, DocumentOpener>();
        services.AddTransient<TicketPrinter>();

        services.AddSingleton<InFlightGetRequests>();
        services.AddTransient<GetRequestCoalescingHandler>();
        services.AddTransient<ConnectivityTrackingHandler>();
        services.AddTransient<AuthorizationHandler>();

        var resilience = configuration.GetSection(ResilienceSection);
        services.AddApiClient<AuthApiClient>(resilience, authenticated: false);
        services.AddApiClient<TerminalApiClient>(resilience, authenticated: false);
        services.AddApiClient<OrdersApiClient>(resilience, authenticated: true);
        services.AddApiClient<TablesApiClient>(resilience, authenticated: true);
        services.AddApiClient<MenuApiClient>(resilience, authenticated: true);
        services.AddApiClient<AnalyticsApiClient>(resilience, authenticated: true);
        services.AddApiClient<KitchenApiClient>(resilience, authenticated: true);
        services.AddApiClient<PaymentsApiClient>(resilience, authenticated: true);
        services.AddApiClient<RestaurantApiClient>(resilience, authenticated: true);
        services.AddApiClient<TerminalAdminApiClient>(resilience, authenticated: true);
        services.AddApiClient<ReservationsApiClient>(resilience, authenticated: true);
        services.AddApiClient<ServiceRequestsApiClient>(resilience, authenticated: true);

        services.AddHttpClient(ApiHealthMonitor.HttpClientName, (sp, http) =>
        {
            http.BaseAddress = sp.GetRequiredService<IOptions<ApiOptions>>().Value.BaseAddress;
            http.Timeout = sp.GetRequiredService<IOptions<ConnectivityOptions>>().Value.HealthCheckTimeout;
        });
        services.AddHostedService<ApiHealthMonitor>();

        services.AddSingleton<RealtimeService>();
        services.AddHostedService(sp => sp.GetRequiredService<RealtimeService>());

        services.AddTransient<PendingOrdersCounter>();
        return services;
    }

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(d => d.ServiceType != typeof(TimeProvider)))
            services.AddSingleton(TimeProvider.System);
    }

    /// <summary>Handlers run outermost first: identical GETs are merged before anything else, so
    /// a shared request is retried and tracked once; connectivity tracking sees the outcome after every
    /// retry, and the authorization handler runs inside each attempt so a retry after a token
    /// renewal carries the new token.</summary>
    private static void AddApiClient<TClient>(
        this IServiceCollection services, IConfigurationSection resilience, bool authenticated)
        where TClient : class
    {
        var builder = services
            .AddHttpClient<TClient>((sp, http) =>
            {
                http.BaseAddress = sp.GetRequiredService<IOptions<ApiOptions>>().Value.BaseAddress;
                // The resilience pipeline owns the timeouts.
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            .AddHttpMessageHandler<GetRequestCoalescingHandler>()
            .AddHttpMessageHandler<ConnectivityTrackingHandler>();

        builder.AddStandardResilienceHandler(resilience)
            // Retrying a POST could place an order or take a payment twice.
            .Configure(o => o.Retry.DisableForUnsafeHttpMethods());

        if (authenticated) builder.AddHttpMessageHandler<AuthorizationHandler>();
    }
}
