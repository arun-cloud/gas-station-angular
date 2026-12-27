namespace GasStation.Api.Infrastructure;

/// <summary>
/// Response headers for a JSON API that browsers should never render, frame or cache.
/// The web container's nginx sets its own headers for the Angular app.
/// </summary>
public static class SecurityHeaders
{
    public static IApplicationBuilder UseApiSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h.XContentTypeOptions = "nosniff";
                h.XFrameOptions = "DENY";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
                // Files of the web app set their own policy (WebAppHosting).
                if (h.ContentSecurityPolicy.Count > 0) return Task.CompletedTask;
                h["Referrer-Policy"] = "no-referrer";
                // The Scalar API reference (Development only) is an HTML page with its own scripts and styles.
                if (!ctx.Request.Path.StartsWithSegments("/scalar"))
                    h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                h["Cross-Origin-Resource-Policy"] = "same-site";
                // Invoices, payroll-like cash figures and tokens must not sit in shared caches or the back-forward cache.
                if (ctx.Request.Path.StartsWithSegments("/api")) h.CacheControl = "no-store";
                h.Remove("Server");
                return Task.CompletedTask;
            });
            await next();
        });
}

/// <summary>Refuses to start a non-development host with settings that are unsafe or missing.</summary>
public static class StartupChecks
{
    public static void Validate(IConfiguration config, IHostEnvironment env)
    {
        if (env.IsDevelopment() || env.IsEnvironment("Testing")) return;
        var problems = new List<string>();
        var key = config["Jwt:Key"] ?? "";
        if (key.Length < 32) problems.Add("Jwt__Key must be at least 32 characters.");
        if (key.Contains("replace-with", StringComparison.OrdinalIgnoreCase) || key.Contains("local-demo", StringComparison.OrdinalIgnoreCase))
            problems.Add("Jwt__Key is still the example value; generate a random one (for example: openssl rand -base64 48).");
        var provider = config["Database:Provider"] ?? "SqlServer";
        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(config.GetConnectionString("Default")))
            problems.Add("ConnectionStrings__Default is empty.");
        if ((config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? []).Any(o => o.Trim() == "*"))
            problems.Add("Cors__AllowedOrigins must list exact origins, not *.");
        // ZATCA phase 2 keeps unit keys encrypted with this key; it must be present and the right size.
        if (config.GetValue("Zatca:Phase2Enabled", false))
        {
            var env2 = config["Zatca:Environment"] ?? "";
            if (env2 is not ("Sandbox" or "Simulation" or "Production"))
                problems.Add("Zatca__Environment must be Sandbox, Simulation or Production when Zatca__Phase2Enabled is true.");
            var kek = config["Zatca:KeyEncryptionKey"] ?? "";
            var ok = false;
            try { ok = Convert.FromBase64String(kek.Trim()).Length == 32; } catch (FormatException) { }
            if (!ok) problems.Add("Zatca__KeyEncryptionKey must be Base64 of 32 random bytes (for example: openssl rand -base64 32).");
        }
        if (problems.Count > 0)
            throw new InvalidOperationException("Configuration is not safe for " + env.EnvironmentName + ": " + string.Join(" ", problems));
    }
}
