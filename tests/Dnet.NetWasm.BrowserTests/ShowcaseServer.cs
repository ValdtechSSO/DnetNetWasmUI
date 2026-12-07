using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// Serves the published showcase (tools/e2e/serve_static.py: correct MIME types and an index.html fallback
/// for deep links) once per test run, or uses DNET_NETWASM_BASE_URL when it is set.
/// </summary>
internal static class ShowcaseServer
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string? baseUrl;
    private static Process? server;

    internal static bool Enabled => string.Equals(Environment.GetEnvironmentVariable("DNET_NETWASM_BROWSER_TESTS"), "true", StringComparison.OrdinalIgnoreCase);

    internal static async Task<string> BaseUrlAsync()
    {
        if (baseUrl is not null) return baseUrl;
        await Gate.WaitAsync();
        try
        {
            if (baseUrl is not null) return baseUrl;
            var configured = Environment.GetEnvironmentVariable("DNET_NETWASM_BASE_URL");
            if (!string.IsNullOrEmpty(configured)) return baseUrl = configured.TrimEnd('/');

            var root = FindRoot();
            var publish = Environment.GetEnvironmentVariable("DNET_NETWASM_PUBLISH_DIR")
                ?? Path.Combine(root, "samples/Dnet.NetWasm.Showcase/bin/Release/net10.0-netwasm/publish");
            if (!File.Exists(Path.Combine(publish, "index.html")))
                throw new InvalidOperationException($"No published showcase at {publish}. Run: dotnet publish samples/Dnet.NetWasm.Showcase -c Release");

            var port = FreePort();
            server = Process.Start(new ProcessStartInfo("python3")
            {
                ArgumentList = { Path.Combine(root, "tools/e2e/serve_static.py"), publish, port.ToString() },
                Environment = { ["SERVE_QUIET"] = "1" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            })!;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { server.Kill(); } catch { } };
            var url = $"http://127.0.0.1:{port}";
            using var http = new HttpClient();
            for (var i = 0; i < 100; i++)
            {
                try
                {
                    if ((await http.GetAsync(url + "/")).StatusCode == HttpStatusCode.OK) return baseUrl = url;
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
