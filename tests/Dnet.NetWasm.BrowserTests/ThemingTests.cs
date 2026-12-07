namespace Dnet.NetWasm.BrowserTests;

/// <summary>/theming: the theme studio and DnetThemeScope, compared step by step with Dnet.Blazor.</summary>
public sealed class ThemingTests
{
    [Fact]
    public async Task The_studio_reads_and_overrides_the_document_theme_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/theming", lang: "en");
        var page = s.Page;
        await Assertions.Expect(page.Locator("#theme-studio")).ToHaveAttributeAsync("data-settings-ready", "true");
        var css = page.Locator("#theme-css-output");
        await Assertions.Expect(css).ToContainTextAsync(":root {");
        await Assertions.Expect(page.Locator("#theme-select .dnet-plain-select-value")).ToHaveTextAsync("Light");

        // The studio's select changes the document's theme and the header follows.
        await page.Locator("#theme-select .dnet-plain-select").ClickAsync();
        await page.Locator(".cdk-overlay-pane .dnet-select-list-item").Nth(1).ClickAsync();
        Assert.Equal("dark", await page.EvaluateAsync<string>("document.documentElement.dataset.dnetTheme"));
        await Assertions.Expect(css).ToContainTextAsync("[data-dnet-theme=\"dark\"] {");
        await Assertions.Expect(page.Locator("#dnet-theme-selector .header-theme-icon")).ToHaveAttributeAsync("data-theme-icon", "dark");
        await Assertions.Expect(HeaderPreferences.Control(page, "theme")).ToHaveAttributeAsync("title", "Theme: Dark");

        // Colour, density and shape override custom properties on <html>; reset removes them.
        await page.Locator(".theme-color-preset").Nth(2).ClickAsync();
        await page.Locator("#theme-density").FillAsync("6");
        await page.ClickAsync("#theme-radius-square");
        await Assertions.Expect(css).ToContainTextAsync("--dnet-sys-primary: #0d9488;");
        await Assertions.Expect(css).ToContainTextAsync("--dnet-sys-space-unit: 6px;");
        await Assertions.Expect(css).ToContainTextAsync("--dnet-btn-radius: 0px;");
        Assert.Equal("--dnet-sys-primary: #0d9488; --dnet-sys-space-unit: 6px; --dnet-btn-radius: 0px;",
            await page.EvaluateAsync<string>("document.documentElement.getAttribute('style')"));
        await Assertions.Expect(page.Locator("#theme-copy")).ToHaveAttributeAsync("style", new System.Text.RegularExpressions.Regex("--dnet-btn-foreground:#000000"));
        await page.ClickAsync("#theme-reset");
        await Assertions.Expect(page.Locator("#theme-copy-status")).ToHaveTextAsync("Theme defaults restored.");
        await Assertions.Expect(css).ToContainTextAsync("--dnet-btn-radius: 9999px;");
        Assert.Equal("", await page.EvaluateAsync<string>("document.documentElement.getAttribute('style') ?? ''"));

        // The header's theme selector reaches the studio; the nested scope stays dark.
        await HeaderPreferences.SelectAsync(page, "theme", "modern");
        await Assertions.Expect(page.Locator("#theme-select")).ToHaveAttributeAsync("data-theme-value", "modern");
        await Assertions.Expect(page.Locator("#theme-select .dnet-plain-select-value")).ToHaveTextAsync("Modern");
        await Assertions.Expect(page.Locator(".theme-dark-example")).ToHaveAttributeAsync("data-dnet-theme", "dark");

        await page.ClickAsync("#theme-preview-primary");
        await Assertions.Expect(page.Locator(".theme-preview-status")).ToHaveTextAsync("Preview saved.");
        await page.ClickAsync("#theme-preview-secondary");
        await Assertions.Expect(page.Locator(".theme-preview-status")).ToHaveTextAsync("");
        Assert.Empty(s.AppErrors);
    }
}
