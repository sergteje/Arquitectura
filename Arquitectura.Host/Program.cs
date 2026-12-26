using System.Text;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Arquitectura.Host.Identity;
using Arquitectura.Host.Web.Jobs;
using Arquitectura.Host.Web.Middleware;
using Arquitectura.Host.Web.Notifications;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.DependencyInjection;
using BuildingBlocks.Infrastructure.HealthChecks;
using BuildingBlocks.Infrastructure.Jobs;
using Hangfire;
using Hangfire.Common;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Modules.Auth.Api;
using Modules.Auth.Infrastructure.DependencyInjection;
using Modules.Documents.Api;
using Modules.Documents.Infrastructure.DependencyInjection;
using Modules.DataTable.Api;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.LabRequests.Api;
using Modules.LabRequests.Infrastructure.DependencyInjection;
using Modules.Notifications.Api;
using Modules.Notifications.Infrastructure.DependencyInjection;
using Modules.Organizations.Api;
using Modules.Organizations.Infrastructure.DependencyInjection;
using Modules.Weather.Api;
using Modules.Weather.Infrastructure.DependencyInjection;
using Modules.Weather.Infrastructure.Jobs;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

if (builder.Configuration.GetValue<bool>("Deployment:RequireSecureSettings"))
{
    if (!builder.Environment.IsProduction())
        throw new InvalidOperationException("Secure deployment requires the Production environment.");

    builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
    Arquitectura.Host.Configuration.ProductionDeploymentSettings.Validate(builder.Configuration);
}

builder.AddServiceDefaults();
// SignalR protocol ids must not enter verbose framework request/connection diagnostics.
// Keep existing app audit method/path/status (no query) and ordinary error reporting.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.SignalR", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.Http.Connections", LogLevel.Warning);

// Shared technical infrastructure: mediator, Dapper, unit of work and Redis.
builder.Services.AddBuildingBlocksInfrastructure(builder.Configuration);
builder.Services.AddFailureAlertEmails(builder.Configuration);

// The host resolves the authenticated caller from the transport.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

// Compose the modules. Each module owns its own registrations.
builder.Services.AddAuthModule(builder.Configuration);
var documentsEnabled = builder.Configuration.GetValue("Documents:Enabled", builder.Environment.IsDevelopment());
builder.Services.AddLabRequestsModule(builder.Configuration,documentsEnabled);
builder.Services.AddOrganizationsModule();
builder.Services.AddOrganizationNotifications();
builder.Services.AddOrganizationNotificationTransport();
builder.Services.AddWeatherModule(builder.Configuration);
builder.Services.AddDataTableModule(builder.Configuration);
var reportLicense = builder.Configuration["Documents:Reports:License"] ?? (builder.Environment.IsDevelopment() ? "Community" : null);
var reportsEnabled = documentsEnabled && builder.Configuration.GetValue("Documents:Reports:Enabled", builder.Environment.IsDevelopment())
    && string.Equals(reportLicense, "Community", StringComparison.Ordinal);
if (documentsEnabled)
    builder.Services.AddDocumentsModule(builder.Configuration, reportsEnabled);
var organizationJobsEnabled = builder.Configuration.GetValue("Jobs:OrganizationPanel:Enabled", builder.Environment.IsDevelopment());
if (organizationJobsEnabled)
    builder.Services.AddOrganizationJobPanel(reportsEnabled);

// The ResulTus.Mediator source generator emits the closed dispatcher, handlers and behaviors here.
builder.Services.AddResulTusMediator();

// JWT bearer validation. There is no hardcoded fallback secret.
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    throw new InvalidOperationException(
        "The 'Jwt:Key' setting is required. Provide it through configuration or the 'Jwt__Key' environment variable.");
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "Arquitectura";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "ArquitecturaClients";

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy => policy
        .AllowAnyOrigin()
        .AllowAnyHeader()
        .AllowAnyMethod());
});

var rateLimitPermit = builder.Configuration.GetValue("RateLimiting:PermitLimit", 100);
var rateLimitWindowSeconds = builder.Configuration.GetValue("RateLimiting:WindowSeconds", 60);


builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        context.HttpContext.Response.Headers.RetryAfter = rateLimitWindowSeconds.ToString();
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            type = "https://tools.ietf.org/html/rfc6585#section-4",
            title = "Too Many Requests",
            status = 429,
            detail = $"Rate limit exceeded. Try again in {rateLimitWindowSeconds} seconds.",
            retryAfter = rateLimitWindowSeconds
        }, cancellationToken);
    };

    foreach (var (policy, defaultLimit, useUserId) in new[]
    {
        ("auth", 10, false),
        ("read", rateLimitPermit, true),
        ("write", 30, true),
        ("export", 5, true),
        ("jobs", 20, false)
    })
    {
        var limit = builder.Configuration.GetValue($"RateLimiting:{policy}:PermitLimit", defaultLimit);
        options.AddPolicy(policy, context =>
        {
            var userId = useUserId && context.User.Identity?.IsAuthenticated == true
                ? context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub")
                : null;
            var partition = userId is not null
                ? $"user:{userId}"
                : $"ip:{context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown"}";
            return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromSeconds(rateLimitWindowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        });
    }
});

