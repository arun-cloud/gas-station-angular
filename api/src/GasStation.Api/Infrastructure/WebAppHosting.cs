namespace GasStation.Api.Infrastructure;

/// <summary>
/// Serves the Angular build from wwwroot, for hosts that run one website and no nginx (docs/DEMO-HOSTING.md).
/// Off when wwwroot has no index.html, which is the case in Docker and in local development.
/// </summary>
public static class WebAppHosting
{
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; "
        + "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static bool HasWebApp(this WebApplication app) =>
        app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists;

    /// <summary>Static files, with the same cache rules as web/nginx/default.conf.</summary>
    public static void UseWebApp(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles(FileOptions());
    }

    /// <summary>Angular routes open index.html; unknown API addresses stay 404.</summary>
    public static void MapWebApp(this WebApplication app)
    {
        app.MapFallback("/api/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound));
        app.MapFallbackToFile("index.html", FileOptions());
    }

    private static StaticFileOptions FileOptions() => new()
    {
        OnPrepareResponse = file =>
        {
            var headers = file.Context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers.CacheControl = file.File.Name switch
            {
                "config.json" => "no-store",
                var name when IsHashed(name) => "public, max-age=31536000, immutable",
                _ => "no-cache",
            };
        },
    };

    // Build output such as main-AB12CD34.js never changes under the same name.
    private static bool IsHashed(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, @"-[A-Za-z0-9_-]{8}\.(js|css)$");
}
