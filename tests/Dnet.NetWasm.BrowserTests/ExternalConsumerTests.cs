using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// samples/Dnet.NetWasm.Examples built outside the repository against the packed packages (tools/check-external-consumer.sh sets
/// DNET_NETWASM_EXTERNAL_URL), served with the strict Content Security Policy of docs/guide/browser-support.md: every guide's
/// example works, with no console error, failed request or policy violation.
/// </summary>
public sealed class ExternalConsumerTests
{
    private static string? Url => Environment.GetEnvironmentVariable("DNET_NETWASM_EXTERNAL_URL")?.TrimEnd('/');

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_guides_examples_run_from_the_packages_under_the_strict_policy(string browserName)
    {
        if (Url is null) return;
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await (browserName == "webkit" ? playwright.Webkit : playwright.Chromium).LaunchAsync(new() { Headless = true });
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.Strict);
        var page = await context.NewPageAsync();
        var errors = new List<string>();
        page.Console += (_, message) => { if (message.Type == "error") errors.Add("console: " + message.Text); };
        page.PageError += (_, error) => errors.Add("page: " + error);
        page.RequestFailed += (_, request) => errors.Add("request failed: " + request.Url);
        page.Response += (_, response) => { if (response.Status >= 400) errors.Add($"HTTP {response.Status}: {response.Url}"); };

        // Violations are recorded per document: collect them before each navigation.
        var violations = new List<string>();
        async Task Collect()
        {
            if (page.Url.StartsWith("http", StringComparison.Ordinal)) violations.AddRange(await ContentSecurityPolicy.ViolationsAsync(page));
        }

        async Task Open(string path)
        {
            await Collect();
            await page.GotoAsync(Url + path);
            // Locator waits, not WaitForFunction: a polled function is a string the policy refuses to evaluate.
            await page.Locator("html[data-examples-ready='true']").WaitForAsync(new() { State = WaitForSelectorState.Attached });
            await page.Locator(".examples > main > *").First.WaitForAsync();
        }

        // The package linked its stylesheet and the themes into index.html at build time.
        await Open("/");
        Assert.True(await page.Locator("link[href$='_content/Dnet.NetWasm/assets/dnet-styles.css']").CountAsync() == 1);
        Assert.True(await page.Locator("link[href$='_content/Dnet.NetWasm/assets/dnet-styles.css'] + link[href$='_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css']").CountAsync() == 1);
        Assert.True(await page.Locator("link[href*='_content/Dnet.NetWasm.Themes/styles/theme/']").CountAsync() == 6);
        await page.Locator("#example-add").ClickAsync();
        await page.Locator("#example-add").ClickAsync();
        await Assertions.Expect(page.Locator("#example-count")).ToHaveTextAsync("2 orders");
        await Assertions.Expect(page.Locator(".dnet-badge-indicator")).ToHaveTextAsync("2");

        await Open("/greeting");
        await Assertions.Expect(page.Locator(".greeting h2")).ToHaveTextAsync("Hello, Dnet");
        for (var i = 0; i < 3; i++) await page.Locator("#example-wave").ClickAsync();
        await Assertions.Expect(page.Locator("#example-wave")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#example-wave")).ToContainTextAsync("Wave (3)");

        await Open("/overlays");
        await page.Locator("#example-dialog-open").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-dialog-title")).ToHaveTextAsync("Archive project");
        await page.Locator("#example-dialog-ok").ClickAsync();
        await Assertions.Expect(page.Locator("#example-dialog-result")).ToHaveTextAsync("Project archived");
        await page.Locator("#example-dialog-open").ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator("#example-dialog-result")).ToHaveTextAsync("Cancelled");
        await page.Locator("#example-toast").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-toast__title")).ToHaveTextAsync("Saved");
        await page.Locator("#example-help").HoverAsync();
        await Assertions.Expect(page.Locator(".dnet-tooltip")).ToHaveTextAsync("Projects stay archived for 30 days.");

