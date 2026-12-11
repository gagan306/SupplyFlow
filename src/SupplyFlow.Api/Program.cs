using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.InMemory;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using SupplyFlow.Api.Hubs;
using SupplyFlow.Api.Jobs;
using SupplyFlow.Api.Messaging;
using SupplyFlow.Api.Persistence;
using SupplyFlow.Api.Realtime;
using SupplyFlow.Api.Security;
using SupplyFlow.BuildingBlocks.Application.Auditing;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Application.Events;
using SupplyFlow.BuildingBlocks.Application.Identity;
using SupplyFlow.BuildingBlocks.Application.Notifications;
using SupplyFlow.BuildingBlocks.Domain.Exceptions;
using SupplyFlow.BuildingBlocks.Infrastructure.Events;
using SupplyFlow.BuildingBlocks.Infrastructure.Security;
using SupplyFlow.Modules.Assets;
using SupplyFlow.Modules.Audit;
using SupplyFlow.Modules.Barcode;
using SupplyFlow.Modules.Catalog;
using SupplyFlow.Modules.Identity;
using SupplyFlow.Modules.Loans;
using SupplyFlow.Modules.Notifications;
using SupplyFlow.Modules.Organization;
using SupplyFlow.Modules.Requests;
using SupplyFlow.Modules.Stock;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) =>
{
    cfg.ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console();
});

builder.Services.Configure<ModuleOptions>(builder.Configuration.GetSection(ModuleOptions.SectionName));
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));

builder.Services.AddScoped<MutableTenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<MutableTenantContext>());
builder.Services.AddScoped<InProcessModuleEventBus>();
builder.Services.AddScoped<IModuleEventBus, OutboxEventBus>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();
builder.Services.AddScoped<IUserDirectory, IdentityUserDirectory>();
builder.Services.AddScoped<IAuditCollector, AuditCollector>();

// Redis is optional: it backs the cache and the SignalR backplane when configured.
var redisConnection = builder.Configuration["Redis:ConnectionString"];
var signalR = builder.Services.AddSignalR();
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    signalR.AddStackExchangeRedis(redisConnection);
}

// Background jobs (overdue loans, low stock). Memory storage by default; docker-compose
// switches to durable SQL Server storage.
var jobsOptions = builder.Configuration.GetSection(BackgroundJobsOptions.SectionName)
    .Get<BackgroundJobsOptions>() ?? new BackgroundJobsOptions();
builder.Services.AddSingleton(jobsOptions);
if (jobsOptions.Enabled)
{
    var jobsConnection = builder.Configuration.GetConnectionString("DefaultConnection");
    builder.Services.AddHangfire(cfg =>
    {
        cfg.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings();

        if (jobsOptions.Storage.Equals("SqlServer", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(jobsConnection))
        {
            cfg.UseSqlServerStorage(jobsConnection);
        }
        else
        {
            cfg.UseInMemoryStorage();
        }
    });
    builder.Services.AddHangfireServer();
}

// Register all 10 isolated modules
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddOrganizationModule(builder.Configuration);
builder.Services.AddCatalogModule(builder.Configuration);
builder.Services.AddBarcodeModule(builder.Configuration);
builder.Services.AddStockModule(builder.Configuration);
builder.Services.AddAssetsModule(builder.Configuration);
builder.Services.AddLoansModule(builder.Configuration);
builder.Services.AddRequestsModule(builder.Configuration);
builder.Services.AddNotificationsModule(builder.Configuration);
builder.Services.AddAuditModule(builder.Configuration);

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var signingKey = jwtSection["SigningKey"];
if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey must be configured and at least 32 characters long.");
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"] ?? "SupplyFlow.Api",
            ValidAudience = jwtSection["Audience"] ?? "SupplyFlow.Client",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (string.IsNullOrEmpty(context.Token) &&
                    context.Request.Cookies.TryGetValue(JwtTokenService.AccessCookieName, out var cookieToken))
                {
                    context.Token = cookieToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://localhost:3000")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddHealthChecks();

// Rate limiting: a generous global window per user/IP plus a strict window for login.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.Identity?.IsAuthenticated == true
                ? $"user:{httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)}"
                : $"ip:{httpContext.Connection.RemoteIpAddress}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 240,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("auth", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        $"auth:{httpContext.Connection.RemoteIpAddress}",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

// OpenTelemetry tracing/metrics; exports over OTLP when an endpoint is configured.
var otel = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("SupplyFlow.Api"));
otel.WithTracing(tracing =>
{
    tracing.AddAspNetCoreInstrumentation();
    var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
    if (!string.IsNullOrWhiteSpace(otlpEndpoint))
    {
        tracing.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(otlpEndpoint));
    }
});
otel.WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());

// Redis cache when configured (docker-compose), in-memory otherwise.
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnection;
        options.InstanceName = "supplyflow:";
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

// Transactional outbox: events are stored then delivered by a background dispatcher.
var outboxOptions = builder.Configuration.GetSection(OutboxOptions.SectionName).Get<OutboxOptions>() ?? new OutboxOptions();
builder.Services.AddSingleton(outboxOptions);
if (outboxOptions.DispatcherEnabled)
{
    builder.Services.AddHostedService<OutboxDispatcher>();
}

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var (status, title) = exception switch
        {
            DomainException dex => (dex.StatusCode, dex.Message),
            _ => (500, "An unexpected error occurred.")
        };

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title
        });
    });
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

// Baseline security headers (OWASP hardening).
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseCors("FrontendPolicy");
app.UseAuthentication();
app.UseMiddleware<TenantContextMiddleware>();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<AuditTrailMiddleware>();

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");
app.MapControllers();
app.MapHub<NotificationsHub>("/hubs/notifications");

if (jobsOptions.Enabled)
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new HangfireDashboardAuthorizationFilter()]
    });
}

var skipAutoMigrate = string.Equals(app.Configuration["SUPPLYFLOW_SKIP_MIGRATE"], "true", StringComparison.OrdinalIgnoreCase);
if (!skipAutoMigrate)
{
    await DatabaseInitializer.InitializeAsync(app.Services, app.Environment, app.Configuration);
}

// Schedule recurring jobs after migrations so a fresh database is ready for JobStorage.
if (jobsOptions.Enabled)
{
    try
    {
        using var jobsScope = app.Services.CreateScope();
        var recurringJobs = jobsScope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
        recurringJobs.AddOrUpdate<MaintenanceJobs>(
            "overdue-loans", job => job.MarkOverdueLoansAsync(), jobsOptions.OverdueLoansCron);
        recurringJobs.AddOrUpdate<MaintenanceJobs>(
            "low-stock", job => job.CheckLowStockAsync(), jobsOptions.LowStockCron);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Could not schedule recurring jobs; the API keeps running.");
    }
}

app.Run();

public partial class Program;
