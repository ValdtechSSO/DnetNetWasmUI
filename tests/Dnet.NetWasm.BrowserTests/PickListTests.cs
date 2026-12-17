using System.Text.RegularExpressions;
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

    // ADR-0025, ADR-0027: the PickList takes DnetAngular's look in every theme, from a stylesheet of the port's own next to
    // Dnet.Blazor's bundle.
    [Theory]
    [InlineData("chromium", "light")]
    [InlineData("chromium", "dark")]
    [InlineData("chromium", "liquid-glass")]
    [InlineData("chromium", "liquid-glass-dark")]
    [InlineData("chromium", "modern")]
    [InlineData("chromium", "compact")]
    [InlineData("chromium", "high-contrast")]
    [InlineData("webkit", "light")]
    [InlineData("webkit", "liquid-glass-dark")]
    [InlineData("webkit", "modern")]
    public async Task The_pick_list_has_icon_actions_an_outlined_search_and_a_one_line_footer_in_every_theme(string browser, string theme)
    {
        if (!ShowcaseServer.Enabled) return;
        const string look = @"() => {
            const list = document.querySelector('#picklist-local .dnet-pick-list');
            const box = selector => list.querySelector(selector).getBoundingClientRect();
            const style = (selector, property, pseudo) => getComputedStyle(list.querySelector(selector), pseudo)[property];
            const actions = [...list.querySelectorAll('.dnet-pick-list-actions > .dnet-button')].map(button => button.getBoundingClientRect());
            const counter = box('.dnet-pick-list-counter'), range = box('.dnet-paginator-range-label'), controls = box('.control-container');
            const icon = getComputedStyle(list.querySelector('.dnet-pick-list-actions .dnet-button-wrapper'), '::before');
            return JSON.stringify({
                actions: actions.map(action => Math.round(action.width) + 'x' + Math.round(action.height)).join(' '),
                icon: icon.content !== 'none' ? icon.width : 'none',
                toolbarOneLine: Math.abs((counter.top + counter.bottom) / 2 - (actions[0].top + actions[0].bottom) / 2) <= 2,
                searchOutlined: style('.dnet-pick-list-search .dnet-form-field-plain-control-container', 'borderTopColor')
                    !== style('.dnet-pick-list-search .dnet-form-field-plain-control-container', 'backgroundColor'),
                footerOneLine: Math.abs((range.top + range.bottom) / 2 - (controls.top + controls.bottom) / 2) <= 2 && range.left < controls.left,
                controlsPill: style('.control-container', 'borderTopLeftRadius') !== '0px',
                inside: [...list.querySelectorAll('.dnet-pick-list-item, .dnet-pick-list-footer, .dnet-pick-list-toolbar, .dnet-pick-list-search')]
                    .every(part => part.getBoundingClientRect().left >= list.getBoundingClientRect().left - 0.5
                        && part.getBoundingClientRect().right <= list.getBoundingClientRect().right + 0.5),
            });
        }";
        await using var s = await Showcase.OpenAsync("/PickList", theme: theme, lang: "en", browserName: browser);
        var page = s.Page;
        var local = page.Locator("#picklist-local");
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 2 / 7");
        await Assertions.Expect(page.Locator("link[href$='_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css']")).ToHaveCountAsync(1);
        Assert.Equal("{\"actions\":\"36x36 36x36\",\"icon\":\"18px\",\"toolbarOneLine\":true,\"searchOutlined\":true,\"footerOneLine\":true,\"controlsPill\":true,\"inside\":true}",
            await page.EvaluateAsync<string>(look));

        // The icon buttons keep their names and work as the text ones do: a real pointer over them, then the clicks.
        var actions = local.Locator(".dnet-pick-list-actions button");
        await Assertions.Expect(actions.First).ToHaveAttributeAsync("title", "Select page");
        await Assertions.Expect(actions.Last).ToHaveAttributeAsync("title", "Clear");
        await Assertions.Expect(local.GetByRole(AriaRole.Button, new() { Name = "Select page" })).ToHaveCountAsync(1);
        await actions.First.HoverAsync();
        await actions.First.ClickAsync();
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 4 / 7");
        await local.Locator(".dnet-pick-list-item").First.HoverAsync();
        await actions.Last.ClickAsync();
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 0 / 7");
        await Assertions.Expect(actions.Last).ToBeDisabledAsync();
        await local.Locator(".dnet-paginator-navigation-next").ClickAsync();
        await Assertions.Expect(local.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("5 - 7 of 7");
        Assert.Empty(s.AppErrors);
    }

    // Not in the Blazor sample (ADR-0026).
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_selection_filter_cycles_its_views_on_a_local_list_and_on_a_provider(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/PickList/selection-filter", theme: "modern", lang: "en", browserName: browser);
        var page = s.Page;
        var local = page.Locator("#picklist-filter-local");
        var state = page.Locator("#picklist-filter-state");
        var filter = local.Locator(".dnet-pick-list-filter");
        var names = local.Locator(".picklist-name");
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 2 / 7");
        await Assertions.Expect(local.Locator(".dnet-pick-list-actions button")).ToHaveCountAsync(3);
        await Assertions.Expect(filter).ToHaveAttributeAsync("title", "Show: all");
        await Assertions.Expect(filter).ToHaveAttributeAsync("aria-pressed", "false");
        await Assertions.Expect(state).ToHaveTextAsync("all / 0");
        await Assertions.Expect(names).ToHaveCountAsync(4);

        // The selected teams, then the others, each from its first page; the page's signal follows the button.
        await filter.ClickAsync();
        await Assertions.Expect(names).ToHaveTextAsync(new[] { "Alicante Thunder", "Cádiz Sharks" });
        await Assertions.Expect(filter).ToHaveAttributeAsync("title", "Show: selected");
        await Assertions.Expect(filter).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(state).ToHaveTextAsync("selected / 1");
        // The modern theme draws the three states with their own icons, on a tint while the list is filtered.
        var icons = new HashSet<string>();
        const string icon = "button => getComputedStyle(button.querySelector('.dnet-button-wrapper'), '::before').maskImage || getComputedStyle(button.querySelector('.dnet-button-wrapper'), '::before').webkitMaskImage";
        icons.Add(await filter.EvaluateAsync<string>(icon));
        Assert.NotEqual("rgba(0, 0, 0, 0)", await filter.EvaluateAsync<string>("button => getComputedStyle(button).backgroundColor"));

        // A team switched off leaves the selected ones at once.
        await local.Locator(".dnet-pick-list-item .dnet-slide-toggle-layout").First.ClickAsync();
        await Assertions.Expect(names).ToHaveTextAsync(new[] { "Cádiz Sharks" });
        await Assertions.Expect(local.Locator(".dnet-pick-list-counter")).ToHaveTextAsync("Selected: 1 / 7");

        await filter.ClickAsync();
        await Assertions.Expect(names).ToHaveTextAsync(new[] { "Alicante Thunder", "Bilbao Titans", "Burgos Bears", "Denia Waves" });
        await Assertions.Expect(local.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 4 of 6");
        await Assertions.Expect(state).ToHaveTextAsync("unselected / 2");
        icons.Add(await filter.EvaluateAsync<string>(icon));

        // The page's own button writes the signal: the list shows every team again, and it is not a change of the user's.
        await page.Locator("#picklist-filter-reset").ClickAsync();
        await Assertions.Expect(names).ToHaveCountAsync(4);
        await Assertions.Expect(local.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 4 of 7");
        await Assertions.Expect(state).ToHaveTextAsync("all / 2");
        await Assertions.Expect(filter).ToHaveAttributeAsync("aria-pressed", "false");
        icons.Add(await filter.EvaluateAsync<string>(icon));
        Assert.Equal(3, icons.Count);

        // A provider gets the filter in its request and returns that side's pages.
        var provider = page.Locator("#picklist-filter-provider");
        var request = page.Locator("#picklist-filter-request");
        var providerNames = provider.Locator(".picklist-name");
        await Assertions.Expect(request).ToHaveTextAsync("all · 1");
        await provider.Locator(".dnet-pick-list-filter").ClickAsync();
        await Assertions.Expect(request).ToHaveTextAsync("selected · 1");
        await Assertions.Expect(providerNames).ToHaveTextAsync(new[] { "Bilbao Titans", "Denia Waves", "Ebro Wolves" });
        await Assertions.Expect(provider.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 3 of 3");
        await provider.Locator(".dnet-pick-list-filter").ClickAsync();
        await Assertions.Expect(request).ToHaveTextAsync("unselected · 1");
        await Assertions.Expect(providerNames).ToHaveTextAsync(new[] { "Alicante Thunder", "Burgos Bears", "Cádiz Sharks" });
        await provider.Locator(".dnet-paginator-navigation-next").ClickAsync();
        await Assertions.Expect(request).ToHaveTextAsync("unselected · 2");
        await Assertions.Expect(providerNames).ToHaveTextAsync(new[] { "Faro Eagles" });
        Assert.Empty(s.AppErrors);
    }

    // Not in the Blazor sample (ADR-0029): a list with Height keeps its box whatever it shows.
    [Theory]
    [InlineData("chromium", "light")]
    [InlineData("chromium", "liquid-glass")]
    [InlineData("chromium", "compact")]
    [InlineData("webkit", "modern")]
    public async Task A_pick_list_with_a_height_keeps_it_when_it_shows_fewer_items(string browser, string theme)
    {
        if (!ShowcaseServer.Enabled) return;
        const string box = @"list => {
            const own = list.getBoundingClientRect(), items = list.querySelector('.dnet-pick-list-items').getBoundingClientRect();
            const footer = list.querySelector('.dnet-pick-list-footer').getBoundingClientRect();
            const status = list.querySelector('.dnet-pick-list-status')?.getBoundingClientRect();
            return JSON.stringify({
                height: Math.round(own.height),
                footerAtTheEnd: Math.round(own.bottom - footer.bottom) <= 30 && footer.bottom <= own.bottom,
                itemsFill: Math.round(items.height) > 150,
                statusCentred: !status || Math.abs((status.top + status.bottom) / 2 - (items.top + items.bottom) / 2) <= 2,
            });
        }";
        const string tall = "{\"height\":456,\"footerAtTheEnd\":true,\"itemsFill\":true,\"statusCentred\":true}";
        const string shorter = "{\"height\":400,\"footerAtTheEnd\":true,\"itemsFill\":true,\"statusCentred\":true}";
        await using (var s = await Showcase.OpenAsync("/PickList/selection-filter", theme: theme, lang: "en", browserName: browser))
        {
            var page = s.Page;
            var local = page.Locator("#picklist-filter-local .dnet-pick-list");
            await Assertions.Expect(local).ToHaveClassAsync(new Regex("dnet-pick-list-fixed-height"));
            await Assertions.Expect(local.Locator(".picklist-name")).ToHaveCountAsync(4);
            Assert.Equal(tall, await local.EvaluateAsync<string>(box));

            // Two selected teams of seven, then none that match the search: the same box.
            await local.Locator(".dnet-pick-list-filter").ClickAsync();
            await Assertions.Expect(local.Locator(".picklist-name")).ToHaveCountAsync(2);
            Assert.Equal(tall, await local.EvaluateAsync<string>(box));
            await local.Locator("input[role=searchbox]").ClickAsync();
            await page.Keyboard.TypeAsync("xyz", new() { Delay = 40 });
            await Assertions.Expect(local.Locator(".dnet-pick-list-status")).ToHaveCountAsync(1);
            Assert.Equal(tall, await local.EvaluateAsync<string>(box));

            // A provider's shorter last page.
            var provider = page.Locator("#picklist-filter-provider .dnet-pick-list");
            await Assertions.Expect(provider.Locator(".picklist-name")).ToHaveCountAsync(3);
            Assert.Equal(shorter, await provider.EvaluateAsync<string>(box));
            await provider.Locator(".dnet-paginator-navigation-last").ClickAsync();
            await Assertions.Expect(provider.Locator(".picklist-name")).ToHaveCountAsync(1);
            Assert.Equal(shorter, await provider.EvaluateAsync<string>(box));
            Assert.Empty(s.AppErrors);
        }

        // The sample page's lists are fixed too: a search that leaves one team.
        await using (var s = await Showcase.OpenAsync("/PickList", theme: theme, lang: "en", browserName: browser))
        {
            var local = s.Page.Locator("#picklist-local .dnet-pick-list");
            await Assertions.Expect(local.Locator(".dnet-pick-list-item")).ToHaveCountAsync(4);
            Assert.Equal(tall, await local.EvaluateAsync<string>(box));
            await local.Locator("input[role=searchbox]").ClickAsync();
            await s.Page.Keyboard.TypeAsync("bilbao", new() { Delay = 40 });
            await Assertions.Expect(local.Locator(".dnet-pick-list-item")).ToHaveCountAsync(1);
            Assert.Equal(tall, await local.EvaluateAsync<string>(box));
            Assert.Empty(s.AppErrors);
        }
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
