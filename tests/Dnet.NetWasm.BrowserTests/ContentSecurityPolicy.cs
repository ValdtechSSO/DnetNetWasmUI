namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// Serves pages with a Content Security Policy header (added to every document response by the browser context) and records the
/// violations the page reports. The policy is the one documented in docs/guide/browser-support.md.
/// </summary>
internal static class ContentSecurityPolicy
{
    // NetWasm.UI's strict policy, plus img-src: Dnet's stylesheet (Dnet.Blazor's, unchanged) draws its icons as data: SVG images,
    // and the image editor decodes through a blob: image when createImageBitmap cannot.
    internal const string Strict =
        "default-src 'self'; script-src 'self' 'wasm-unsafe-eval' blob:; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
        "object-src 'none'; base-uri 'self'; frame-ancestors 'none'; require-trusted-types-for 'script'; trusted-types nwui";

    /// <summary>
    /// <see cref="Strict"/> plus the showcase's Roboto from Google Fonts (the Blazor sample's page base): the policy the deployed
    /// showcase sends (tools/deploy/showcase.nginx.conf.template).
    /// </summary>
    internal static readonly string Showcase = Strict.Replace("style-src 'self' 'unsafe-inline';",
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src https://fonts.gstatic.com;", StringComparison.Ordinal) + " rush-hour-worker dnet-image-worker";

    /// <summary>
    /// <see cref="Strict"/> plus the Trusted Types policy that creates the trace engine's worker: the policy the deployed trace
    /// viewer sends under /netwasm/trace-viewer/ (tools/deploy/showcase.nginx.conf.template).
    /// </summary>
    internal const string TraceViewer = Strict + " trace-viewer-worker";

    internal const string DnetImageLab = Strict + " dnet-image-lab-worker";

    internal const string DnetDocLab = Strict + " dnet-doc-lab-worker";

    /// <summary>
    /// The policy the deployed DnetPdfLab sends under /netwasm/dnet-pdf-lab/: its page's own (samples/DnetPdfLab/wwwroot/index.html),
    /// without Trusted Types, plus blob: scripts and frame-ancestors. Its workers have only this header's policy, and NetWasm's
    /// runtime imports modules from blob: URLs in them.
    /// </summary>
    internal const string DnetPdfLab =
        "default-src 'self'; script-src 'self' 'wasm-unsafe-eval' blob:; worker-src 'self'; img-src 'self' blob:; object-src 'none'; " +
        "base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>Applies <paramref name="policy"/> to the documents the context loads, and collects violations in <c>window.__cspViolations</c>.</summary>
    internal static async Task ApplyAsync(IBrowserContext context, string policy)
    {
        await context.AddInitScriptAsync("""
            window.__cspViolations = [];
            document.addEventListener('securitypolicyviolation', e =>
                window.__cspViolations.push(`${e.violatedDirective}: ${e.blockedURI || e.sample || 'inline'}`));
            """);
        await context.RouteAsync("**/*", async route =>
        {
            if (route.Request.ResourceType != "document")
            {
                await route.ContinueAsync();
                return;
            }

            var response = await route.FetchAsync();
            var headers = new Dictionary<string, string>(response.Headers) { ["content-security-policy"] = policy };
            await route.FulfillAsync(new() { Response = response, Headers = headers });
        });
    }

    internal static Task<string[]> ViolationsAsync(IPage page) => page.EvaluateAsync<string[]>("() => window.__cspViolations ?? []");
}
