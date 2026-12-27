using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GasStation.Tests;

/// <summary>The API can serve the Angular build itself, for a host with one website.</summary>
public sealed class WebAppHostingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("wwwroot").FullName;
    private readonly ApiFactory _factory = new();
    private readonly WebApplicationFactory<Program> _withWebRoot;

    public WebAppHostingTests()
    {
        File.WriteAllText(Path.Combine(_root, "index.html"), "<html>app</html>");
        File.WriteAllText(Path.Combine(_root, "config.json"), "{}");
        File.WriteAllText(Path.Combine(_root, "main-Ab12cD34.js"), "1");
        _withWebRoot = _factory.WithWebHostBuilder(b => b.UseWebRoot(_root));
    }

    [Theory]
    [InlineData("/", "no-cache")]
    [InlineData("/reports/daily", "no-cache")]
    [InlineData("/config.json", "no-store")]
    [InlineData("/main-Ab12cD34.js", "public, max-age=31536000, immutable")]
    public async Task Web_app_files_and_routes_are_served(string path, string cache)
    {
        var res = await _withWebRoot.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(cache, string.Join(", ", res.Headers.GetValues("Cache-Control")));
        Assert.Contains("script-src 'self'", res.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Api_keeps_its_own_answers_and_headers()
    {
        var client = _withWebRoot.CreateClient();

        var unknown = await client.GetAsync("/api/no-such-thing");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Contains("default-src 'none'", unknown.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/branches")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/missing.js")).StatusCode);
    }

    [Fact]
    public async Task Without_a_web_build_nothing_is_served() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateClient().GetAsync("/")).StatusCode);

    public void Dispose()
    {
        _withWebRoot.Dispose();
        _factory.Dispose();
        Directory.Delete(_root, true);
    }
}
