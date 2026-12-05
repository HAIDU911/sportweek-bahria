using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Tokens;
using SportsWeek.Api.Auth;
using SportsWeek.Contracts;

namespace SportsWeek.Api.Setup;

/// <summary>Authentication, authorization, CORS, rate limiting and proxy handling — everything a reviewer needs to audit in one place.</summary>
public static class SecuritySetup
{
    public static string[] List(this IConfiguration cfg, string key) => cfg.GetSection(key).Get<string[]>() ?? [];

    /// <summary>Supabase JWT: issuer, audience, signature (JWKS ES256/RS256, or legacy HS256 secret), expiry. Roles never come from the token.</summary>
    public static IServiceCollection AddSportsWeekAuth(this IServiceCollection services, string supabaseUrl, string audience, string? legacySecret, bool isDev)
    {
        var issuer = supabaseUrl.TrimEnd('/') + "/auth/v1";
        var jwks = new JwksCache(new HttpClient { Timeout = TimeSpan.FromSeconds(5) }, issuer);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.RequireHttpsMetadata = !isDev;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = issuer,
                ValidateAudience = true, ValidAudience = audience,
                ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.FromSeconds(30),
                ValidateIssuerSigningKey = true, RequireSignedTokens = true,
                ValidAlgorithms = ["ES256", "RS256", "HS256"],
                IssuerSigningKeyResolver = (_, _, kid, _) =>
                    string.IsNullOrEmpty(legacySecret) ? jwks.Resolve(kid) : [new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(legacySecret))]
            };
        });
        services.AddTransient<IClaimsTransformation, ProfileClaimsTransformation>();
        services.AddAuthorizationBuilder()
            .AddPolicy("Admin", p => p.RequireAuthenticatedUser().RequireClaim(Claims.Role, "Admin"))
            .AddPolicy("Scorer", p => p.RequireAuthenticatedUser().RequireClaim(Claims.Role, "Scorer"))
            .AddPolicy("Insights", p => p.RequireAuthenticatedUser().RequireAssertion(c => c.User.HasClaim(Claims.Role, "Stakeholder") || c.User.HasClaim(Claims.Role, "Admin")))
            .AddPolicy("Captain", p => p.RequireAuthenticatedUser().RequireClaim(Claims.Role, "Captain"));
        return services;
    }

    public static IServiceCollection AddSportsWeekCors(this IServiceCollection services, string[] origins)
    {
        // Content-Disposition must be exposed or browsers hide the CSV filename from the frontend.
        services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins(origins).WithMethods("GET", "POST", "OPTIONS")
            .WithHeaders("Authorization", "Content-Type", "Idempotency-Key", "X-Correlation-Id", "X-Active-Role")
            .WithExposedHeaders("X-Correlation-Id", "Retry-After", "Content-Disposition")));
        return services;
    }

    private static string Who(HttpContext c) => c.User.FindFirst("sub")?.Value ?? c.Connection.RemoteIpAddress?.ToString() ?? "anon";

    public static IServiceCollection AddSportsWeekRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("public", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "anon", _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy("authenticated", c => RateLimitPartition.GetFixedWindowLimiter(Who(c), _ => new FixedWindowRateLimiterOptions { PermitLimit = 240, Window = TimeSpan.FromMinutes(1) }));
            o.AddPolicy("export", c => RateLimitPartition.GetFixedWindowLimiter(Who(c), _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) }));
            o.OnRejected = async (ctx, ct) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var ra)) ctx.HttpContext.Response.Headers.RetryAfter = ((int)ra.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await ctx.HttpContext.Response.WriteAsJsonAsync(new ErrorResponse("rate_limited", "Too many requests. Please slow down.", null, ctx.HttpContext.Items["CorrelationId"] as string), ct);
            };
        });
        return services;
    }

    /// <summary>
    /// Behind a platform load balancer (Azure/Render/Cloudflare) the real client IP arrives in X-Forwarded-For; without trusting it every
    /// visitor shares the proxy's IP and the per-IP rate limit would throttle everyone together. Enable with Proxy__TrustForwardedHeaders=true
    /// ONLY when the API is reachable exclusively through that platform proxy.
    /// </summary>
    public static IServiceCollection AddSportsWeekForwardedHeaders(this IServiceCollection services, bool trustAll, bool isDev)
    {
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            if (trustAll) { o.KnownNetworks.Clear(); o.KnownProxies.Clear(); o.ForwardLimit = 1; }
            else if (isDev) o.KnownProxies.Add(IPAddress.Loopback);
        });
        return services;
    }
}