builder.Services.AddResponseCaching();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Hangfire with SQL Server storage, only when a connection string is configured.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var hangfireEnabled = !string.IsNullOrWhiteSpace(connectionString);

if (hangfireEnabled)
{
    try
    {
        builder.Services.AddHangfire(config => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(connectionString, new Hangfire.SqlServer.SqlServerStorageOptions
            {
                CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                QueuePollInterval = TimeSpan.Zero,
                UseRecommendedIsolationLevel = true,
                DisableGlobalLocks = true
            }));

        builder.Services.AddHangfireServer();
        builder.Services.AddHangfireJobs();
        builder.Services.AddWeatherModuleJobs();
        builder.Services.AddSingleton<IHangfireJobsStore>(services =>
            new HangfireJobsStore(services.GetService<JobStorage>() ?? JobStorage.Current));
        builder.Services.AddScoped<IHangfireJobsService>(services => new HangfireJobsService(
            services.GetRequiredService<IHangfireJobsStore>(),
            services.GetRequiredService<IRecurringJobManager>(),
            services.GetRequiredService<IBackgroundJobClient>()));
    }
    catch (Exception exception)
    {
        hangfireEnabled = false;
        Console.Error.WriteLine($"Hangfire could not be configured and will be disabled: {exception.Message}");
    }
}

if (!hangfireEnabled)
{
    builder.Services.AddScoped<IHangfireJobsService, DisabledHangfireJobsService>();
}

builder.Services.AddHealthChecks()
    .AddCheck<SqlServerHealthCheck>("sqlserver", tags: ["ready"])
    .AddCheck<HangfireHealthCheck>("hangfire", tags: ["ready"])
    .AddCheck<RedisHealthCheck>("redis", tags: ["ready"]);

// Forward only through explicitly configured reverse proxies. No configuration means
// forwarded client addresses are ignored, rather than trusting arbitrary request headers.
var trustedProxies = builder.Configuration.GetSection("RateLimiting:TrustedProxies").Get<string[]>() ?? [];
if (trustedProxies.Length > 0)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var proxy in trustedProxies)
        {
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        }
    });
}

var app = builder.Build();

if (trustedProxies.Length > 0)
{
    app.UseForwardedHeaders();
}

if (hangfireEnabled
    && !JobFilterProviders.Providers.OfType<JobLifecycleNotificationFilterProvider>().Any())
{
    var jobLifecycleFilter = new JobLifecycleNotificationFilter(
        app.Services.GetRequiredService<IJobLifecycleEventQueue>(),
        app.Services.GetRequiredService<ILogger<JobLifecycleNotificationFilter>>());
    JobFilterProviders.Providers.Add(new JobLifecycleNotificationFilterProvider(jobLifecycleFilter));
}

app.UseOpenTelemetryPrometheusScrapingEndpoint();

if (hangfireEnabled && app.Environment.IsDevelopment())
{
    try
    {
        using var scope = app.Services.CreateScope();
        var scheduler = scope.ServiceProvider.GetService<IJobScheduler>();
        scheduler?.ScheduleCleanupOldForecasts();
        scheduler?.ScheduleDailyReport();
        scheduler?.ScheduleWeatherCheck();
        scheduler?.ScheduleExternalSync();

        app.UseHangfireDashboard("/hangfire", new DashboardOptions
        {
            Authorization = [new HangfireDashboardAuthorizationFilter(app.Environment)]
        });
    }
    catch (Exception exception)
    {
        app.Logger.LogWarning(exception, "Database not available - skipping scheduled jobs");
    }
}

app.UseCors("AllowAll");
app.UseSecurityHeaders();
// Observe gate rejections as well as requests that reach an endpoint. Body diagnostics
// remain inside the security gates and are separate from audit logging.
app.UseCorrelationId();
app.UseAuditTrail();
app.UseNoOrganizationNotificationQueryBearer();

app.UseApiKey();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseRequestResponseLogging();
app.UseExceptionHandler();

app.MapAuthEndpoints();
app.MapLabRequestsEndpoints(documentsEnabled);
app.MapOrganizationsEndpoints();
if (organizationJobsEnabled)
    app.MapOrganizationJobEndpoints();
app.MapOrganizationNotificationEndpoints();
app.MapOrganizationNotificationTransport();
app.MapWeatherEndpoints();
app.MapDataTableEndpoints();
if (documentsEnabled)
    app.MapDocumentsEndpoints(reportsEnabled);
app.MapOpenApi();
app.MapScalarApiReference();
app.MapDefaultEndpoints();

if (app.Configuration.GetValue<bool>("Jobs:Api:Enabled"))
{
    app.MapJobsEndpoints();
}

app.Run();

/// <summary>Exposes the entry point to integration tests.</summary>
public partial class Program;
