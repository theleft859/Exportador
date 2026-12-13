using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.EntityFrameworkCore;
using Skaphe.Exporter.Api.Data;
using Skaphe.Exporter.Api.Domain;

namespace Skaphe.Exporter.Api.Services;

public static class ApiSecurity
{
    public static void Configure(WebApplicationBuilder builder)
    {
        var cfg = builder.Configuration;
        var mode = cfg["Security:Mode"] ?? "Windows";
        if (mode is not ("Windows" or "ApiKey") && !(mode == "Development" && builder.Environment.IsDevelopment()))
            throw new InvalidOperationException("Security:Mode must be Windows, ApiKey, or Development only in Development.");
        if (mode == "ApiKey" && (cfg["Security:ApiKey"]?.Length ?? 0) < 32)
            throw new InvalidOperationException("ApiKey production requires Security:ApiKey of at least 32 characters.");
        if (mode == "Development" && ((cfg["Security:ApiKey"]?.Length ?? 0) < 32 || (cfg["Security:WorkerKey"]?.Length ?? 0) < 32))
            throw new InvalidOperationException("Development requires generated API and Worker keys of at least 32 characters.");
        if (cfg.GetSection("Security:WorkerKeys").GetChildren().Any(x => (x.Value?.Length ?? 0) < 32))
            throw new InvalidOperationException("Worker credentials must have at least 32 characters.");
        var origins = cfg.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length == 0 || origins.Any(x => !Uri.TryCreate(x, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" || x.Contains('*')))
            throw new InvalidOperationException("Configure explicit Security:AllowedOrigins.");
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).WithHeaders("Content-Type", "X-API-Key", "X-Worker-Key").WithMethods("GET", "POST", "PUT", "DELETE").AllowCredentials()));
        if (mode == "Windows")
            builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
        else
            builder.Services.AddAuthentication();
    }

    public static async Task Authenticate(HttpContext ctx, RequestDelegate next)
    {
        if (ctx.Request.Path == "/health" || ctx.Request.Method == "OPTIONS") { await next(ctx); return; }
        var cfg = ctx.RequestServices.GetRequiredService<IConfiguration>();
        var env = ctx.RequestServices.GetRequiredService<IHostEnvironment>();
        if (!env.IsDevelopment() && !ctx.Request.IsHttps && !ctx.Request.Headers.ContainsKey("X-Forwarded-Proto") && !cfg.GetValue("Security:AllowInsecureTransport", false)) { ctx.Response.StatusCode = 400; return; }
        var mutation = ctx.Request.Method is "POST" or "PUT" or "DELETE";
        // Explicit origins also protect Windows credentials against cross-site writes.
        if (mutation && ctx.Request.Headers.TryGetValue("Origin", out var origin) &&
            !(cfg.GetSection("Security:AllowedOrigins").Get<string[]>() ?? []).Contains(origin.ToString(), StringComparer.Ordinal))
        { ctx.Response.StatusCode = 403; return; }
        // Worker-to-API traffic is machine-to-machine and must never fall through
        // to Windows/Negotiate authorization. The UI may use Windows auth, but
        // worker registration, heartbeat, lease and job callbacks use the key.
        // Only the machine-to-machine POST endpoints use worker credentials.
        // GET /workers and the enable/disable PUT are operator UI endpoints;
        // treating the whole route as a worker route made the production UI
        // receive 401 even when it supplied the configured API key/Windows auth.
        var worker = ctx.Request.Path.StartsWithSegments("/api/v1/workers") && ctx.Request.Method == "POST";
        if (worker)
        {
            var supplied = ctx.Request.Headers["X-Worker-Key"].ToString();
            var keys = cfg.GetSection("Security:WorkerKeys").GetChildren();
            var identity = keys.FirstOrDefault(k => Matches(supplied, k.Value))?.Key;
            if (identity is null && cfg["Security:Mode"] is "Development" or "ApiKey" && Matches(supplied, cfg["Security:WorkerKey"])) identity = "shared-worker";
            if (identity is null) { ctx.Response.StatusCode = 401; return; }
            ctx.Items["Actor"] = "worker:" + identity;
            ctx.Items["WorkerIdentity"] = identity;
            await next(ctx);
            return;
        }
        else if (cfg["Security:Mode"] is "Development" or "ApiKey")
        {
            if (!Matches(ctx.Request.Headers["X-API-Key"].ToString(), cfg["Security:ApiKey"])) { ctx.Response.StatusCode = 401; return; }
            ctx.Items["Actor"] = "development-admin";
        }
        else
        {
            if (ctx.User.Identity?.IsAuthenticated != true) { await ctx.ChallengeAsync(); return; }
            bool Member(string role) => (cfg.GetSection("Security:Groups:" + role).Get<string[]>() ?? []).Any(ctx.User.IsInRole);
            var admin = Member("Admin");
            var operatorRole = Member("Operator");
            var adminOnly = mutation && (ctx.Request.Path.StartsWithSegments("/api/v1/projects") || ctx.Request.Path.StartsWithSegments("/api/v1/workers"));
            if (!(admin || (!adminOnly && operatorRole) || (!mutation && Member("Auditor"))))
            { ctx.Response.StatusCode = 403; return; }
            ctx.Items["Actor"] = ctx.User.Identity.Name ?? "domain-user";
        }
        await next(ctx);
    }

    private static bool Matches(string supplied, string? expected) => !string.IsNullOrWhiteSpace(expected) &&
        supplied.Length >= 32 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(supplied)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    public static async Task Mutate(HttpContext ctx, RequestDelegate next)
    {
        if (ctx.Request.Method is not ("POST" or "PUT" or "DELETE")) { await next(ctx); return; }
        var db = ctx.RequestServices.GetRequiredService<AppDbContext>();
        await using var tx = await MutationLock.AcquireAsync(db, ctx.RequestAborted);
        var original = ctx.Response.Body;
        await using var buffer = new MemoryStream();
        ctx.Response.Body = buffer;
        try
        {
            await next(ctx);
            if (ctx.Response.StatusCode < 400)
            {
                await tx.CommitAsync(ctx.RequestAborted);
            }
            else await tx.RollbackAsync(ctx.RequestAborted);
            buffer.Position = 0;
            await buffer.CopyToAsync(original, ctx.RequestAborted);
        }
        finally { ctx.Response.Body = original; }
    }
}
