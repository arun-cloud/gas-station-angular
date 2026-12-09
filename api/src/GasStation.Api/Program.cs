using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GasStation.Api.Infrastructure;
using GasStation.Application;
using GasStation.Application.Common;
using GasStation.Domain.Enums;
using GasStation.Infrastructure;
using GasStation.Infrastructure.Identity;
using GasStation.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
builder.Services.AddOptions<GasStation.Api.Jobs.NotificationOptions>().Bind(config.GetSection(GasStation.Api.Jobs.NotificationOptions.Section));
builder.Services.AddHostedService<GasStation.Api.Jobs.NotificationScanner>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<ValidationFilter>();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();

builder.Services.AddControllers(o => o.Filters.AddService<ValidationFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(o =>
    {
        // Model-binding errors use the same ProblemDetails shape as everything else.
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var problem = new Microsoft.AspNetCore.Mvc.ValidationProblemDetails(ctx.ModelState)
            {
                Status = 400, Title = "One or more fields are invalid.",
            };
            problem.Extensions["code"] = "validation";
            return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(problem);
        };
    });
builder.Services.AddOpenApi();

var jwt = config.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key.PadRight(32))),
            ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "name", RoleClaimType = TokenService.RoleClaim,
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.AdminOnly, p => p.RequireRole(nameof(UserRole.Admin)))
    .AddPolicy(Policies.ManagerOrAdmin, p => p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Manager)));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Password guessing: tight per-IP limit on sign-in and registration.
    var signInLimit = config.GetValue("RateLimits:SignInPerMinute", 20);
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = signInLimit, Window = TimeSpan.FromMinutes(1) }));
    // Token refresh happens on every page load; several tills often share one station IP.
    var refreshLimit = config.GetValue("RateLimits:RefreshPerMinute", 300);
    o.AddPolicy("refresh", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = refreshLimit, Window = TimeSpan.FromMinutes(1) }));
});

var allowedOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

// Behind the nginx container: trust X-Forwarded-For so rate limits apply per real client.
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                         | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

if (config.GetValue("Database:MigrateOnStartup", false) || config.GetValue("Database:SeedOnStartup", false))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (config.GetValue("Database:MigrateOnStartup", false))
    {
        if (db.Database.IsSqlite()) await db.Database.EnsureCreatedAsync();
        else await db.Database.MigrateAsync();
    }
    if (config.GetValue("Database:SeedOnStartup", false)) await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
}

app.Run();

public partial class Program;
