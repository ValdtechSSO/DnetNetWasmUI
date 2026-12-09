using System.Globalization;
using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

public sealed class RushHourTests
{
    [Fact]
    public async Task Metro_expands_offline_diverts_passengers_and_conserves_the_city_population()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Buttons", lang: "en", width: 1440);
        var page = s.Page;
        Assert.Empty(page.Workers);
        await page.Locator(".dnet-aside nav").GetByText("Demos", new() { Exact = true }).First.ClickAsync();
        await page.Locator(".dnet-aside a[href='/RushHour']").First.ClickAsync();
        await Assertions.Expect(page.Locator("#rh-population")).ToHaveTextAsync("1,000");
        var worker = Assert.Single(page.Workers);
        await Assertions.Expect(page.Locator(".rh-mapfoot")).ToContainTextAsync("12 stations");
        await page.Context.SetOfflineAsync(true);
        await page.GetByRole(AriaRole.Button, new() { Name = "1M", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator("#rh-population")).ToHaveTextAsync("1,000,000");
        await Assertions.Expect(page.Locator(".rh-mapfoot")).ToContainTextAsync("18 stations");
        await page.GetByRole(AriaRole.Button, new() { Name = "1M/s", Exact = true }).ClickAsync();
        await page.Locator("#rh-incident").ClickAsync();
        await Assertions.Expect(page.Locator(".rh-incident")).ToContainTextAsync(new Regex(@"Diversions: [1-9]"));
        await page.Locator("#rh-follow").ClickAsync();
        var inspected = page.Locator("#rh-station");
        await Assertions.Expect(inspected).ToContainTextAsync("Ana · ");
        var firstStop = await inspected.InnerTextAsync();
        await Assertions.Expect(inspected).Not.ToHaveTextAsync(firstStop);
        await page.Locator("#rh-pause").ClickAsync();
        await Assertions.Expect(page.Locator("#rh-rate")).ToHaveTextAsync("0");

        var counts = page.Locator("#rh-grid [role=gridcell][aria-colindex='3']");
        await Assertions.Expect(counts).ToHaveCountAsync(18);
        var total = (await counts.AllTextContentsAsync()).Sum(text => int.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture));
        Assert.Equal(1_000_000, total);
        var central = page.Locator("#rh-grid [role=gridcell]").GetByText("Central", new() { Exact = true });
        await central.First.ClickAsync();
        await Assertions.Expect(inspected).ToHaveTextAsync("Central");
        await page.Locator("#rh-incident").ClickAsync();
        await Assertions.Expect(page.Locator("#rh-incident")).ToHaveTextAsync("Close Central");
        await page.Context.SetOfflineAsync(false);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Close += (_, _) => stopped.TrySetResult();
        await page.Locator(".dnet-aside a[href='/Buttons']").First.ClickAsync();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task The_engine_moves_to_the_main_thread_and_back()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/RushHour", lang: "en", width: 1440, readySelector: "#rh-population");
        var page = s.Page;
        await Assertions.Expect(page.Locator("#rh-population")).ToHaveTextAsync("1,000");
        await Assertions.Expect(page.Locator(".rh-card.main")).ToHaveCountAsync(0);

        // The same C# engine, loaded on the page: it keeps moving passengers and the page says where it runs.
        await page.Locator("#rh-engine-main").ClickAsync();
        await Assertions.Expect(page.Locator("#rh-engine-main")).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.Locator(".rh-card.main")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#rh-compute + small")).ToHaveTextAsync("on the main thread");
        await Assertions.Expect(page.Locator("#rh-rate")).Not.ToHaveTextAsync("0");

        await page.Locator("#rh-engine-worker").ClickAsync();
        await Assertions.Expect(page.Locator(".rh-card.main")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#rh-compute + small")).ToHaveTextAsync("in the worker");
        Assert.Empty(s.AppErrors);
    }
}
