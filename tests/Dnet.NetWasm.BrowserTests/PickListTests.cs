namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 5, /PickList and its controlled-input probe, compared step by step with Dnet.Blazor.</summary>
public sealed class PickListTests
{
    private static Task<string[]> Items(ILocator root) => root.Locator(".dnet-pick-list-item").EvaluateAllAsync<string[]>(
        "els => els.map(e => (e.classList.contains('dnet-pick-list-item-selected') ? '*' : '') + e.querySelector('.picklist-name').textContent.trim())");

    [Fact]
    public async Task Local_paged_and_localized_selections_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/PickList", lang: "en");
        var page = s.Page;
        var local = page.Locator("#picklist-local");
        var provider = page.Locator("#picklist-provider");
        var localized = page.Locator("#picklist-localized");
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 2 / 7");
        Assert.Equal(["*Alicante Thunder", "Bilbao Titans", "Burgos Bears", "*Cádiz Sharks"], await Items(local));
        await Assertions.Expect(provider.Locator(".dnet-pick-list-item")).ToHaveCountAsync(3);   // after the provider's delay
        await Assertions.Expect(provider.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 3 of 7");

        // Local: the selection follows the switches across pages; "Select page" adds the visible teams.
        await local.Locator(".dnet-pick-list-item .dnet-slide-toggle-layout").Nth(1).ClickAsync();
        await local.Locator(".dnet-paginator-navigation-next").ClickAsync();
        await Assertions.Expect(local.Locator(".dnet-paginator-page-input")).ToHaveAttributeAsync("aria-label", "Page 2");
        await local.Locator(".dnet-pick-list-actions button").First.ClickAsync();
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 6 / 7");
        await Assertions.Expect(page.Locator("#picklist-local-value")).ToHaveTextAsync(
            "6 teams selected Alicante Thunder, Bilbao Titans, Cádiz Sharks, Denia Waves, Ebro Wolves, Faro Eagles");

        // Search, no results, clear search (selection kept), clear selection.
        await local.Locator("input[role=searchbox]").ClickAsync();
        await page.Keyboard.TypeAsync("bu", new() { Delay = 40 });
        Assert.Equal(["Burgos Bears"], await Items(local));
        await page.Keyboard.TypeAsync("zzz", new() { Delay = 40 });
        await Assertions.Expect(local.Locator(".dnet-pick-list-status")).ToHaveTextAsync("No results");
        await Assertions.Expect(local.Locator(".dnet-pick-list-actions button").First).ToBeDisabledAsync();
        await local.Locator(".dnet-component-clear-button").WaitForAsync();   // shown after the field's typing pause
        await local.Locator(".dnet-form-field-plain-control-container .dnet-component-icon-wrapper").ClickAsync();
        await Assertions.Expect(local.Locator(".dnet-pick-list-item")).ToHaveCountAsync(4);
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 6 / 7");
        await local.Locator(".dnet-pick-list-actions button").Nth(1).ClickAsync();
        await Assertions.Expect(page.Locator("#picklist-local-value")).ToHaveTextAsync("0 teams selected No teams selected");

        // Provider: pages and searches through the server; clearing removes the archived team outside the results.
        await provider.Locator(".dnet-paginator-navigation-last").ClickAsync();
        await Assertions.Expect(provider.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("7 - 7 of 7");
        await provider.Locator("input[role=searchbox]").ClickAsync();
        await page.Keyboard.TypeAsync("e", new() { Delay = 40 });
        await Assertions.Expect(provider.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 3 of 5");
        Assert.Equal(["Alicante Thunder", "Burgos Bears", "Denia Waves"], await Items(provider));
        await provider.Locator(".dnet-pick-list-actions button").Nth(1).ClickAsync();
        await Assertions.Expect(page.Locator("#picklist-provider-note")).ToHaveTextAsync(
            "Selections remain available even when their teams are outside the current results.");

        // Localized: the fixed team stays selected when clearing; the instance strings label the controls.
        await Assertions.Expect(localized.Locator("input[role=searchbox]")).ToHaveAttributeAsync("aria-label", "Search teams");
        await Assertions.Expect(localized.Locator(".dnet-pick-list-item input").First).ToBeDisabledAsync();
        await localized.Locator(".dnet-pick-list-actions button").First.ClickAsync();
        await localized.Locator(".dnet-pick-list-actions button").Nth(1).ClickAsync();
        await Assertions.Expect(localized.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 1 / 7");
        await localized.Locator("input[role=searchbox]").ClickAsync();
        await page.Keyboard.TypeAsync("xyz", new() { Delay = 40 });
        await Assertions.Expect(localized.Locator(".dnet-pick-list-status")).ToHaveTextAsync("No matching teams");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Rejected_controlled_changes_return_to_the_parent_values()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/PickList/controlled-rejection", lang: "en");
        var page = s.Page;
        var rejected = page.Locator("#rejected-controlled-inputs");
        var accepted = page.Locator("#accepted-controlled-search");
        var uncontrolled = page.Locator("#uncontrolled-search");
        await Assertions.Expect(rejected.Locator(".dnet-pick-list-item")).ToHaveCountAsync(1);

        foreach (var root in new[] { rejected, accepted, uncontrolled })
            await root.Locator(".dnet-slide-toggle-layout").First.ClickAsync();
        await Assertions.Expect(rejected.Locator("input[type=checkbox]")).Not.ToBeCheckedAsync();
        await Assertions.Expect(accepted.Locator("input[type=checkbox]")).ToBeCheckedAsync();
        await Assertions.Expect(uncontrolled.Locator("input[type=checkbox]")).ToBeCheckedAsync();

        foreach (var root in new[] { rejected, accepted, uncontrolled })
        {
            await root.Locator("input[role=searchbox]").ClickAsync();
            await page.Keyboard.TypeAsync("Rej", new() { Delay = 40 });
        }

        await Assertions.Expect(rejected.Locator("input[role=searchbox]")).ToHaveValueAsync("");
        await Assertions.Expect(accepted.Locator("input[role=searchbox]")).ToHaveValueAsync("Rej");
        await Assertions.Expect(uncontrolled.Locator("input[role=searchbox]")).ToHaveValueAsync("Rej");
        await Assertions.Expect(page.Locator("#controlled-probe-state")).ToHaveTextAsync("Selected: 0; Search:");
        Assert.Empty(s.AppErrors);
    }
}
