using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuestPDF.Infrastructure;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Options;
using RushOrder.Application.Customers.Accounts;
using RushOrder.Application.Common.Security;
using RushOrder.Application.Forecasting;
using RushOrder.Infrastructure.Identity;
using RushOrder.Infrastructure.Interceptors;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Persistence.Repositories;
using RushOrder.Infrastructure.Push;
using RushOrder.Infrastructure.Services;
using RushOrder.Infrastructure.Settings;
using StackExchange.Redis;
using Stripe;

namespace RushOrder.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentTenantService, CurrentTenantService>();
        services.AddScoped<IQrSessionContext, QrSessionContext>();
        services.AddScoped<TenantDbCommandInterceptor>();
        services.AddScoped<AfterCommitActions>();
        services.AddScoped<IBillNotifier, SignalRBillNotifier>();
        services.AddScoped<IMenuNotifier, SignalRMenuNotifier>();
        services.AddSingleton<DiskImageStorage>();
        services.AddSingleton<IImageStorage>(sp => sp.GetRequiredService<DiskImageStorage>());

        var connectionString = configuration.GetSection("Database")["ConnectionString"]
            ?? throw new InvalidOperationException("Database:ConnectionString is not configured.");

        // Migrations and seeding run as the database owner; the API itself connects as rushorder_app.
        var database = configuration.GetSection("Database");
        services.AddSingleton(new OwnerDatabase(
            database["MigrationConnectionString"] is { Length: > 0 } owner ? owner : connectionString,
            database["AppRolePassword"]));

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
                npgsql.CommandTimeout(30);
            });
            options.AddInterceptors(sp.GetRequiredService<TenantDbCommandInterceptor>());
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ITableQrResolver, TableQrResolver>();
        services.AddScoped<ITenantResolver, TenantResolver>();
        services.AddScoped<ITerminalResolver, TerminalResolver>();
        services.AddSingleton(new QrSessionValidator(connectionString));

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ITableRepository, TableRepository>();
        services.AddScoped<ITableServiceRequestRepository, TableServiceRequestRepository>();
        services.AddScoped<IOrderPushSubscriptionRepository, OrderPushSubscriptionRepository>();
        services.AddScoped<ITerminalRepository, TerminalRepository>();
        services.AddScoped<IKitchenStationRepository, KitchenStationRepository>();
        services.AddScoped<IRestaurantRepository, RestaurantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IPromotionRepository, PromotionRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<IHomeAnalyticsRepository, HomeAnalyticsRepository>();

        // ── Recommendations & A/B experiments ────────────────────────────────
        services.AddScoped<IRecommendationRepository, RecommendationRepository>();
        services.AddScoped<IRecommendationService, RushOrder.Infrastructure.Services.RecommendationService>();
        services.AddScoped<IPairingRuleRepository, PairingRuleRepository>();
        services.AddScoped<IExperimentRepository, ExperimentRepository>();
        services.AddScoped<IOrderRatingRepository, OrderRatingRepository>();

        // ── Demand forecasting ────────────────────────────────────────────────
        services.AddScoped<IDemandForecastRepository, DemandForecastRepository>();
        services.AddScoped<DemandForecastEngine>();
        services.AddHttpClient<IHolidayProvider, NagerDateHolidayProvider>(client =>
        {
            client.BaseAddress = new Uri("https://date.nager.at/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHostedService<DemandForecastJob>();

        // ── Kitchen ETA prediction ───────────────────────────────────────────
        services.AddScoped<IPrepTimeRepository, PrepTimeRepository>();
        services.AddScoped<IPrepTimeService, PrepTimeService>();
        services.AddHostedService<KitchenLoadMonitorService>();

        // ── Weekly insights email (SendGrid) ─────────────────────────────────
        services.Configure<SendGridSettings>(configuration.GetSection("SendGrid"));
        services.AddScoped<IEmailSender, SendGridEmailService>();
        services.AddScoped<IWeeklyInsightsRepository, WeeklyInsightsRepository>();
        services.AddHostedService<WeeklyInsightsJob>();
        services.AddHostedService<MiseEnPlaceJob>();

        services.AddScoped<IPlanRepository, PlanRepository>();
        services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<ISubscriptionService, RushOrder.Infrastructure.Services.SubscriptionService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.AddOptions<SmtpSettings>()
            .Bind(configuration.GetSection(SmtpSettings.SectionName))
            .Validate(smtp => Enum.IsDefined(smtp.Security), SmtpSettings.InvalidSecurityMessage)
            .Validate(smtp => !string.IsNullOrWhiteSpace(smtp.SupportAddress), SmtpSettings.MissingSupportMessage)
            .ValidateOnStart();
        services.AddScoped<INotificationService, SmtpNotificationService>();

        services.AddOptions<FrontendOptions>()
            .Bind(configuration.GetSection(FrontendOptions.SectionName))
            .Validate(options => options.IsValid(), FrontendOptions.InvalidMessage)
            .ValidateOnStart();
        services.AddSingleton<IQrCodeSettings, QrCodeSettings>();

        var redisConnectionString = configuration["Redis:ConnectionString"] is { Length: > 0 } redis
            ? redis
            : throw new InvalidOperationException("Redis:ConnectionString is not configured.");
        services.AddStackExchangeRedisCache(options => options.Configuration = redisConnectionString);
        // Register IConnectionMultiplexer so health checks and OTel Redis instrumentation can use it
        services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(redisConnectionString));
        services.AddScoped<IMenuCacheService, RedisMenuCacheService>();
        services.AddSingleton<IQrCodeImageService, QrCodeImageService>();

        // ── Service Bus admin client (for health checks + pending-messages count) ──
        var sbConnStr = configuration["ServiceBus:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(sbConnStr))
            services.AddSingleton(new ServiceBusAdministrationClient(sbConnStr));

        // ── Analytics ─────────────────────────────────────────────────────────
        services.AddSingleton<IExcelExportService, ExcelExportService>();

        // ── Stripe ────────────────────────────────────────────────────────────
        QuestPDF.Settings.License = LicenseType.Community;
        services.AddSingleton<IPdfReceiptService, QuestPdfReceiptService>();

        // ── Web push ──────────────────────────────────────────────────────────
        services.Configure<WebPushOptions>(configuration.GetSection(WebPushOptions.Section));
        services.AddHttpClient<IWebPushSender, WebPushSender>(client => client.Timeout = TimeSpan.FromSeconds(10));

        services.AddOptions<DemoOptions>()
            .Bind(configuration.GetSection(DemoOptions.Section))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DemoOptions>, DemoOptionsValidator>();
        services.AddSingleton<DemoMode>();
        services.AddSingleton<IDemoMode>(sp => sp.GetRequiredService<DemoMode>());

        // A demo is open to anyone, so it must never be able to take a real payment.
        services.AddOptions<StripeOptions>()
            .Bind(configuration.GetSection(StripeOptions.Section))
            .Validate<IOptions<DemoOptions>>(
                (stripe, demo) => !demo.Value.Enabled || stripe.UsesTestMode,
                "Demo:Enabled is on, so the Stripe keys must be test mode keys (sk_test_ or rk_test_, and pk_test_).")
            .ValidateOnStart();
        var stripeSecretKey = configuration[$"{StripeOptions.Section}:SecretKey"];
        if (!string.IsNullOrEmpty(stripeSecretKey))
            StripeConfiguration.ApiKey = stripeSecretKey;

        services.AddScoped<IStripeGateway, StripeGateway>();
        services.AddScoped<IStripeWebhookService, StripeWebhookService>();

        // ── JWT Settings ──────────────────────────────────────────────────────
        var jwtSection = configuration.GetSection("Jwt");
        var jwtSettings = jwtSection.Get<JwtSettings>() ?? new JwtSettings();
        if (!string.IsNullOrEmpty(configuration["Jwt:Issuer"]))
            jwtSettings.Issuer = configuration["Jwt:Issuer"]!;
        if (!string.IsNullOrEmpty(configuration["Jwt:Audience"]))
            jwtSettings.Audience = configuration["Jwt:Audience"]!;

        services.Configure<JwtSettings>(opts =>
        {
            opts.Issuer = jwtSettings.Issuer;
            opts.Audience = jwtSettings.Audience;
            opts.CustomerAudience = jwtSettings.CustomerAudience;
            opts.AccessTokenExpirationMinutes = jwtSettings.AccessTokenExpirationMinutes;
            opts.RefreshTokenExpirationDays = jwtSettings.RefreshTokenExpirationDays;
            opts.QrSessionTokenExpirationMinutes = jwtSettings.QrSessionTokenExpirationMinutes;
            opts.PrivateKeyPath = jwtSettings.PrivateKeyPath;
            opts.PublicKeyPath = jwtSettings.PublicKeyPath;
        });

        // ── RSA Key Provider (singleton — loads/creates .pem files) ──────────
        var rsaKeyProvider = new FileRsaKeyProvider(jwtSettings);
        services.AddSingleton<IRsaKeyProvider>(rsaKeyProvider);

        // ── Identity services ─────────────────────────────────────────────────
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<ITotpService, TotpService>();
        services.AddSingleton<IAuthCacheService, RedisAuthCacheService>();
        services.AddSingleton<IPinAttemptTracker, RedisPinAttemptTracker>();
        services.AddSingleton<IOrderVerificationService, OrderVerificationService>();

        // ── Repositories ──────────────────────────────────────────────────────
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<CustomerSessionIssuer>();

        // ── JWT Bearer Authentication ─────────────────────────────────────────
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // Without this, the handler silently remaps "sub"/"email"/"tid" to legacy
                // XML/WS-Fed claim URIs on validation (e.g. "tid" -> the Azure AD tenant-id
                // claim URI). CurrentTenantService reads the literal "tid" claim with no
                // fallback, so every tenant-scoped EF query filter silently resolved to
                // TenantId == null (constant-folded by EF to `WHERE FALSE`) for every
                // authenticated request.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new RsaSecurityKey(rsaKeyProvider.GetPublicKey()),
                    ClockSkew = TimeSpan.Zero
                };
                options.Events = new JwtBearerEvents
                {
                    // SignalR WebSocket cannot send Authorization header — pick token from query string
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/ws"))
                            context.Token = accessToken;
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var cache = context.HttpContext.RequestServices
                            .GetRequiredService<IAuthCacheService>();
                        var jti = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Jti);
                        if (jti is not null && await cache.IsJtiBlockedAsync(jti))
                        {
                            context.Fail("Token has been revoked.");
                            return;
                        }

                        if (context.Principal is { } principal && IsQrSession(principal))
                        {
                            var validator = context.HttpContext.RequestServices
                                .GetRequiredService<QrSessionValidator>();
                            var current = Guid.TryParse(principal.FindFirstValue("tid"), out var tenantId)
                                && Guid.TryParse(principal.FindFirstValue(QrSessionClaims.TableId), out var tableId)
                                && await validator.IsCurrentAsync(
                                    tenantId,
                                    tableId,
                                    principal.FindFirstValue(QrSessionClaims.QrFingerprint) ?? string.Empty,
                                    context.HttpContext.RequestAborted);

                            if (!current)
                                context.Fail(new QrSessionRevokedException());
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();

                        var code = context.AuthenticateFailure switch
                        {
                            null => AuthErrorCodes.TokenMissing,
                            SecurityTokenExpiredException => AuthErrorCodes.TokenExpired,
                            QrSessionRevokedException => AuthErrorCodes.QrSessionRevoked,
                            _ => AuthErrorCodes.TokenInvalid
                        };

                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await context.Response.WriteAsJsonAsync(new ProblemDetails
                        {
                            Title = "Unauthorized",
                            Status = StatusCodes.Status401Unauthorized,
                            Instance = context.Request.Path,
                            Extensions = { ["code"] = code }
                        });
                    }
                };
            })
            .AddJwtBearer(CustomerAuthentication.Scheme, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.CustomerAudience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new RsaSecurityKey(rsaKeyProvider.GetPublicKey()),
                    ClockSkew = TimeSpan.Zero
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var headerToken = context.Request.Headers[CustomerAuthentication.TokenHeader].ToString();
                        if (!string.IsNullOrEmpty(headerToken))
                            context.Token = headerToken;
                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization(options =>
        {
            // Plain [Authorize] means staff. Table session tokens carry a tenant but no role, so
            // without this they would pass every endpoint that does not name roles. The default
            // policy is also applied for the class-level [Authorize] on ApiController, which is
            // why an endpoint opts in by naming the TableSessionOrStaff policy.
            options.DefaultPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(ctx => !IsQrSession(ctx.User) || AcceptsTableSessions(ctx.Resource))
                .Build();

            options.AddPolicy(AuthPolicies.TableSessionOrStaff, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(ctx => IsQrSession(ctx.User) || IsStaff(ctx.User)));
        });

        return services;
    }

    private static bool IsQrSession(ClaimsPrincipal user) =>
        user.FindFirstValue(QrSessionClaims.TokenUse) == QrSessionClaims.TokenUseValue;

    private static bool AcceptsTableSessions(object? resource) =>
        resource is HttpContext http
        && http.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(data => data.Policy == AuthPolicies.TableSessionOrStaff) == true;

    private static bool IsStaff(ClaimsPrincipal user) =>
        user.Identities.Any(identity => identity.HasClaim(claim => claim.Type == identity.RoleClaimType));
}
