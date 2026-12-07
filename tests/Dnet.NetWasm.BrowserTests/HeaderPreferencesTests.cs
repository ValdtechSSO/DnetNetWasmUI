using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>Port of Dnet.Blazor's HeaderPreferencesTests: the header's language and theme panels and the preferences in the address.</summary>
public sealed class HeaderPreferencesTests
{
    [Theory]
    [InlineData("light", 1440)]
    [InlineData("dark", 1440)]
    [InlineData("light", 390)]
    [InlineData("dark", 390)]
    public async Task Header_uses_circular_connected_panel_triggers_at_65_pixels_and_preserves_preferences(string theme, int width)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Localization", theme, "es", width: width, height: 1000);
        var page = s.Page;
        await Assertions.Expect(page.Locator("#demo-localization")).ToBeVisibleAsync();
        var language = HeaderPreferences.Control(page, "language");
        var themeControl = HeaderPreferences.Control(page, "theme");
        await Assertions.Expect(page.Locator(".dnet-header select")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator(".dnet-header [role=combobox]")).ToHaveCountAsync(0);
        await Assertions.Expect(language).ToHaveAttributeAsync("aria-label", "Idioma de los componentes");
        await Assertions.Expect(themeControl).ToHaveAttributeAsync("aria-label", "Tema de la aplicación");
        await Assertions.Expect(language).ToContainTextAsync("ES");
        await Assertions.Expect(themeControl).ToHaveAttributeAsync("title", theme == "dark" ? "Tema: Oscuro" : "Tema: Claro");
        foreach (var control in new[] { language, themeControl })
        {
            await Assertions.Expect(control).ToHaveCSSAsync("width", "44px");
            await Assertions.Expect(control).ToHaveCSSAsync("height", "44px");
            Assert.True(await control.EvaluateAsync<bool>("element => parseFloat(getComputedStyle(element).borderRadius) >= 22"));
        }
        await CheckHeaderBoundsAsync(page);

