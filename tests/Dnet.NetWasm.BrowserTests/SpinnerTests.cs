namespace Dnet.NetWasm.BrowserTests;

public sealed class SpinnerTests
{
    [Fact]
    public async Task One_operation_shows_the_spinner_until_it_completes()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Spinner", lang: "en");
        await Assertions.Expect(s.Page.Locator(".dnet-spinner")).ToHaveCountAsync(0);

        await s.Page.ClickAsync("#spinner-run");

        var spinner = s.Page.Locator(".dnet-spinner");
        await Assertions.Expect(spinner).ToBeVisibleAsync(new() { Timeout = 2_000 });
        await Assertions.Expect(spinner).ToHaveAttributeAsync("role", "status");
        await Assertions.Expect(spinner).ToHaveAttributeAsync("aria-label", "Loading…");
        await Assertions.Expect(s.Page.Locator(".dnet-spinner-mask")).ToBeVisibleAsync();
        Assert.True(await s.Page.Locator("#spinner-run").IsDisabledAsync());
        Assert.Equal("fixed", await spinner.EvaluateAsync<string>("e => getComputedStyle(e).position"));

        await Assertions.Expect(spinner).ToHaveCountAsync(0, new() { Timeout = 5_000 });
        await Assertions.Expect(s.Page.Locator("#spinner-status")).ToHaveTextAsync("Workspace saved · you're ready to continue");
        Assert.False(await s.Page.Locator("#spinner-run").IsDisabledAsync());
    }

    [Fact]
    public async Task Coordinated_requests_share_one_spinner()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Spinner", lang: "en");
        await s.Page.ClickAsync("#spinner-run-batch");
        await Assertions.Expect(s.Page.Locator(".dnet-spinner")).ToHaveCountAsync(1, new() { Timeout = 2_000 });
        await Assertions.Expect(s.Page.Locator("#spinner-batch-status")).ToContainTextAsync("1 of 3", new() { Timeout = 3_000 });
        await Assertions.Expect(s.Page.Locator(".dnet-spinner")).ToHaveCountAsync(1);
        await Assertions.Expect(s.Page.Locator(".dnet-spinner")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
        await Assertions.Expect(s.Page.Locator("#spinner-batch-status")).ToHaveTextAsync("Dashboard ready · all 3 requests completed");
    }

    [Fact]
    public async Task Leaving_the_page_mid_operation_releases_the_spinner()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Spinner");
        await s.Page.ClickAsync("#spinner-run-batch");
        await Assertions.Expect(s.Page.Locator(".dnet-spinner")).ToHaveCountAsync(1, new() { Timeout = 2_000 });
        await s.Page.ClickAsync("nav a[href='/Badge']");
        await Assertions.Expect(s.Page.Locator(".dnet-spinner")).ToHaveCountAsync(0);
        await s.Page.WaitForTimeoutAsync(2_600);
        Assert.Empty(s.AppErrors);
    }
}
