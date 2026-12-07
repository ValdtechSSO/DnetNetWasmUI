namespace Dnet.NetWasm.BrowserTests;

/// <summary>/DynamicStepper: the sliding step window, buttons and locking, compared step by step with Dnet.Blazor.</summary>
public sealed class DynamicStepperTests
{
    private static async Task<string[]> Visible(IPage page) =>
        (await page.Locator(".dnet-dstep-header.visible .dnet-dstep-text-label").AllTextContentsAsync()).Select(t => t.Trim()).ToArray();

    [Fact]
    public async Task The_step_window_slides_and_the_options_apply_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/DynamicStepper", lang: "en");
        var page = s.Page;
        // Five stages of 150px fit beside the dashboard's navigation column from a 1170px window, as in the Blazor sample.
        await page.SetViewportSizeAsync(1200, 1200);
        await page.ReloadAsync();
        var headers = page.Locator(".dnet-dstep-header");
        await Assertions.Expect(headers).ToHaveCountAsync(10);
        await Assertions.Expect(page.Locator(".dnet-horizontal-dstepper-header-container"))
            .ToHaveAttributeAsync("style", "grid-template-columns: repeat(5, minmax(150px, 1fr));");
        Assert.Equal(["Brief", "Research", "Scope", "Design", "Review"], await Visible(page));
        await Assertions.Expect(page.Locator(".dnet-horizontal-dstepper-controls button").First).ToBeDisabledAsync();

        // The last visible stage reveals the next one; Next at the edge slides again; the first visible slides back.
        await page.Locator(".dnet-dstep-header.visible").Last.ClickAsync();
        Assert.Equal(["Research", "Scope", "Design", "Review", "Build"], await Visible(page));
        await Assertions.Expect(page.Locator("#dynamic-stepper-value")).ToHaveTextAsync("Stage 5 of 10 · Review");
        await Assertions.Expect(page.Locator("progress")).ToHaveAttributeAsync("value", "5");
        await page.Locator(".dnet-horizontal-dstepper-controls button").Nth(1).ClickAsync();
        Assert.Equal(["Scope", "Design", "Review", "Build", "Test"], await Visible(page));
        await Assertions.Expect(page.Locator(".dnet-horizontal-dstepper-content h3")).ToHaveTextAsync("Bring the plan to life");
        await page.Locator(".dnet-dstep-header.visible").First.ClickAsync();
        Assert.Equal(["Research", "Scope", "Design", "Review", "Build"], await Visible(page));

        // Locking keeps the current stage; hiding the buttons removes them.
        await page.Locator("label:has(#dynamic-stepper-lock)").ClickAsync();
        await Assertions.Expect(page.Locator("#dynamic-stepper-options-value")).ToHaveTextAsync("Navigation is locked at the current stage.");
        await page.Locator(".dnet-dstep-header.visible").Last.ClickAsync();
        await Assertions.Expect(page.Locator("#dynamic-stepper-value")).ToHaveTextAsync("Stage 3 of 10 · Scope");
        await page.Locator("label:has(#dynamic-stepper-show-buttons)").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-horizontal-dstepper-controls")).ToHaveCountAsync(0);
        Assert.Empty(s.AppErrors);
    }
}
