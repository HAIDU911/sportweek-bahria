using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using SportsWeek.Api;
using SportsWeek.Api.Auth;
using SportsWeek.Api.Endpoints;
using SportsWeek.Api.Middleware;
using SportsWeek.Api.Setup;
using SportsWeek.Application.Abstractions;
using SportsWeek.Application.Security;
using SportsWeek.Application.Services;
using SportsWeek.Contracts;
using SportsWeek.Infrastructure.Data;
using SportsWeek.Infrastructure.Email;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var isDev = builder.Environment.IsDevelopment();

// ---------- fail fast on missing security-critical configuration ----------
string Require(string key) =>
    cfg[key] is { Length: > 0 } v ? v : throw new InvalidOperationException($"Missing required configuration '{key}'. See .env.example.");

var supabaseUrl = Require("Supabase:Url").TrimEnd('/');
var connString = Require("ConnectionStrings:Supabase");
var audience = cfg["Supabase:Audience"] ?? "authenticated";
var legacySecret = cfg["Supabase:JwtSecret"];

DapperConfig.Init();
builder.Services.AddSingleton(NpgsqlDataSource.Create(connString));
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

// ---------- application services ----------
builder.Services.AddSingleton(new RoleProvisioner(cfg.List("Auth:Admins"), cfg.List("Auth:Scorers"), cfg.List("Auth:Stakeholders")));
builder.Services.AddSingleton(new EmailDomainPolicy(cfg.List("Auth:AllowedDomains")));
builder.Services.AddSingleton<IAuditWriter, AuditWriter>();
builder.Services.AddSingleton<IProfileStore, ProfileStore>();
builder.Services.AddSingleton<IAdminReadStore, AdminReadStore>();
builder.Services.AddSingleton<ICaptainStore, CaptainStore>();
builder.Services.AddSingleton<IPublicReadStore, PublicReadStore>();
builder.Services.AddSingleton<IdentityProvisioningService>();
builder.Services.AddSingleton<IOpsStore, OpsStore>();
builder.Services.AddSingleton<ICaptainExtrasStore, CaptainExtrasStore>();
builder.Services.AddSingleton<AdminDirectoryService>();
builder.Services.AddSingleton<InsightsService>();
builder.Services.AddSingleton<ICatalogStore, CatalogStore>();
builder.Services.AddSingleton<CatalogService>();
builder.Services.AddSingleton<TournamentOpsService>();

// ---------- email (optional): Email__Provider = Resend | Smtp. Without it, notifications stay in-app and emails queue in the outbox.
var emailProvider = cfg["Email:Provider"] ?? "None";
if (emailProvider is "Resend" or "Smtp")
{
    var eo = new EmailOptions(emailProvider, Require("Email:From"), cfg["Email:ResendApiKey"], cfg["Email:Smtp:Host"], int.TryParse(cfg["Email:Smtp:Port"], out var sp) ? sp : 587, cfg["Email:Smtp:User"], cfg["Email:Smtp:Password"]);
    builder.Services.AddSingleton(eo);
    builder.Services.AddSingleton<EmailOutboxStore>();
    if (emailProvider == "Resend") builder.Services.AddHttpClient<IEmailSender, ResendEmailSender>(h => h.Timeout = TimeSpan.FromSeconds(10));
    else builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
    builder.Services.AddHostedService<EmailOutboxWorker>();
}
builder.Services.AddSingleton<CaptainService>();

// ---------- security (auth, CORS, rate limits, proxy) — see Setup/SecuritySetup.cs ----------
builder.Services.AddSportsWeekAuth(supabaseUrl, audience, legacySecret, isDev);
builder.Services.AddSportsWeekCors(cfg.List("Cors:Origins"));
builder.Services.AddSportsWeekRateLimiting();
builder.Services.AddSportsWeekForwardedHeaders(cfg.GetValue<bool>("Proxy:TrustForwardedHeaders"), isDev);

builder.Services.AddHealthChecks().AddCheck<DbHealthCheck>("database", tags: ["ready"]);
builder.Services.AddSingleton<DbHealthCheck>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
builder.WebHost.ConfigureKestrel(k => { k.AddServerHeader = false; k.Limits.MaxRequestBodySize = 64 * 1024; });
if (isDev) { builder.Services.AddEndpointsApiExplorer(); builder.Services.AddSwaggerGen(); }

// Platforms like Render/Railway/Heroku tell the app which port to bind via PORT.
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port) builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
if (!isDev) builder.Logging.AddJsonConsole();   // structured logs: searchable in any log viewer, no secrets logged

var app = builder.Build();

// One address listed under several roles lets one person act as each (one at a time). Fine for solo testing; use different people in production.
foreach (var dup in app.Services.GetRequiredService<RoleProvisioner>().AddressesInMultipleLists())
    app.Logger.LogWarning("{Address} is listed under more than one role (Admin/Scorer/Stakeholder). They can switch between them in the UI.", dup);

app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ExceptionMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!isDev) { app.UseHsts(); app.UseHttpsRedirection(); }
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

if (isDev) { app.UseSwagger(); app.UseSwaggerUI(); } // Swagger is never exposed outside Development

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });                      // liveness: no DB dependency
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = c => c.Tags.Contains("ready"),   // readiness: 503 when the database is unreachable or not migrated
    ResponseWriter = async (ctx, report) =>      // safe, human-readable reasons only (the messages above never contain secrets)
    {
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsJsonAsync(new { status = report.Status.ToString(), checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString(), detail = e.Value.Description }) });
    }
});
app.MapSportsWeek();

app.Run();

public partial class Program;
