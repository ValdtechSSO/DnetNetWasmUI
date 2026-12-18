using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// The showcase served under /netwasm/, as on datalnet.com/netwasm/ next to the Dnet.Blazor sample (Dockerfile.showcase). The test
/// server answers 404 outside /netwasm/, so a URL that ignores &lt;base href&gt; (an asset, the sample data, a link) is
/// an error on the page. DNET_NETWASM_SUBPATH_URL points these tests at a running container instead.
/// </summary>
public sealed partial class SubPathHostingTests
{
    private const string BasePath = "/netwasm/";

    public static TheoryData<string> Routes() => new()
    {
        "/Buttons", "/Spoiler", "/Timeline", "/Forms", "/FormValidation", "/Localization", "/theming", "/BlGrid", "/GroupingExample", "/ImageEditor",
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Route_loads_under_the_base_path(string route)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync(route, basePath: BasePath);

        await Assertions.Expect(s.Page.Locator("main h1, main .dnet-app-comp-name").First).ToBeVisibleAsync();
        Assert.EndsWith(BasePath, await s.Page.EvaluateAsync<string>("document.baseURI"));
        Assert.Equal(BasePath + route[1..], new Uri(s.Page.Url).AbsolutePath);
        if (route == "/BlGrid")
            await Assertions.Expect(s.Page.Locator(".blg-center-cols-container [role=gridcell]").First).ToBeVisibleAsync();
        if (route == "/ImageEditor")
        {
            var image = s.Page.WaitForResponseAsync(response => response.Url.EndsWith("/img/blazor-logo.png", StringComparison.Ordinal));
            await s.Page.ClickAsync("#image-editor-demo");
            await s.Page.Locator(".dnet-crop-container").WaitForAsync();
            Assert.Equal(BasePath + "img/blazor-logo.png", new Uri((await image).Url).AbsolutePath);
        }

        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Links_navigation_and_reload_keep_the_base_path()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Skeleton", basePath: BasePath);

        // The menu's links carry the prefix and route in place.
        await s.Page.ClickAsync("nav a[href='/netwasm/Badge']");
        await Assertions.Expect(s.Page.Locator(".badge-page")).ToBeVisibleAsync();
        Assert.Equal("/netwasm/Badge", new Uri(s.Page.Url).AbsolutePath);
        await s.Page.ReloadAsync();
        await s.WaitReadyAsync();
        await Assertions.Expect(s.Page.Locator(".badge-page")).ToBeVisibleAsync();

        // The demos' plain links (full page loads, as in the Blazor sample) stay inside the showcase.
        await s.GotoAsync("/Spoiler");
        await Assertions.Expect(s.Page.Locator("#spoiler-visible-link")).ToHaveAttributeAsync("href", "/netwasm/PillTabs");
        await Assertions.Expect(s.Page.Locator("#spoiler-hidden-link")).ToHaveAttributeAsync("href", "/netwasm/theming");
        await s.GotoAsync("/Timeline");
        await Assertions.Expect(s.Page.Locator("#timeline-event-link")).ToHaveAttributeAsync("href", "/netwasm/PillTabs");
        await s.Page.ClickAsync("#timeline-event-link");
        await Assertions.Expect(s.Page).ToHaveURLAsync(AppUrl("PillTabs"));
        await s.WaitReadyAsync();

        // The base path itself: the home page navigates to the grid (History API), inside the prefix.
        await s.Page.GotoAsync(s.BaseUrl + "/");
        await Assertions.Expect(s.Page).ToHaveURLAsync(AppUrl("BlGrid"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task At_the_root_the_links_are_the_Blazor_samples()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Spoiler");
        await Assertions.Expect(s.Page.Locator("#spoiler-visible-link")).ToHaveAttributeAsync("href", "/PillTabs");
        await Assertions.Expect(s.Page.Locator("#spoiler-hidden-link")).ToHaveAttributeAsync("href", "/theming");
        // The menu renders Badge twice (one of them hidden), as at /netwasm/.
        await Assertions.Expect(s.Page.Locator("nav a[href='/Badge']").First).ToBeAttachedAsync();
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public void The_deployed_server_sends_the_tested_content_security_policy()
    {
        var template = File.ReadAllText(Path.Combine(ShowcaseServer.FindRoot(), "tools/deploy/showcase.nginx.conf.template"));
        var policies = CspHeader().Matches(template).Select(m => m.Groups[1].Value).Distinct().ToArray();
        Assert.Equal([ContentSecurityPolicy.Showcase, ContentSecurityPolicy.TraceViewer, ContentSecurityPolicy.DnetImageLab,
            ContentSecurityPolicy.DnetDocLab, ContentSecurityPolicy.DnetPdfLab], policies);
        // The PDF Lab's header is its page's policy with blob: scripts, for its workers, and frame-ancestors.
        var page = File.ReadAllText(Path.Combine(ShowcaseServer.FindRoot(), "samples/DnetPdfLab/wwwroot/index.html"));
        var pagePolicy = ContentSecurityPolicy.DnetPdfLab.Replace("; frame-ancestors 'none'", "", StringComparison.Ordinal)
            .Replace("'wasm-unsafe-eval' blob:;", "'wasm-unsafe-eval';", StringComparison.Ordinal);
        Assert.Contains($"content=\"{pagePolicy}\"", page);
    }

    private static Regex AppUrl(string page) => new($"^https?://[^/]+/netwasm/{page}(\\?|$)");

    [GeneratedRegex("add_header Content-Security-Policy \"([^\"]+)\" always;")]
    private static partial Regex CspHeader();
}
