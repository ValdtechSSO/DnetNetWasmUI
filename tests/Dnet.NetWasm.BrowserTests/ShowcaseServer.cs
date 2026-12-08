using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// Serves the published showcase (tools/e2e/serve_static.py: correct MIME types and an index.html fallback
/// for deep links) once per test run and base path, or uses DNET_NETWASM_BASE_URL (the root) and
/// DNET_NETWASM_SUBPATH_URL (a sub-path such as http://localhost:8088/netwasm) when they are set.
/// </summary>
internal static class ShowcaseServer
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly Dictionary<string, string> BaseUrls = [];

    internal static bool Enabled => string.Equals(Environment.GetEnvironmentVariable("DNET_NETWASM_BROWSER_TESTS"), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The URL the app path "/" maps to, without a trailing slash: append "/Buttons" for a page.</summary>
    /// <param name="basePath">The path the showcase is served under, starting and ending with "/".</param>
    internal static async Task<string> BaseUrlAsync(string basePath = "/")
    {
        if (!basePath.StartsWith('/') || !basePath.EndsWith('/')) throw new ArgumentException($"Not a base path: {basePath}", nameof(basePath));
        await Gate.WaitAsync();
        try
        {
            if (BaseUrls.TryGetValue(basePath, out var known)) return known;
            var configured = Environment.GetEnvironmentVariable(basePath == "/" ? "DNET_NETWASM_BASE_URL" : "DNET_NETWASM_SUBPATH_URL");
            if (!string.IsNullOrEmpty(configured))
            {
                var url = configured.TrimEnd('/');
                if (basePath != "/" && !new Uri(url + "/").AbsolutePath.Equals(basePath, StringComparison.Ordinal))
                    throw new InvalidOperationException($"DNET_NETWASM_SUBPATH_URL must serve the showcase under {basePath}: {configured}");
                return BaseUrls[basePath] = url;
            }

            var root = FindRoot();
            var publish = Environment.GetEnvironmentVariable("DNET_NETWASM_PUBLISH_DIR")
                ?? Path.Combine(root, "samples/Dnet.NetWasm.Showcase/bin/Release/net10.0-netwasm/publish");
            if (!File.Exists(Path.Combine(publish, "index.html")))
                throw new InvalidOperationException($"No published showcase at {publish}. Run: dotnet publish samples/Dnet.NetWasm.Showcase -c Release");

            var port = FreePort();
            var server = Process.Start(new ProcessStartInfo("python3")
            {
                ArgumentList = { Path.Combine(root, "tools/e2e/serve_static.py"), publish, port.ToString(), basePath },
                Environment = { ["SERVE_QUIET"] = "1" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            })!;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { server.Kill(); } catch { } };
            var served = $"http://127.0.0.1:{port}{basePath.TrimEnd('/')}";
            using var http = new HttpClient();
            for (var i = 0; i < 100; i++)
            {
                try
                {
                    if ((await http.GetAsync(served + "/")).StatusCode == HttpStatusCode.OK) return BaseUrls[basePath] = served;
                }
                catch (HttpRequestException)
                {
                }

                await Task.Delay(100);
            }

            throw new InvalidOperationException("The static server did not start: " + await server.StandardError.ReadToEndAsync());
        }
        finally
        {
            Gate.Release();
        }
    }

    internal static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "styles.upstream.json"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
