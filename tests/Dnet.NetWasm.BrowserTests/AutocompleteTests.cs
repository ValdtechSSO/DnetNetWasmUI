namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 5, autocomplete on /Autocomplete (the sample's 217 contacts).</summary>
public sealed class AutocompleteTests
{
    private static ILocator Suggestions(IPage page) => page.Locator(".cdk-overlay-pane[role=listbox] .dnet-autocomplete-list-item");

    // The rows the virtualized list's after spacer stands for: its height over a rendered row's.
    private static Task<int> ReservedRows(IPage page) => page.Locator(".cdk-overlay-pane[role=listbox] .dnet-autocomplete-list-items").EvaluateAsync<int>(
        "e => { const s = e.querySelector('dnet-virtualize').lastElementChild; return Math.round(s.getBoundingClientRect().height / e.querySelector('.dnet-autocomplete-list-item').getBoundingClientRect().height); }");

    [Fact]
    public async Task Typing_narrows_and_orders_suggestions_and_a_choice_is_shared_by_bound_fields()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Autocomplete", lang: "en");
        var page = s.Page;
        await Assertions.Expect(page.Locator(".autocomplete-count")).ToHaveTextAsync("217 sample contacts");
        var input = page.Locator("#autocomplete-basic-input");
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-label", "Contact name, quick search");

        await input.ClickAsync();
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(page.Locator(".dnet-autocomplete-list-header-text")).ToHaveTextAsync("Find a contact");
        // Virtualized as in Dnet.Blazor: the running sample renders the same 14 of the 217 contacts, the rest is the after spacer.
        await Assertions.Expect(Suggestions(page)).ToHaveCountAsync(14);
        Assert.Equal(217 - 14, await ReservedRows(page));
        await Assertions.Expect(Suggestions(page).Nth(1)).ToHaveTextAsync("Rosella Hawkins");   // unsorted until typing

        await page.Keyboard.TypeAsync("an", new() { Delay = 40 });
        await Assertions.Expect(Suggestions(page).First).ToHaveTextAsync("Ana Cruz");
        await Assertions.Expect(Suggestions(page)).ToHaveCountAsync(14);
        Assert.Equal(74 - 14, await ReservedRows(page));   // 74 matches, as in the sample
        var first = await Suggestions(page).EvaluateAllAsync<string[]>("els => els.slice(0, 6).map(e => e.textContent.trim())");
        Assert.Equal(["Ana Cruz", "Anderson Morse", "Andrews Frank", "Anna Forbes", "Adrian Mcdowell", "Alexander Cummings"], first);

        await Suggestions(page).Nth(3).ClickAsync();
        await Assertions.Expect(page.Locator(".cdk-overlay-pane")).ToHaveCountAsync(0);
        await Assertions.Expect(input).ToHaveValueAsync("Anna Forbes");
        await Assertions.Expect(input).ToHaveClassAsync("mat-input-element modified valid");
        await Assertions.Expect(page.Locator("#autocomplete-basic-value")).ToHaveTextAsync("Anna Forbes");
        await Assertions.Expect(page.Locator("#autocomplete-rich-value")).ToHaveTextAsync("Anna Forbes");   // same value
        await Assertions.Expect(page.Locator("#autocomplete-rich-input")).ToHaveValueAsync("Anna Forbes");
        await Assertions.Expect(page.Locator("#autocomplete-decorated-value")).ToHaveTextAsync("Nothing entered yet");

        // The field's clear button empties the shared value and shows the required error.
        await page.Locator("#autocomplete-basic .dnet-form-field-plain-control-container .dnet-component-icon-wrapper").ClickAsync();
        await Assertions.Expect(input).ToHaveValueAsync("");
        await Assertions.Expect(page.Locator("#autocomplete-basic .dnet-error .validation-message")).ToHaveTextAsync("Enter a contact name.");
        await Assertions.Expect(page.Locator("#autocomplete-basic-value")).ToHaveTextAsync("Nothing entered yet");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Panel_search_templates_and_tab_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Autocomplete", lang: "en");
        var page = s.Page;
        var input = page.Locator("#autocomplete-decorated-input");
        await input.ClickAsync();
        var firstOption = Suggestions(page).First;
        await Assertions.Expect(firstOption.Locator(".dnet-autocomplete-list-item-prefix .autocomplete-avatar")).ToHaveTextAsync("SC");
        await Assertions.Expect(firstOption.Locator(".dnet-autocomplete-list-item-sufix .autocomplete-eye-color")).ToHaveAttributeAsync("style", "background-color:green");

        // Text typed in the panel's own search field becomes the autocomplete's text.
        var search = page.Locator(".dnet-autocomplete-list-form input");
        await Assertions.Expect(search).ToHaveAttributeAsync("aria-label", "Search");
        await search.PressSequentiallyAsync("baker", new() { Delay = 30 });
        await Assertions.Expect(input).ToHaveValueAsync("baker");
        await Assertions.Expect(Suggestions(page).First).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^\\s*BB\\s*Baker Bryan"));

        await page.Locator(".dnet-autocomplete-list-header .dnet-dialog-icon-wrapper").ClickAsync();
        await Assertions.Expect(page.Locator(".cdk-overlay-pane")).ToHaveCountAsync(0);

        // Tab closes the field's panel; the next autocomplete gets the focus and opens its own (as in Dnet.Blazor).
        await page.Locator("#autocomplete-rich-input").ClickAsync();
        await Assertions.Expect(page.Locator("#autocomplete-rich-input")).ToHaveAttributeAsync("aria-expanded", "true");
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(page.Locator("#autocomplete-rich-input")).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(page.Locator("#autocomplete-decorated-input")).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator("#autocomplete-decorated-input")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(page.Locator(".cdk-overlay-pane")).ToHaveCountAsync(1);
        Assert.Empty(s.AppErrors);
    }
}
