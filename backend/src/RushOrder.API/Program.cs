using System.IO.Compression;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using RushOrder.API;                           // ObservabilityExtensions
using RushOrder.API.Filters;
using RushOrder.API.Middleware;
using RushOrder.API.Options;
using RushOrder.API.RateLimiting;
using RushOrder.Application;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Security;
using RushOrder.Infrastructure;
using RushOrder.Infrastructure.Hubs;
using RushOrder.Infrastructure.Persistence;
using RushOrder.Infrastructure.Services;
using Serilog;
using Serilog.Events;

// ── Bootstrap logger (activo hasta que Serilog se configure con DI) ───────────
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ── 1. SERILOG ────────────────────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, services, cfg) =>
    {
        cfg.ReadFrom.Configuration(ctx.Configuration)
           .ReadFrom.Services(services)
           .Enrich.FromLogContext()
           .Enrich.WithProperty("Application",   "RushOrder.API")
           .Enrich.WithProperty("Environment",   ctx.HostingEnvironment.EnvironmentName)
           .Enrich.WithProperty("Version",
               System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.0.0")
           .WriteTo.Console(
               outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext} {CorrelationId} {Message:lj}{NewLine}{Exception}");

        if (!ctx.HostingEnvironment.IsDevelopment())
        {
            cfg.WriteTo.File(
                path: "logs/rushorder-.log",
                rollingInterval: Serilog.RollingInterval.Day,
                retainedFileCountLimit: 30,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} CorrelationId={CorrelationId} TenantId={tenant_id} {Message:lj}{NewLine}{Exception}");
        }

        // Serilog → Application Insights sink (Warning+ in prod, Info+ in staging)
        var aiConnStr = ctx.Configuration["ApplicationInsights:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(aiConnStr))
            cfg.AddApplicationInsightsSink(aiConnStr, ctx.HostingEnvironment);
    });

    // ── 2. OPCIONES FUERTEMENTE TIPADAS (validadas al arranque) ───────────────
    builder.Services
        .AddOptions<JwtOptions>()
        .BindConfiguration(JwtOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddOptions<CorsPolicyOptions>()
        .BindConfiguration(CorsPolicyOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddOptions<DatabaseOptions>()
        .BindConfiguration(DatabaseOptions.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddOptions<StripeApiOptions>()
        .BindConfiguration(StripeApiOptions.Section)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    // ── 3. CORS ───────────────────────────────────────────────────────────────
    var corsConfig = builder.Configuration
        .GetSection(CorsPolicyOptions.SectionName)
        .Get<CorsPolicyOptions>() ?? new();

    builder.Services.AddCors(options =>
        options.AddDefaultPolicy(policy =>
        {
            if (corsConfig.AllowedOrigins.Length > 0)
                policy.WithOrigins(corsConfig.AllowedOrigins)
                      .AllowAnyHeader()
                      .AllowAnyMethod()
                      .AllowCredentials();
            else
                policy.AllowAnyOrigin()
                      .AllowAnyHeader()
                      .AllowAnyMethod();
        }));

    // ── 4. RESPONSE COMPRESSION (Brotli + Gzip) ───────────────────────────────
    builder.Services.AddResponseCompression(options =>
    {
        options.EnableForHttps = true;
        options.Providers.Add<BrotliCompressionProvider>();
        options.Providers.Add<GzipCompressionProvider>();
    });
    builder.Services.Configure<BrotliCompressionProviderOptions>(
        opts => opts.Level = CompressionLevel.Optimal);
    builder.Services.Configure<GzipCompressionProviderOptions>(
        opts => opts.Level = CompressionLevel.SmallestSize);

    // ── 5. RATE LIMITING ──────────────────────────────────────────────────────
    // A restaurant's terminals and its guests' phones usually share one public address, so a
    // signed-in caller is counted on its own (a staff member, or a table session) and only
    // anonymous traffic is counted per address. Health probes are never limited: a terminal that
    // cannot reach them believes the API is down.
    var disableRateLimit = builder.Configuration["DisableRateLimit"] == "true";
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        {
            if (disableRateLimit || ctx.Request.Path.StartsWithSegments("/health"))
                return RateLimitPartition.GetNoLimiter("no-limit");

            var demoTenant = ctx.RequestServices.GetRequiredService<IDemoMode>().TenantId;
            var (key, permits) = GlobalRateLimit.PartitionFor(ctx, demoTenant);
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: key,
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permits,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
        });

        options.AddPolicy(RateLimitPolicies.CustomerAuth, ctx =>
            disableRateLimit
                ? RateLimitPartition.GetNoLimiter("no-limit")
                : RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));

        options.AddPolicy(RateLimitPolicies.StaffAuth, ctx =>
            disableRateLimit
                ? RateLimitPartition.GetNoLimiter("no-limit")
                : RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));

        options.AddPolicy(RateLimitPolicies.TerminalAuth, ctx =>
            disableRateLimit
                ? RateLimitPartition.GetNoLimiter("no-limit")
                : RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));

        options.AddPolicy(RateLimitPolicies.Onboarding, ctx =>
            disableRateLimit
                ? RateLimitPartition.GetNoLimiter("no-limit")
                : RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromHours(1),
                        QueueLimit = 0
                    }));

        // Counted per table rather than per token, so renewing the session does not reset it.
        var tableOrderLimit  = builder.Configuration.GetValue("QrSession:OrderPermitLimit", 10);
        var tableOrderWindow = TimeSpan.FromMinutes(builder.Configuration.GetValue("QrSession:OrderWindowMinutes", 15));
        var demoTableOrderLimit = builder.Configuration.GetValue("Demo:TableOrderPermitLimit", 5);
        options.AddPolicy(RateLimitPolicies.TableSessionOrders, ctx =>
        {
            var tableId = ctx.User.FindFirstValue(QrSessionClaims.TableId);
            if (ctx.User.FindFirstValue(QrSessionClaims.TokenUse) != QrSessionClaims.TokenUseValue || tableId is null)
                return RateLimitPartition.GetNoLimiter("staff");

            var isDemo = GlobalRateLimit.IsDemo(ctx.User, ctx.RequestServices.GetRequiredService<IDemoMode>().TenantId);
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: $"table:{tableId}",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = isDemo ? demoTableOrderLimit : tableOrderLimit,
                    Window      = tableOrderWindow,
                    QueueLimit  = 0
                });
        });

        options.OnRejected = async (context, token) =>
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();

            await context.HttpContext.Response.WriteAsJsonAsync(
                new Microsoft.AspNetCore.Mvc.ProblemDetails
                {
                    Title      = "Too Many Requests",
                    Status     = StatusCodes.Status429TooManyRequests,
                    Detail     = "Rate limit exceeded. Please retry later.",
                    Extensions = { ["code"] = AuthErrorCodes.RateLimited }
                }, token);
        };
    });

    // ── 6. PROBLEM DETAILS (RFC 7807) + GLOBAL EXCEPTION HANDLER ─────────────
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    // ── 7. INFRASTRUCTURE (EF Core, repositories, tenant service) ───────────
    builder.Services.AddInfrastructure(builder.Configuration);

    // ── 7a. DATA PROTECTION ───────────────────────────────────────────────────
    // In a container the default key folder lives in the container's own layer and is lost when it
    // is recreated, and with it anything the framework protected. Deployments mount a volume and
    // name it in DataProtection:KeysPath; without it, the framework default applies.
    var dataProtection = builder.Services.AddDataProtection().SetApplicationName("RushOrder.API");
    var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
    if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
        dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));

    // ── 7b. OBSERVABILITY (OTel + Azure Monitor + Business Metrics) ──────────
    builder.Services.AddObservability(builder.Configuration, builder.Environment);

    // ── 8. APPLICATION (MediatR handlers, validators, pipeline behaviors) ──────
    builder.Services.AddApplication();

    // Domain event handlers (SignalR, status history) live in Infrastructure. Only that
    // assembly is scanned here: scanning Application again would register its handlers twice.
    builder.Services.AddMediatR(cfg =>
        cfg.RegisterServicesFromAssembly(typeof(RushOrder.Infrastructure.DependencyInjection).Assembly));

    // ── 10. CONTROLLERS + AUDIT FILTER ───────────────────────────────────────
    builder.Services.AddControllers(options =>
        options.Filters.Add<AuditActionFilter>())
        .AddJsonOptions(opts =>
            opts.JsonSerializerOptions.Converters.Add(
                new System.Text.Json.Serialization.JsonStringEnumConverter()));

    // ── 11. SIGNALR + REDIS BACKPLANE ─────────────────────────────────────────
    var signalRRedis = builder.Configuration["Redis:ConnectionString"];
    var signalR = builder.Services.AddSignalR(opts =>
    {
        opts.EnableDetailedErrors = builder.Environment.IsDevelopment();
        opts.KeepAliveInterval = TimeSpan.FromSeconds(15);
        opts.HandshakeTimeout = TimeSpan.FromSeconds(30);
        opts.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
    });

    if (!string.IsNullOrWhiteSpace(signalRRedis))
        signalR.AddStackExchangeRedis(signalRRedis, opts =>
            opts.Configuration.ChannelPrefix = new StackExchange.Redis.RedisChannel(
                "rushorder", StackExchange.Redis.RedisChannel.PatternMode.Literal));

    // ── 12. DATABASE INITIALIZER (migrations + seeding on startup) ────────────
    builder.Services.AddHostedService<DatabaseInitializer>();

    // After the initializer, which seeds the demo restaurant these reset and keep busy.
    if (builder.Configuration.GetValue<bool>("Demo:Enabled"))
    {
        builder.Services.AddHostedService<DemoResetService>();
        builder.Services.AddHostedService<DemoActivityService>();
    }

    // ── 13. OPENAPI / SWAGGER ────────────────────────────────────────────────
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new() { Title = "Rush Order API", Version = "v1" });
        options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
        {
            In = Microsoft.OpenApi.ParameterLocation.Header,
            Description = "JWT Bearer token",
            Name = "Authorization",
            Type = Microsoft.OpenApi.SecuritySchemeType.Http,
            BearerFormat = "JWT",
            Scheme = "bearer"
        });
        options.AddSecurityRequirement(doc => new Microsoft.OpenApi.OpenApiSecurityRequirement
        {
            {
                new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", doc),
                new List<string>()
            }
        });
    });

    // ── 12. HEALTH CHECKS ─────────────────────────────────────────────────────
    var dbConfig = builder.Configuration
        .GetSection(DatabaseOptions.SectionName)
        .Get<DatabaseOptions>() ?? new();
    var redisConn = builder.Configuration["Redis:ConnectionString"] ?? string.Empty;

    var healthChecks = builder.Services.AddHealthChecks();

    if (!string.IsNullOrWhiteSpace(dbConfig.ConnectionString))
        healthChecks.AddNpgSql(dbConfig.ConnectionString, name: "postgres", tags: ["ready", "db"]);

    if (!string.IsNullOrWhiteSpace(redisConn))
        healthChecks.AddRedis(redisConn, name: "redis", tags: ["ready", "cache"]);

    healthChecks.AddCheck("disk", () =>
    {
        var drive = DriveInfo.GetDrives()
            .FirstOrDefault(d => d.IsReady && (d.Name == "/" || d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase)));

        if (drive is null)
            return HealthCheckResult.Degraded("No suitable drive found");

        var freePct = (double)drive.AvailableFreeSpace / drive.TotalSize * 100;
        return freePct > 5
            ? HealthCheckResult.Healthy($"Disk OK: {freePct:F1}% free ({drive.Name})")
            : HealthCheckResult.Degraded($"Low disk space: {freePct:F1}% free ({drive.Name})");
    }, tags: ["ready"]);

    // ──────────────────────────────────────────────────────────────────────────
    var app = builder.Build();

    // ── PIPELINE DE MIDDLEWARES (orden importa) ───────────────────────────────

    app.UseSerilogRequestLogging(opts => // 0. Log estructurado de requests (fuera del exception handler
                                     //    para registrar el status final, no un 500 por excepción manejada)
    {
        opts.EnrichDiagnosticContext = (diag, http) =>
        {
            diag.Set("UserId",        http.User.FindFirst("sub")?.Value ?? "anonymous");
            diag.Set("RequestHost",   http.Request.Host.Value);
            diag.Set("UserAgent",     http.Request.Headers.UserAgent.ToString());
            diag.Set("CorrelationId", http.Items["CorrelationId"]?.ToString() ?? "-");
            diag.Set("TenantId",      http.User.FindFirst("tid")?.Value ?? "-");
        };
    });

    app.UseExceptionHandler();           // 1. Captura excepciones no controladas
    app.UseHttpsRedirection();           // 2. Redirige HTTP → HTTPS
    app.UseMiddleware<RushOrder.API.Middleware.SecurityHeadersMiddleware>(); // 3. Security headers (OWASP)
    app.UseResponseCompression();        // 4. Comprime respuestas (Brotli/Gzip)
    app.UseCors();                       // 6. CORS

    app.UseMiddleware<RushOrder.API.Middleware.CorrelationIdMiddleware>(); // 7. X-Correlation-ID

    // Dish photos. Before the rate limiter: one menu loads dozens, and every phone in the
    // restaurant shares an address.
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider      = new PhysicalFileProvider(app.Services.GetRequiredService<DiskImageStorage>().Root),
        RequestPath       = DiskImageStorage.RequestPath,
        OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable",
    });

    app.UseAuthentication();             // 9. Autenticación
    app.UseRateLimiter();                // 9b. Rate limiting: after authentication so per-table limits can read the token
    app.UseAuthorization();              // 10. Autorización
    app.UseMiddleware<RushOrder.API.Middleware.PlanLimitsMiddleware>(); // 11. Plan limits

    if (app.Environment.IsDevelopment() || app.Environment.EnvironmentName == "Staging")
    {
        app.UseSwagger();
        app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Rush Order API v1"));
    }

    // ── HEALTH CHECK ENDPOINTS ────────────────────────────────────────────────
    var jsonOpts = new JsonSerializerOptions { WriteIndented = true };

    // /health — checks completos (db + redis + disco)
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = async (ctx, report) =>
        {
            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                status         = report.Status.ToString(),
                totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
                checks         = report.Entries.Select(e => new
                {
                    name        = e.Key,
                    status      = e.Value.Status.ToString(),
                    description = e.Value.Description,
                    durationMs  = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                    tags        = e.Value.Tags,
                    error       = e.Value.Exception?.Message
                })
            }, jsonOpts));
        }
    });

    // /health/ready — liveness check (solo responde 200/503, sin checks externos)
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate             = _ => false,
        AllowCachingResponses = false
    });

    app.MapControllers();

    app.MapHub<RestaurantHub>("/ws/restaurant");
    app.MapHub<OrderTrackingHub>("/ws/order-tracking");

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// Required for WebApplicationFactory<Program> in integration tests
public partial class Program { }
