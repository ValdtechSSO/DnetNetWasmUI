namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// The Demos pages' "What makes it special" panel: the library's floating panel against the right edge, without a backdrop, so
/// the demo keeps running beside it. It opens from the header, explains the demo and closes with its button or Escape.
/// </summary>
public sealed class DemoInsightsTests
{
    public static TheoryData<string, string> Demos() => new()
    {
        { "/AirTraffic", "Global Air Traffic Control" },
        { "/Desktop", "Liquid Glass Desktop" },
        { "/TradingDesk", "Live Trading Desk" },
        { "/RushHour", "Rush Hour City" },
        { "/MillionRowsExample", "1,000,000 Rows × 20 Columns" },
        { "/Live120FpsExample", "Live 120 FPS" },
    };

    [Theory]
    [MemberData(nameof(Demos))]
    public async Task The_panel_explains_the_demo_and_closes(string route, string title)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync(route, lang: "en", width: 1440);
        var page = s.Page;
        var trigger = page.Locator("#demo-insight-open");
        await Assertions.Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");

        await trigger.ClickAsync();
        var panel = page.Locator("#demo-insight-panel");
        await Assertions.Expect(panel).ToBeVisibleAsync();
        await Assertions.Expect(trigger).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(page.Locator("#demo-insight-title")).ToHaveTextAsync(title);
        await Assertions.Expect(panel.Locator(".demo-insight-highlight")).ToHaveCountAsync(4);
        await Assertions.Expect(panel.Locator(".demo-insight-watch li")).ToHaveCountAsync(3);
        // No backdrop: the demo stays usable while the panel is open.
        await Assertions.Expect(page.Locator(".cdk-overlay-backdrop")).ToHaveCountAsync(0);

        await panel.Locator(".demo-insight-close").ClickAsync();
        await Assertions.Expect(panel).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");

        await trigger.ClickAsync();
        await Assertions.Expect(panel).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(panel).ToHaveCountAsync(0);
        Assert.Empty(s.AppErrors);
    }
}
