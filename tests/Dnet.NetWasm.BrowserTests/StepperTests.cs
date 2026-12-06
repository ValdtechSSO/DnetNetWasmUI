namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 6, /Stepper: free horizontal and linear vertical steppers, compared step by step with Dnet.Blazor.</summary>
public sealed class StepperTests
{
    [Fact]
    public async Task Free_and_linear_navigation_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Stepper", lang: "en");
        var page = s.Page;
        var horizontal = page.Locator("#stepper-horizontal");
        await Assertions.Expect(horizontal.Locator(".dnet-step-header")).ToHaveCountAsync(4);
        await Assertions.Expect(horizontal.Locator(".dnet-stepper-horizontal-line")).ToHaveCountAsync(3);
        await Assertions.Expect(horizontal.Locator(".dnet-horizontal-stepper-content .stepper-kicker")).ToHaveTextAsync("Project brief · Details");

        // Free navigation: any header, and the page's buttons through GoToStep.
        await horizontal.Locator(".dnet-step-header").Nth(2).ClickAsync();
        await Assertions.Expect(horizontal.Locator(".dnet-step-header").Nth(2)).ToHaveClassAsync("dnet-step-header dnet-horizontal-stepper-header dnet-step-selected");
        await Assertions.Expect(page.Locator("#stepper-horizontal-value")).ToHaveTextAsync("Stage 3 of 4 · Review");
        await page.ClickAsync("#stepper-horizontal-next");
        await Assertions.Expect(page.Locator("#stepper-horizontal-next")).ToBeDisabledAsync();
        await Assertions.Expect(horizontal.Locator(".dnet-horizontal-stepper-content h3")).ToHaveTextAsync("Share the plan");

        // Linear: blocked until the current stage is complete, no skipping, back always allowed.
        var linear = page.Locator("#stepper-linear");
        await linear.Locator(".dnet-step-header").Nth(1).ClickAsync();
        await Assertions.Expect(linear.Locator(".dnet-step-header").First).ToHaveClassAsync("dnet-step-header dnet-vertical-stepper-header dnet-step-selected");
        await Assertions.Expect(page.Locator("#stepper-linear-next")).ToBeDisabledAsync();
        await page.Locator("label:has(#stepper-complete-1)").ClickAsync();
        await Assertions.Expect(page.Locator("#stepper-linear-value")).ToHaveTextAsync("1 of 4 stages complete · Current: Details");
        await page.ClickAsync("#stepper-linear-next");
        await Assertions.Expect(linear.Locator(".dnet-vertical-content")).ToContainTextAsync("Confirm an owner");
        await linear.Locator(".dnet-step-header").Nth(3).ClickAsync();
        await Assertions.Expect(linear.Locator(".dnet-step-header").Nth(1)).ToHaveClassAsync("dnet-step-header dnet-vertical-stepper-header dnet-step-selected");
        await linear.Locator(".dnet-step-header").Nth(0).ClickAsync();
        await Assertions.Expect(page.Locator("#stepper-linear-back")).ToBeDisabledAsync();
        await Assertions.Expect(linear.Locator(".dnet-step").Nth(3).Locator(".dnet-vertical-content-container")).ToHaveClassAsync("dnet-vertical-content-container");
        Assert.Empty(s.AppErrors);
    }
}
