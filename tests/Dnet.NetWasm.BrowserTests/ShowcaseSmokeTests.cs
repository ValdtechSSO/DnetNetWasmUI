namespace Dnet.NetWasm.BrowserTests;

/// <summary>Every ported route loads from the AOT publish, in every browser, without errors or missing assets.</summary>
public sealed class ShowcaseSmokeTests
{
    public static TheoryData<string, string> Routes()
    {
        var data = new TheoryData<string, string>();
        // DNET_NETWASM_SMOKE_BROWSERS narrows the list where a browser cannot start (for example Firefox
        // inside a macOS sandbox); CI runs all three.
        var browsers = (Environment.GetEnvironmentVariable("DNET_NETWASM_SMOKE_BROWSERS") ?? "chromium,firefox,webkit")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var browser in browsers)
        foreach (var route in new[] { "/Buttons", "/Badge", "/Skeleton", "/Spinner", "/SlideToggle", "/Chips", "/Spoiler", "/Timeline",
            "/Expansion", "/Tabs", "/PillTabs", "/Checkbox", "/RadioButton", "/Slider",
            "/Dialog", "/Toast", "/Tooltip", "/ConnectedPanel", "/FloatingPanel", "/InputText", "/Select", "/Autocomplete", "/FormValidation", "/List", "/DoubleList", "/PickList", "/PickList/selection-filter", "/List/fixed-height", "/Stepper", "/DatePicker", "/TimePicker", "/DynamicStepper", "/Forms", "/Tree", "/ImageEditor", "/Localization", "/theming", "/BlGrid", "/FilteringExample", "/RowSelectionExample", "/MultipleRowSelectionExample", "/AdvancedFilteringExample", "/GroupingExample", "/CellTemplatesExample", "/SortingExample", "/TotalsAndDetailExample", "/MillionRowsExample", "/Live120FpsExample", "/TradingDesk", "/RushHour", "/Desktop", "/AirTraffic" })
            data.Add(browser, route);
        return data;
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Route_loads_without_errors(string browser, string route)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync(route, browserName: browser);

        if (route == "/RushHour")
            await Assertions.Expect(s.Page.Locator("#rh-population")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^1\D?000$"));

        // Each page's title: an h1, or the Blazor sample's .dnet-app-comp-name heading (Badge).
        await Assertions.Expect(s.Page.Locator("main h1, main .dnet-app-comp-name").First).ToBeVisibleAsync();
        Assert.Equal("true", await s.Page.EvaluateAsync<string>("document.documentElement.dataset.showcaseReady"));
        // No Blazor anywhere: the page runs on the NetWasm module only.
        Assert.False(await s.Page.EvaluateAsync<bool>("typeof window.Blazor !== 'undefined'"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Deep_link_reload_and_client_navigation_work()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Skeleton");
        await s.Page.ReloadAsync();
        await s.Page.WaitForFunctionAsync("document.documentElement.dataset.showcaseReady === 'true'");
        await Assertions.Expect(s.Page.Locator("#skeleton-loading-toggle")).ToBeVisibleAsync();

        await s.Page.ClickAsync("nav a[href='/Badge']");
        await Assertions.Expect(s.Page.Locator(".badge-page")).ToBeVisibleAsync();
        Assert.EndsWith("/Badge", new Uri(s.Page.Url).AbsolutePath);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Repeated_route_changes_do_not_leave_nodes_behind()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons");
        async Task<int> Nodes() => await s.Page.EvaluateAsync<int>("document.querySelectorAll('*').length");

        await s.Page.ClickAsync("nav a[href='/Badge']");
        await s.Page.ClickAsync("nav a[href='/Buttons']");
        await Assertions.Expect(s.Page.Locator("#button-showcase")).ToBeVisibleAsync();
        var baseline = await Nodes();
        for (var i = 0; i < 50; i++)
        {
            await s.Page.ClickAsync("nav a[href='/Badge']");
            await Assertions.Expect(s.Page.Locator(".badge-page")).ToBeVisibleAsync();
            await s.Page.ClickAsync("nav a[href='/Buttons']");
            await Assertions.Expect(s.Page.Locator("#button-showcase")).ToBeVisibleAsync();
        }

        Assert.Equal(baseline, await Nodes());
        Assert.Empty(s.AppErrors);
    }
}
