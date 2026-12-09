using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>The AdminLayout dashboard of the showcase, as the Blazor sample's MainLayout behaves (observed in the running sample).</summary>
public sealed class AdminLayoutTests
{
    private const string Stored = "{\"currentUser\":null,\"rights\":null,\"isMinified\":false}";
    private const string StoredMinified = "{\"currentUser\":null,\"rights\":null,\"isMinified\":true}";

    private static ILocator Entry(IPage page, int index) => page.Locator(".dnet-aside nav > ul > li").Nth(index);

    private static ILocator EntryLink(IPage page, int index) => Entry(page, index).Locator("> .dnet-tree-cmp-link > a");

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_menu_navigates_minifies_and_remembers_the_minified_state(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", browserName: browser);
        var page = s.Page;
        var grid = page.Locator(".dnet-grid-container");
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  hidden-right-column desktop-layout");
        await Assertions.Expect(page.Locator(".dnet-aside nav > ul > li")).ToHaveCountAsync(38);
        await Assertions.Expect(Entry(page, 5).Locator(".width-child > li")).ToHaveCountAsync(3);
        await Assertions.Expect(EntryLink(page, 1)).ToHaveAttributeAsync("class", " active");
        await Assertions.Expect(EntryLink(page, 1)).ToHaveAttributeAsync("aria-current", "page");
        Assert.Equal(Stored, await page.EvaluateAsync<string>("localStorage.getItem('DnetBlazor')"));

        // A link routes in the app, keeps the preferences in the address and adds one history entry.
        var history = await page.EvaluateAsync<int>("history.length");
        await page.Locator(".dnet-left-column a[href='/Tabs']").First.ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Tabs\\?theme=light&lang=en$"));
        Assert.Equal(history + 1, await page.EvaluateAsync<int>("history.length"));
        await Assertions.Expect(page.Locator(".dnet-left-column a[href='/Tabs']").First).ToHaveAttributeAsync("class", " active");
        await Assertions.Expect(EntryLink(page, 1)).ToHaveAttributeAsync("class", "");

        // The BlGrid group opens inline; minifying keeps it open with the toggle closed, as Dnet.Blazor does.
        await EntryLink(page, 3).ClickAsync();
        await Assertions.Expect(Entry(page, 3).Locator("> .positioning-helper")).ToHaveClassAsync("positioning-helper open");
        await Assertions.Expect(Entry(page, 3).Locator(".width-child > li")).ToHaveCountAsync(10);
        await Assertions.Expect(EntryLink(page, 3).Locator("svg")).ToHaveClassAsync("bi bi-chevron-down");
        await page.ClickAsync(".desktop-minify-menu");
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  minified hidden-right-column desktop-layout");
        await Assertions.Expect(EntryLink(page, 3).Locator("svg")).ToHaveClassAsync("bi bi-chevron-right");
        await Assertions.Expect(EntryLink(page, 1).Locator(".dnet-menu-text")).ToHaveTextAsync("Bt");
        Assert.Equal(StoredMinified, await page.EvaluateAsync<string>("localStorage.getItem('DnetBlazor')"));
        Assert.Equal(60, await page.Locator(".dnet-left-column").EvaluateAsync<double>("e => Math.round(e.getBoundingClientRect().width)"));

        // The minified menu's flyout shows beside the hovered entry.
        await Entry(page, 4).HoverAsync();
        var flyout = Entry(page, 4).Locator("> .positioning-helper");
        await Assertions.Expect(flyout).ToBeVisibleAsync();
        await Assertions.Expect(flyout.Locator(".menu-item-parent")).ToHaveTextAsync("Theming");
        // Beside the entry's rectangle (the list's scrollbar narrows the entry in WebKit).
        var place = await Entry(page, 4).EvaluateAsync<string>("e => { const r = e.getBoundingClientRect(); return `top: ${r.top}px; left: ${r.left + r.width}px`; }");
        await Assertions.Expect(flyout).ToHaveAttributeAsync("style", place);

        // The state survives a reload.
        await page.ReloadAsync();
        await page.Locator("main.dnet-desktop-content > :not([data-dnet-host=spinner])").First.WaitForAsync();
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  minified hidden-right-column desktop-layout");
        await page.ClickAsync(".desktop-minify-menu");
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  hidden-right-column desktop-layout");
        Assert.Equal(Stored, await page.EvaluateAsync<string>("localStorage.getItem('DnetBlazor')"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Narrow_windows_open_the_navigation_from_the_header_and_a_link_closes_it()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", width: 500, height: 800);
        var page = s.Page;
        var grid = page.Locator(".dnet-grid-container");
        await Assertions.Expect(page.Locator(".dnet-aside")).Not.ToBeInViewportAsync();
        var open = page.Locator(".dnet-header .dnet-menu-button");
        await Assertions.Expect(open).ToHaveAttributeAsync("aria-label", "Open navigation menu");
        await open.ClickAsync();
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  responsive-menu hidden-right-column desktop-layout");
        await Assertions.Expect(page.Locator(".dnet-aside nav")).ToBeInViewportAsync();
        await page.ClickAsync(".dnet-aside .dnet-menu-button");
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  hidden-right-column desktop-layout");

        await open.ClickAsync();
        await EntryLink(page, 3).ClickAsync();
        await Assertions.Expect(Entry(page, 3).Locator("> .positioning-helper")).ToHaveClassAsync("positioning-helper open");
        await page.Locator(".dnet-left-column a[href='/Tree']").First.ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/Tree\\?theme=light&lang=en$"));
        await Assertions.Expect(grid).ToHaveAttributeAsync("class", "dnet-grid-container  hidden-right-column desktop-layout");
        await Assertions.Expect(Entry(page, 3).Locator("> .positioning-helper")).ToHaveClassAsync("positioning-helper");
        await Assertions.Expect(page.Locator("#tree-catalog")).ToBeVisibleAsync();
        Assert.Empty(s.AppErrors);
    }
}
