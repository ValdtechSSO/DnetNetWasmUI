namespace Dnet.NetWasm.BrowserTests;

public sealed class SkeletonTests
{
    [Fact]
    public async Task Covered_content_stays_mounted_inert_and_keeps_what_the_user_typed()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Skeleton");
        var wrapped = s.Page.Locator("#skeleton-wrapped");

        await Assertions.Expect(wrapped).ToHaveAttributeAsync("aria-busy", "true");
        await Assertions.Expect(wrapped.Locator(".dnet-skeleton-content")).ToHaveAttributeAsync("inert", "");
        // inert: the covered input cannot take focus while loading.
        Assert.False(await s.Page.Locator("#skeleton-state-input").EvaluateAsync<bool>("e => { e.focus(); return document.activeElement === e; }"));

        await s.Page.ClickAsync("#skeleton-loading-toggle");
        await Assertions.Expect(wrapped).ToHaveAttributeAsync("data-visible", "false");
        await s.Page.FillAsync("#skeleton-state-input", "Una idea nueva");
        await s.Page.ClickAsync("#skeleton-content-action");
        await Assertions.Expect(s.Page.Locator("#skeleton-action-count")).ToContainTextAsync("1");

        await s.Page.ClickAsync("#skeleton-loading-toggle");
        await s.Page.ClickAsync("#skeleton-loading-toggle");
        await Assertions.Expect(s.Page.Locator("#skeleton-state-input")).ToHaveValueAsync("Una idea nueva");
        await Assertions.Expect(s.Page.Locator("#skeleton-action-count")).ToContainTextAsync("1");
    }

    [Fact]
    public async Task Sizes_circle_and_static_placeholders()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Skeleton");
        var circle = await s.Page.Locator("#skeleton-circle").BoundingBoxAsync();
        Assert.InRange(circle!.Height, 63.5, 64.5);
        Assert.InRange(circle.Width, 63.5, 64.5);   // a circle ignores Width
        var line = await s.Page.Locator("#skeleton-placeholder").BoundingBoxAsync();
        Assert.InRange(line!.Height, 11.5, 12.5);
        await Assertions.Expect(s.Page.Locator("#skeleton-static")).ToHaveAttributeAsync("data-animate", "false");
        await Assertions.Expect(s.Page.Locator("#skeleton-circle")).ToHaveAttributeAsync("aria-hidden", "true");
    }
}