        await language.FocusAsync();
        await language.PressAsync("Enter");
        var panel = page.Locator("#header-language-panel");
        await Assertions.Expect(panel).ToBeVisibleAsync();
        await Assertions.Expect(panel).ToHaveAttributeAsync("role", "dialog");
        await Assertions.Expect(language).ToHaveAttributeAsync("aria-controls", "header-language-panel");
        await Assertions.Expect(panel.Locator("[data-preference-value='es']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(panel.Locator("[data-preference-value='en']")).ToHaveAttributeAsync("aria-pressed", "false");
        // Focus starts on the current choice and stays in the panel.
        await Assertions.Expect(panel.Locator("[data-preference-value='es']")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(panel).ToHaveCountAsync(0);
        await Assertions.Expect(language).ToContainTextAsync("ES");
        await Assertions.Expect(language).ToBeFocusedAsync();

        await HeaderPreferences.SelectAsync(page, "language", "en");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en-US");
        await Assertions.Expect(language).ToHaveAttributeAsync("aria-label", "Component language");
        await Assertions.Expect(themeControl).ToHaveAttributeAsync("aria-label", "Application theme");
        var expectedTheme = theme == "dark" ? "" : "dark";
        var expectedName = theme == "dark" ? "Light" : "Dark";
        await HeaderPreferences.SelectAsync(page, "theme", expectedTheme == "" ? "light" : expectedTheme);
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-dnet-theme", expectedTheme);
        await Assertions.Expect(language).ToContainTextAsync("EN");
        Assert.Equal(expectedTheme, await page.EvaluateAsync<string>("JSON.parse(localStorage.getItem('dnet.theme'))"));
        Assert.Equal("en-US", await page.EvaluateAsync<string>("JSON.parse(localStorage.getItem('dnet.language'))"));
        await CheckHeaderBoundsAsync(page);

        await themeControl.ClickAsync();
        var themePanel = page.Locator("#header-theme-panel");
        await Assertions.Expect(themePanel).ToBeVisibleAsync();
        foreach (var value in new[] { "light", "dark", "compact", "high-contrast", "modern", "liquid-glass", "liquid-glass-dark" })
        {
            var option = themePanel.Locator($"button[data-preference-value='{value}']");
            await Assertions.Expect(option).ToBeVisibleAsync();
            await Assertions.Expect(option).ToHaveAttributeAsync("aria-pressed", value == (expectedTheme == "" ? "light" : expectedTheme) ? "true" : "false");
        }
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(themePanel).ToHaveCountAsync(0);

        // Without the query, the stored preferences apply after a reload.
        await page.GotoAsync($"{s.BaseUrl}/Localization");
        await Assertions.Expect(page.Locator("#demo-localization")).ToBeVisibleAsync();
        await Assertions.Expect(language).ToContainTextAsync("EN");
        await Assertions.Expect(themeControl).ToHaveAttributeAsync("title", $"Theme: {expectedName}");
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-dnet-theme", expectedTheme);
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "en-US");
        await CheckHeaderBoundsAsync(page);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task A_first_visit_opens_in_liquid_glass_and_the_address_says_so()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Chips");
        var page = s.Page;
        await page.EvaluateAsync("localStorage.clear()");
        await page.GotoAsync($"{s.BaseUrl}/Buttons");
        await page.Locator("main.dnet-desktop-content > :not([data-dnet-host=spinner])").First.WaitForAsync();
        await Assertions.Expect(page.Locator("html")).ToHaveAttributeAsync("data-dnet-theme", "liquid-glass");
        await Assertions.Expect(HeaderPreferences.Control(page, "theme")).ToHaveAttributeAsync("title", "Tema: Cristal líquido");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Buttons\\?theme=liquid-glass&lang=es$"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Theme_and_language_travel_in_the_url_so_a_link_can_be_shared()
    {
        if (!ShowcaseServer.Enabled) return;
        // The person opening the link has other saved preferences.
        await using var s = await Showcase.OpenAsync("/Chips", "dark", "es");
        var page = s.Page;
        var html = page.Locator("html");

        // The link wins over them and the app opens as it was shared.
        await s.GotoAsync("/Buttons", "liquid-glass", "en");
        await Assertions.Expect(html).ToHaveAttributeAsync("data-dnet-theme", "liquid-glass");
        await Assertions.Expect(html).ToHaveAttributeAsync("lang", "en-US");
        await Assertions.Expect(HeaderPreferences.Control(page, "language")).ToContainTextAsync("EN");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Buttons\\?theme=liquid-glass&lang=en$"));

        // Links inside the app keep them, without adding history entries.
        var historyLength = await page.EvaluateAsync<int>("history.length");
        await page.Locator(".dnet-left-column a[href='/Tabs']").First.ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Tabs\\?theme=liquid-glass&lang=en$"));
        Assert.Equal(historyLength + 1, await page.EvaluateAsync<int>("history.length"));

        // Changes made in the header are written into the address.
        await HeaderPreferences.SelectAsync(page, "theme", "light");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Tabs\\?theme=light&lang=en$"));
        await HeaderPreferences.SelectAsync(page, "language", "es");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Tabs\\?theme=light&lang=es$"));
        Assert.Equal(historyLength + 1, await page.EvaluateAsync<int>("history.length"));

        // Going back shows the current preferences in the earlier address.
        await page.GoBackAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Buttons\\?theme=light&lang=es$"));
        await Assertions.Expect(html).ToHaveAttributeAsync("data-dnet-theme", "");

        // An address without them gets them.
        await page.GotoAsync($"{s.BaseUrl}/Chips");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Chips\\?theme=light&lang=es$"));
        Assert.Empty(s.AppErrors);
    }

    private static async Task CheckHeaderBoundsAsync(IPage page)
    {
        var issues = await page.EvaluateAsync<string[]>(
            """
            () => {
                const issues = [];
                const header = document.querySelector('.dnet-header').getBoundingClientRect();
                if (Math.abs(header.height - 65) > 1) issues.push(`Header is ${header.height}px tall`);
                if (document.documentElement.scrollWidth > innerWidth + 1) issues.push('Document overflows horizontally');
                const controls = ['language', 'theme'].map(name => {
                    const element = document.querySelector(`#dnet-${name}-selector > button`);
                    const bounds = element.getBoundingClientRect();
                    if (bounds.top < header.top - 1 || bounds.bottom > header.bottom + 1)
                        issues.push(`${name} field lies outside the header vertically`);
                    if (bounds.left < -1 || bounds.right > innerWidth + 1)
                        issues.push(`${name} field lies outside the viewport`);
                    if (element.scrollWidth > element.clientWidth + 1) issues.push(`${name} field overflows horizontally`);
                    return bounds;
                });
                if (controls[0].right > controls[1].left + 1) issues.push('Preference fields overlap');
                return issues;
            }
            """);
        Assert.True(issues.Length == 0, string.Join("; ", issues));
    }
}
