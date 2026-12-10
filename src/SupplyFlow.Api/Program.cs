using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using SupplyFlow.Api.Persistence;
using SupplyFlow.Api.Security;
using SupplyFlow.BuildingBlocks.Application.Context;
using SupplyFlow.BuildingBlocks.Application.Contracts;
using SupplyFlow.BuildingBlocks.Application.Events;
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
builder.Services.AddScoped<IModuleEventBus, InProcessModuleEventBus>();
builder.Services.AddSingleton<JwtTokenService>();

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
app.UseCors("FrontendPolicy");
app.UseAuthentication();
app.UseMiddleware<TenantContextMiddleware>();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

var skipAutoMigrate = string.Equals(app.Configuration["SUPPLYFLOW_SKIP_MIGRATE"], "true", StringComparison.OrdinalIgnoreCase);
if (!skipAutoMigrate)
{
    await DatabaseInitializer.InitializeAsync(app.Services, app.Environment, app.Configuration);
}

app.Run();

public partial class Program;
