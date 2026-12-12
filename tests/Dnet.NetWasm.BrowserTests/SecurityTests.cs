namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// The showcase under the strict Content Security Policy of docs/guide/browser-support.md: the pages, their overlays, the
/// custom elements of dnet.mjs, grid, image editor, transit worker (and the transit engine on the page), the desktop and the
/// WebGL radar run under the deployed showcase policy.
/// </summary>
public sealed class SecurityTests
{
    private static readonly string Policy = ContentSecurityPolicy.Showcase;

    public static TheoryData<string, string> Pages() => new()
    {
        { "/Buttons", "" },
        { "/Spoiler", "" },
        { "/PillTabs", "" },
        { "/Dialog", "#dialog-open" },
        { "/Tooltip", "hover:#tooltip-basic-trigger" },
        { "/Select", "#select-dependent .dnet-plain-select" },
        { "/DatePicker", "#date-picker-single .date-picker-trigger" },
        { "/RowSelectionExample", "" },
        { "/theming", "" },
        { "/ImageEditor", "#image-editor-demo" },
        { "/TradingDesk", "" },
        { "/RushHour", "" },
        { "/Desktop", "" },
        { "/AirTraffic", "#demo-insight-open" },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Pages_run_under_the_strict_content_security_policy(string path, string action)
    {
        if (!ShowcaseServer.Enabled) return;
        var baseUrl = await ShowcaseServer.BaseUrlAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        await ContentSecurityPolicy.ApplyAsync(context, Policy);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add("console: " + message.Text); };
        page.PageError += (_, error) => errors.Add("page: " + error);
        page.Response += (_, response) => { if (response.Status >= 400) errors.Add($"HTTP {response.Status}: {response.Url}"); };
        var loaded = new List<string>();
        page.Response += (_, response) => { if (response.Ok) loaded.Add(response.Url); };

        var options = path == "/ImageEditor" ? "&imageMax=96" : "";
        await page.GotoAsync($"{baseUrl}{path}?theme=light&lang=en{options}");
        // Locator waits, not WaitForFunction: a polled function is a string the policy refuses to evaluate.
        await page.Locator("html[data-showcase-ready='true']").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });
        await page.Locator("main.dnet-desktop-content > :not([data-dnet-host=spinner])").First.WaitForAsync();
        if (action.StartsWith("hover:", StringComparison.Ordinal)) await page.HoverAsync(action[6..]);
        else if (action.Length > 0) await page.ClickAsync(action);
        if (action.Length > 0) await page.Locator(".cdk-overlay-pane").First.WaitForAsync();
        if (path == "/RushHour")
        {
            await Assertions.Expect(page.Locator("#rh-population")).ToHaveTextAsync("1,000");
            // The engine also loads on the page itself, under the same policy.
            await page.ClickAsync("#rh-engine-main");
            await Assertions.Expect(page.Locator(".rh-card.main")).ToHaveCountAsync(1);
            await Assertions.Expect(page.Locator("#rh-rate")).Not.ToHaveTextAsync("0");
        }

        if (path == "/Desktop") await Assertions.Expect(page.Locator("#dk-layer > .dk-window")).ToHaveCountAsync(3);
        if (path == "/AirTraffic")
        {
            await Assertions.Expect(page.Locator("#atc-radar canvas")).ToHaveCountAsync(2);
            await Assertions.Expect(page.Locator("#demo-insight-panel")).ToBeVisibleAsync();
        }
        if (path == "/ImageEditor")
        {
            await page.Locator(".dnet-crop-container").WaitForAsync();
            var editor = page.Locator(".dnet-image-editor");
            await editor.GetByRole(AriaRole.Button, new() { Name = "Rotate right", Exact = true }).ClickAsync();
            await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
            await page.Locator("#image-editor-result-image").WaitForAsync();
            Assert.DoesNotContain(loaded, url => url.Contains("/photon/", StringComparison.Ordinal));
        }

        await page.WaitForTimeoutAsync(800);
        var violations = await ContentSecurityPolicy.ViolationsAsync(page);
        Assert.True(violations.Length == 0, string.Join("\n", violations));
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public async Task Benchmark_report_runs_under_the_strict_content_security_policy()
    {
        if (!ShowcaseServer.Enabled) return;
        var baseUrl = await ShowcaseServer.BaseUrlAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        await ContentSecurityPolicy.ApplyAsync(context, Policy);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add("console: " + message.Text); };
        page.PageError += (_, error) => errors.Add("page: " + error);
        page.Response += (_, response) => { if (response.Status >= 400) errors.Add($"HTTP {response.Status}: {response.Url}"); };

        await page.GotoAsync($"{baseUrl}/report.html");
        await Assertions.Expect(page.Locator("#tbody tr")).ToHaveCountAsync(19);
        await Assertions.Expect(page.Locator("#chart-mount .bar-row")).ToHaveCountAsync(5);

        await page.ClickAsync("#filters button[data-cat='sort']");
        await Assertions.Expect(page.Locator("#tbody tr")).ToHaveCountAsync(4);

        await page.ClickAsync("#themeToggle");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "dark");

        var violations = await ContentSecurityPolicy.ViolationsAsync(page);
        Assert.True(violations.Length == 0, string.Join("\n", violations));
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }
}
