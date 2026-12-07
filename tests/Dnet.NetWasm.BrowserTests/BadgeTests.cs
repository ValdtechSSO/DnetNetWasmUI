namespace Dnet.NetWasm.BrowserTests;

public sealed class BadgeTests
{
    [Fact]
    public async Task Counter_description_hidden_and_overlap_follow_the_controls()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Badge");
        var messages = s.Page.Locator("#badge-messages");

        await Assertions.Expect(messages.Locator(".dnet-badge-indicator")).ToHaveTextAsync("5");
        await Assertions.Expect(messages.Locator(".dnet-badge-indicator")).ToHaveAttributeAsync("aria-hidden", "true");
        await s.Page.ClickAsync("#badge-increment");
        await Assertions.Expect(messages.Locator(".dnet-badge-indicator")).ToHaveTextAsync("6");
        await Assertions.Expect(messages.Locator(".dnet-badge-description")).ToContainTextAsync("6");

        // Zero is content, as in Dnet.Blazor (Convert.ToString(0) is "0"); the counter stops at zero.
        for (var i = 0; i < 7; i++) await s.Page.ClickAsync("#badge-decrement");
        await Assertions.Expect(messages.Locator(".dnet-badge-indicator")).ToHaveTextAsync("0");

        await s.Page.ClickAsync("#badge-increment");
        await s.Page.ClickAsync("label:has(#badge-hidden-toggle)");
        await Assertions.Expect(s.Page.Locator("#badge-controlled")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-badge-hidden"));
        await Assertions.Expect(s.Page.Locator("#badge-controlled .dnet-badge-indicator")).ToHaveCountAsync(0);

        var anchors = s.Page.Locator("#badge-positions .dnet-badge");
        await Assertions.Expect(anchors.First).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-badge-no-overlap"));
        await s.Page.ClickAsync("label:has(#badge-overlap-toggle)");
        await Assertions.Expect(anchors.First).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-badge-no-overlap"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Changing_language_updates_text_in_place_and_keeps_state()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Badge");
        await s.Page.ClickAsync("#badge-increment");
        var section = s.Page.Locator("#badge-content-state h2");
        var spanish = await section.TextContentAsync();
        var handle = await s.Page.Locator("#badge-messages").ElementHandleAsync();

        await HeaderPreferences.SelectAsync(s.Page, "language", "en");

        await Assertions.Expect(section).Not.ToHaveTextAsync(spanish!);
        await Assertions.Expect(s.Page.Locator("#badge-messages .dnet-badge-indicator")).ToHaveTextAsync("6");
        Assert.True(await s.Page.EvaluateAsync<bool>("e => e.isConnected", handle));
        Assert.Equal("en-US", await s.Page.EvaluateAsync<string>("document.documentElement.lang"));
    }

    [Fact]
    public async Task Logical_positions_follow_the_text_direction()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Badge");
        async Task<double> Offset(string dir) => await s.Page.Locator($"#badge-direction [dir={dir}] .dnet-badge").EvaluateAsync<double>(
            "b => b.querySelector('.dnet-badge-indicator').getBoundingClientRect().left - b.getBoundingClientRect().left");
        Assert.True(await Offset("ltr") > 0);
        Assert.True(await Offset("rtl") < 0);
    }
}
