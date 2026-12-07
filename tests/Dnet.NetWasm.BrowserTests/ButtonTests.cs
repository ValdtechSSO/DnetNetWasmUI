namespace Dnet.NetWasm.BrowserTests;

public sealed class ButtonTests
{
    private static readonly (string Size, double Height)[] Sizes = [("small", 32), ("medium", 40), ("large", 56)];

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    [InlineData("liquid-glass")]
    public async Task Sizes_keep_their_heights_and_variants_differ(string theme)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", theme);

        foreach (var (size, height) in Sizes)
        foreach (var shape in new[] { "round", "soft", "square" })
        {
            var box = await s.Page.Locator($"#button-{size}-{shape}").BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.InRange(box!.Height, height - 0.5, height + 0.5);
        }

        var filled = await Background(s.Page, "#button-variant-filled");
        var outlined = await Background(s.Page, "#button-variant-outlined");
        Assert.NotEqual(filled, outlined);
    }

    [Fact]
    public async Task Hover_changes_the_filled_background()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons");
        var before = await Background(s.Page, "#button-click-demo");
        await s.Page.HoverAsync("#button-click-demo");
        await s.Page.WaitForTimeoutAsync(300);
        Assert.NotEqual(before, await Background(s.Page, "#button-click-demo"));
    }

    [Fact]
    public async Task Clicks_count_once_and_the_disabled_button_ignores_them()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons");

        await s.Page.ClickAsync("#button-click-demo");
        await s.Page.ClickAsync("#button-variant-filled");
        await s.Page.Keyboard.PressAsync("Enter");   // focus stays on the last clicked button
        await Assertions.Expect(s.Page.Locator("#button-click-count")).ToHaveTextAsync("3");

        await s.Page.Locator("#button-disabled-demo").ClickAsync(new() { Force = true });
        await Assertions.Expect(s.Page.Locator("#button-click-count")).ToHaveTextAsync("3");
        Assert.True(await s.Page.Locator("#button-disabled-demo").IsDisabledAsync());
    }

    [Fact]
    public async Task The_disable_switch_disables_every_gallery_button()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons");
        Assert.False(await s.Page.Locator("#button-large-square").IsDisabledAsync());

        await s.Page.ClickAsync("label:has(#button-disable-toggle)");

        Assert.True(await s.Page.Locator("#button-disable-toggle").IsCheckedAsync());
        foreach (var (size, _) in Sizes)
            Assert.True(await s.Page.Locator($"#button-{size}-round-text").IsDisabledAsync());
    }

    internal static Task<string> Background(IPage page, string selector) =>
        page.Locator(selector).EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");
}
