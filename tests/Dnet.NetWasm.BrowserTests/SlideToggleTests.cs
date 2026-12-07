namespace Dnet.NetWasm.BrowserTests;

public sealed class SlideToggleTests
{
    [Fact]
    public async Task Label_click_and_space_toggle_and_disabled_switches_do_not()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/SlideToggle", lang: "en");
        var state = s.Page.Locator("#toggle-preferences-state");
        var initial = await state.TextContentAsync();

        await s.Page.ClickAsync("label:has(#toggle-notifications) .dnet-slide-toggle-label");
        Assert.True(await s.Page.Locator("#toggle-notifications").IsCheckedAsync());
        await Assertions.Expect(s.Page.Locator("#toggle-notifications")).ToHaveAttributeAsync("aria-checked", "true");
        await Assertions.Expect(state).Not.ToHaveTextAsync(initial!);

        await s.Page.FocusAsync("#toggle-notifications");
        await s.Page.Keyboard.PressAsync("Space");
        Assert.False(await s.Page.Locator("#toggle-notifications").IsCheckedAsync());
        await Assertions.Expect(state).ToHaveTextAsync(initial!);

        Assert.True(await s.Page.Locator("#toggle-disabled").IsDisabledAsync());
        await s.Page.Locator("label:has(#toggle-disabled)").ClickAsync(new() { Force = true });
        Assert.True(await s.Page.Locator("#toggle-disabled").IsCheckedAsync());
        Assert.Equal("switch", await s.Page.Locator("#toggle-notifications").GetAttributeAsync("role"));
    }
}