        await Open("/forms");
        await page.Locator("#example-save").ClickAsync();
        await Assertions.Expect(page.Locator(".example-error").First).ToContainTextAsync("is required");
        await Assertions.Expect(page.Locator("#example-name")).ToHaveAttributeAsync("aria-invalid", "true");
        await Assertions.Expect(page.Locator("#example-saved")).ToHaveTextAsync("");
        await page.Locator("#example-name").FillAsync("Ada");
        await page.Locator("#example-name").PressAsync("Tab");
        await page.Locator("#example-email").FillAsync("ada@example.com");
        await page.Locator("#example-email").PressAsync("Tab");
        await page.Locator(".dnet-plain-select").ClickAsync();
        await page.Locator(".dnet-select-list-item", new() { HasTextString = "Engineering" }).ClickAsync();
        await page.Locator("#example-save").ClickAsync();
        await Assertions.Expect(page.Locator("#example-saved")).ToHaveTextAsync("Saved Ada <ada@example.com> in team 2");

        await Open("/grid");
        var names = page.Locator(".blg-center-cols-container [role=gridcell][aria-colindex='1']");
        await Assertions.Expect(names).ToHaveCountAsync(3);
        Assert.Equal(["Ada Byron", "Grace Hopper", "Alan Turing"], (await names.AllTextContentsAsync()).Select(t => t.Trim()).ToArray());

        await Open("/localization");
        await Assertions.Expect(page.Locator("#example-apply")).ToHaveTextAsync("Apply");
        await Assertions.Expect(page.Locator("#example-number")).ToHaveTextAsync("1,234.50");
        await page.Locator("#example-language").ClickAsync();
        await Assertions.Expect(page.Locator("#example-apply")).ToHaveTextAsync("Aplicar");
        await Assertions.Expect(page.Locator("#example-number")).ToHaveTextAsync("1.234,50");

        await Open("/themes");
        await page.Locator("#example-theme-dark").ClickAsync();
        Assert.Equal("dark", await page.EvaluateAsync<string>("document.documentElement.dataset.dnetTheme"));
        Assert.Equal(1, await page.Locator("[data-dnet-theme='liquid-glass'] #example-scoped").CountAsync());
        Assert.Equal("4px", await page.Locator("#example-square").EvaluateAsync<string>("e => getComputedStyle(e).borderTopLeftRadius"));
        await page.Locator("#example-theme-light").ClickAsync();

        await Open("/image-editor");
        await page.Locator("#example-edit").ClickAsync();
        var editor = page.Locator(".dnet-image-editor");
        await Assertions.Expect(editor.Locator(".dnet-image-editor-subtitle")).ToHaveTextAsync("160 × 100 px");
        await Assertions.Expect(editor.GetByRole(AriaRole.Button, new() { Name = "Rotate right", Exact = true })).ToBeEnabledAsync();
        Assert.Equal(1, await editor.Locator(".dnet-image-editor-toolbar .dnet-icon-rotate-right").CountAsync());
        Assert.Equal(0, await editor.Locator(".dnet-image-editor-toolbar .dnet-icon-flip-h").CountAsync());
        await editor.GetByRole(AriaRole.Button, new() { Name = "Rotate right", Exact = true }).ClickAsync();
        await Assertions.Expect(editor.Locator(".dnet-image-editor-subtitle")).ToHaveTextAsync("100 × 160 px");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Apply", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator("#example-edit-result")).ToHaveTextAsync(new Regex(@"^Edited image: \d+ bytes$"));

        await Open("/virtualize");
        var orders = page.Locator("#example-orders .example-order");
        await Assertions.Expect(orders.First).ToHaveTextAsync("Order 00001");
        // A few dozen of the 10,000 rows exist: the observer's root has ASP.NET Core's 50px margin on each side, so the viewport counts as
        // 420px, ceil(420 / 40) = 11 rows, plus 15 rows of overscan on each side.
        Assert.Equal(41, await orders.CountAsync());
        await page.Locator("#example-jump").ClickAsync();
        var target = page.Locator("#example-orders .example-order", new() { HasTextString = "Order 05001" });
        // The window moves first, then the browser scrolls the row into place.
        await Assertions.Expect(target).ToBeInViewportAsync();
        Assert.InRange(await orders.CountAsync(), 41, 60);
        // ScrollToItemAsync aligns the item with the top of the scroll container.
        var offset = await target.EvaluateAsync<double>("e => e.getBoundingClientRect().top - e.parentElement.closest('#example-orders').getBoundingClientRect().top");
        Assert.InRange(offset, -1, 1);

        await Collect();
        Assert.True(violations.Count == 0, string.Join("\n", violations));
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }
}
