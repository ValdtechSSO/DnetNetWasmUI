namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 5, /List: the sample's contact directory (217 contacts, 5 per page), compared step by step with Dnet.Blazor.</summary>
public sealed class ListTests
{
    private static ILocator Rows(IPage page) => page.Locator("#list-directory .dnet-list-item");

    private static Task<string[]> Names(IPage page) =>
        page.Locator("#list-directory .dnet-list-item .dnet-list-item-headline").EvaluateAllAsync<string[]>("els => els.map(e => e.textContent.trim())");

    [Fact]
    public async Task Selection_paging_sorting_and_search_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/List", lang: "en");
        var page = s.Page;
        await Assertions.Expect(Rows(page)).ToHaveCountAsync(5);
        Assert.Equal(["Acevedo Cook", "Adrian Mcdowell", "Alba Obrien", "Albert Bowers", "Alexander Cummings"], await Names(page));
        await Assertions.Expect(page.Locator("#list-directory .dnet-paginator-range-label")).ToHaveTextAsync("1 - 5 of 217");
        await Assertions.Expect(page.Locator(".dnet-list-form input")).ToHaveAttributeAsync("placeholder", "Type a name");
        // Inactive contacts are disabled: not draggable, no checkbox.
        await Assertions.Expect(Rows(page).Nth(0)).ToHaveAttributeAsync("draggable", "false");
        await Assertions.Expect(Rows(page).Nth(0).Locator(".dnet-checkbox")).ToHaveCountAsync(0);
        await Assertions.Expect(Rows(page).Nth(1).Locator("input[type=checkbox]")).ToHaveAttributeAsync("aria-label", "Select Adrian Mcdowell");

        await Rows(page).Nth(1).Locator(".dnet-checkbox-layout").ClickAsync();
        await Rows(page).Nth(2).Locator(".dnet-checkbox-layout").ClickAsync();
        await Assertions.Expect(Rows(page).Nth(1)).ToHaveClassAsync("dnet-list-item dnet-row-selected");
        await Assertions.Expect(page.Locator("#list-selected-count")).ToHaveTextAsync("2 selected");

        // Select all takes the enabled contacts of the page.
        await page.Locator(".dnet-list-header-checkall .dnet-checkbox-layout").ClickAsync();
        await Assertions.Expect(page.Locator("#list-directory-value")).ToHaveTextAsync("217 contacts available · 3 selected");
        Assert.Equal(["Adrian Mcdowell", "Alba Obrien", "Alexander Cummings"], await page.Locator("#list-selected-names li").AllTextContentsAsync());

        await page.ClickAsync("#list-directory .dnet-paginator-navigation-next");
        await Assertions.Expect(page.Locator("#list-directory .dnet-paginator-range-label")).ToHaveTextAsync("6 - 10 of 217");
        await Assertions.Expect(page.Locator(".dnet-list-header-checkall input")).Not.ToBeCheckedAsync();

        // Sort: ascending, descending, then "unsorted", which Dnet.Blazor's comparer sorts ascending again.
        var icon = page.Locator(".dnet-list-header-sort-icon");
        await page.ClickAsync(".dnet-list-header-content");
        await Assertions.Expect(icon).ToHaveClassAsync("dnet-list-header-sort-icon dnet-icon-asc");
        await page.ClickAsync(".dnet-list-header-content");
        await Assertions.Expect(icon).ToHaveClassAsync("dnet-list-header-sort-icon dnet-icon-desc");
        Assert.Equal(["Weber Thornton", "Watts Battle", "Warner Bauer", "Ware Garrett", "Wall Rush"], await Names(page));
        await page.ClickAsync(".dnet-list-header-content");
        await Assertions.Expect(icon).ToHaveClassAsync("dnet-list-header-sort-icon dnet-icon-sort");
        Assert.Equal(["Ana Cruz", "Anderson Morse", "Andrews Frank", "Anna Forbes", "Avis Herman"], await Names(page));

        // Search after the field's pause, back to page 1; the clear button restores the directory and the selection.
        await page.ClickAsync(".dnet-list-form input");
        await page.Keyboard.TypeAsync("ar", new() { Delay = 40 });
        await Assertions.Expect(page.Locator("#list-directory .dnet-paginator-range-label")).ToHaveTextAsync("1 - 5 of 42");
        Assert.Equal(["Barlow Burke", "Boyd Ward", "Brady Carter", "Carol Stout", "Carrie Carver"], await Names(page));
        await page.ClickAsync(".dnet-list-form .dnet-component-icon-wrapper");
        await Assertions.Expect(page.Locator("#list-directory .dnet-paginator-range-label")).ToHaveTextAsync("1 - 5 of 217");
        await Assertions.Expect(page.Locator("#list-directory .dnet-list-item.dnet-row-selected")).ToHaveCountAsync(3);

        // The sample's item content stops the click: no transfer fade.
        await Rows(page).Nth(1).Locator(".dnet-list-item-content").ClickAsync();
        await page.WaitForTimeoutAsync(700);
        await Assertions.Expect(page.Locator("#list-directory .dnet-item-fadeout")).ToHaveCountAsync(0);
        Assert.Empty(s.AppErrors);
    }

    // ADR-0028: the List's paging footer is the PickList's (DnetAngular's) in every theme, not Dnet.Blazor's.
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
    public async Task The_paging_footer_is_one_line_with_pill_controls_in_every_theme(string browser, string theme)
    {
        if (!ShowcaseServer.Enabled) return;
        const string look = @"footer => {
            const box = selector => footer.querySelector(selector).getBoundingClientRect();
            const style = selector => getComputedStyle(footer.querySelector(selector));
            const own = footer.getBoundingClientRect(), range = box('.dnet-paginator-range-label'), page = box('.dnet-paginator-page-container'), controls = box('.control-container');
            return JSON.stringify({
                oneLine: Math.abs((range.top + range.bottom) / 2 - (controls.top + controls.bottom) / 2) <= 2,
                order: range.left < page.left && page.left < controls.left,
                controlsPill: style('.control-container').borderTopLeftRadius !== '0px' && style('.control-container').backgroundColor !== 'rgba(0, 0, 0, 0)',
                fieldPill: style('.dnet-paginator-page-input').borderTopLeftRadius !== '0px',
                button: Math.round(box('.dnet-paginator-icon-button').width),
                inside: range.left >= own.left - 0.5 && controls.right <= own.right + 0.5,
            });
        }";
        const string expected = "{\"oneLine\":true,\"order\":true,\"controlsPill\":true,\"fieldPill\":true,\"button\":28,\"inside\":true}";
        await using (var s = await Showcase.OpenAsync("/List", theme: theme, lang: "en", browserName: browser))
        {
            var page = s.Page;
            var footer = page.Locator("#list-directory .dnet-list-footer");
            await Assertions.Expect(footer.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 5 of 217");
            await Assertions.Expect(page.Locator("link[href$='_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css']")).ToHaveCountAsync(1);
            Assert.Equal(expected, await footer.EvaluateAsync<string>(look));

            // The controls work as before: a real pointer over them, then the clicks.
            await footer.Locator(".dnet-paginator-navigation-next").HoverAsync();
            await footer.Locator(".dnet-paginator-navigation-next").ClickAsync();
            await Assertions.Expect(footer.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("6 - 10 of 217");
            await footer.Locator(".dnet-paginator-navigation-last").ClickAsync();
            await Assertions.Expect(footer.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("216 - 217 of 217");
            Assert.Equal(expected, await footer.EvaluateAsync<string>(look));
            Assert.Empty(s.AppErrors);
        }

        // The two lists of a DnetDoubleList are DnetLists: narrower footers, the same line.
        await using (var s = await Showcase.OpenAsync("/DoubleList", theme: theme, lang: "en", browserName: browser, height: 1400))
        {
            var footers = s.Page.Locator(".dnet-list-footer");
            await Assertions.Expect(footers).ToHaveCountAsync(2);
            await Assertions.Expect(footers.First.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 4 of 5");
            Assert.Equal(expected, await footers.First.EvaluateAsync<string>(look));
            Assert.Equal(expected, await footers.Last.EvaluateAsync<string>(look));
            Assert.Empty(s.AppErrors);
        }
    }

    // Not in the Blazor sample (ADR-0030): a list with Height keeps its box whatever it shows, without a sized container.
    [Theory]
    [InlineData("chromium", "light")]
    [InlineData("chromium", "liquid-glass")]
    [InlineData("webkit", "modern")]
    public async Task A_list_with_a_height_keeps_it_when_it_shows_fewer_rows(string browser, string theme)
    {
        if (!ShowcaseServer.Enabled) return;
        const string box = @"list => {
            const own = list.getBoundingClientRect(), footer = list.querySelector('.dnet-list-footer').getBoundingClientRect();
            return JSON.stringify({ height: Math.round(own.height), footerAtTheEnd: footer.bottom <= own.bottom && own.bottom - footer.bottom <= 30 });
        }";
        const string held = "{\"height\":520,\"footerAtTheEnd\":true}";
        await using var s = await Showcase.OpenAsync("/List/fixed-height", theme: theme, lang: "en", browserName: browser);
        var page = s.Page;
        var list = page.Locator("#list-height-fixed .dnet-list-wrapper");
        var free = page.Locator("#list-height-content .dnet-list-wrapper");
        await Assertions.Expect(list).ToHaveClassAsync("dnet-list-wrapper dnet-list-fixed-height");
        await Assertions.Expect(free).ToHaveClassAsync("dnet-list-wrapper");
        await Assertions.Expect(list.Locator(".dnet-list-item")).ToHaveCountAsync(5);
        await Assertions.Expect(free.Locator(".dnet-list-item")).ToHaveCountAsync(5);
        Assert.Equal(held, await list.EvaluateAsync<string>(box));
        var freeHeight = await free.EvaluateAsync<double>("list => list.getBoundingClientRect().height");

        // One match, then the last page's two rows: the same box, the footer still at its end.
        await list.Locator(".dnet-list-form input").ClickAsync();
        await page.Keyboard.TypeAsync("alba", new() { Delay = 40 });
        await Assertions.Expect(list.Locator(".dnet-list-item")).ToHaveCountAsync(1);
        Assert.Equal(held, await list.EvaluateAsync<string>(box));
        await list.Locator(".dnet-component-clear-button").ClickAsync();
        await Assertions.Expect(list.Locator(".dnet-list-item")).ToHaveCountAsync(5);
        await list.Locator(".dnet-paginator-navigation-last").ClickAsync();
        await Assertions.Expect(list.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("11 - 12 of 12");
        await Assertions.Expect(list.Locator(".dnet-list-item")).ToHaveCountAsync(2);
        Assert.Equal(held, await list.EvaluateAsync<string>(box));

        // The list without a height, in a container without one, follows its rows as Dnet.Blazor's does.
        await free.Locator(".dnet-list-form input").ClickAsync();
        await page.Keyboard.TypeAsync("alba", new() { Delay = 40 });
        await Assertions.Expect(free.Locator(".dnet-list-item")).ToHaveCountAsync(1);
        Assert.True(await free.EvaluateAsync<double>("list => list.getBoundingClientRect().height") < freeHeight - 100);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Option_changes_start_a_new_directory()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/List", lang: "en");
        var page = s.Page;
        await Assertions.Expect(Rows(page)).ToHaveCountAsync(5);

        await page.Locator("label:has(#list-option-pagination)").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-list-footer")).ToHaveTextAsync("Count: 217");
        // Virtualized as in Dnet.Blazor: the running sample renders the same 38 rows, and its after spacer reserves the other 179.
        await Assertions.Expect(Rows(page)).ToHaveCountAsync(38);
        Assert.Equal(179, await page.Locator("#list-directory .dnet-list-items").EvaluateAsync<int>(
            "e => { const s = e.querySelector('dnet-virtualize').lastElementChild; return Math.round(s.getBoundingClientRect().height / e.querySelector('.dnet-list-item').getBoundingClientRect().height); }"));

        await page.Locator("label:has(#list-option-search)").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-list-form")).ToHaveCountAsync(0);

        // Hiding the footer turns pagination off; turning pagination on shows the footer again.
        await page.Locator("label:has(#list-option-footer)").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-list-footer")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#list-option-pagination")).Not.ToBeCheckedAsync();
        await page.Locator("label:has(#list-option-pagination)").ClickAsync();
        await Assertions.Expect(page.Locator("#list-option-footer")).ToBeCheckedAsync();
        await Assertions.Expect(page.Locator("#list-directory .dnet-paginator-range-label")).ToHaveTextAsync("1 - 5 of 217");
        Assert.Empty(s.AppErrors);
    }
}

/// <summary>Phase 5, /DoubleList: two connected lists (assign, return, click-to-move, drag and drop), compared step by step with Dnet.Blazor.</summary>
public sealed class DoubleListTests
{
    // Each move re-creates both lists (the sample keys them by revision, as Dnet.Blazor's sample does with @key), and a new
    // DnetVirtualize shows its rows once the browser has reported the viewport, as Blazor's Virtualize does: wait for the names.
    private static Task ExpectNames(IPage page, string side, params string[] names) =>
        Assertions.Expect(page.Locator($"#doublelist-{side} .dnet-list-item .dnet-list-item-headline")).ToHaveTextAsync(names);

    [Fact]
    public async Task People_move_between_connected_lists_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        // Tall enough that dragging does not scroll the page between pressing the row and moving it.
        await using var s = await Showcase.OpenAsync("/DoubleList", lang: "en", height: 1400);
        var page = s.Page;
        await Assertions.Expect(page.Locator("#doublelist-available .dnet-list-item")).ToHaveCountAsync(4);
        await ExpectNames(page, "available", "Alex Rivera", "Sam Chen", "Casey Brooks", "Morgan Patel");
        // The project lead is fixed: no checkbox, not draggable.
        var lead = page.Locator("#doublelist-assigned .dnet-list-item").First;
        await Assertions.Expect(lead).ToHaveAttributeAsync("draggable", "false");
        await Assertions.Expect(lead.Locator(".dnet-list-item-headline")).ToHaveClassAsync("dnet-list-item-headline disabled");
        await Assertions.Expect(page.Locator("#doublelist-assign")).ToBeDisabledAsync();

        await page.Locator("#doublelist-available .dnet-list-item .dnet-checkbox-layout").Nth(0).ClickAsync();
        await page.Locator("#doublelist-available .dnet-list-item .dnet-checkbox-layout").Nth(2).ClickAsync();
        await Assertions.Expect(page.Locator("#doublelist-selected-count")).ToHaveTextAsync("2 selected");
        await page.ClickAsync("#doublelist-assign");
        await Assertions.Expect(page.Locator("#doublelist-action")).ToHaveTextAsync("2 people assigned to the project.");
        await ExpectNames(page, "available", "Sam Chen", "Morgan Patel", "Jamie Torres");
        await Assertions.Expect(page.Locator("#doublelist-team-count")).ToHaveTextAsync("7 people on the project · 1 fixed lead");
        await Assertions.Expect(page.Locator("#doublelist-show-assigned")).ToHaveAttributeAsync("aria-pressed", "true");

        // A click on a name fades the row, then moves the person.
        await page.Locator("#doublelist-assigned .dnet-list-item .dnet-list-item-content").Nth(1).ClickAsync();
        await Assertions.Expect(page.Locator("#doublelist-assigned .dnet-item-fadeout")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#doublelist-action")).ToHaveTextAsync("1 person returned to the available list.");
        await ExpectNames(page, "available", "Sam Chen", "Morgan Patel", "Jamie Torres", "Riley Parker");

        // Drag and drop from the available list into the assigned one.
        await page.Locator("#doublelist-available .dnet-list-item").Nth(0).DragToAsync(page.Locator("#doublelist-assigned .dnet-list-items"));
        await Assertions.Expect(page.Locator("#doublelist-action")).ToHaveTextAsync("1 person assigned to the project.");
        await ExpectNames(page, "available", "Morgan Patel", "Jamie Torres", "Riley Parker");

        // Hiding the header turns sorting off; reset restores the team.
        await page.Locator("label:has(#doublelist-option-header)").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-list-header")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#doublelist-option-sorting")).Not.ToBeCheckedAsync();
        await page.ClickAsync("#doublelist-reset");
        await Assertions.Expect(page.Locator("#doublelist-action")).ToHaveTextAsync("Original assignment restored. Display preferences kept.");
        await ExpectNames(page, "available", "Alex Rivera", "Sam Chen", "Casey Brooks", "Morgan Patel");
        Assert.Empty(s.AppErrors);
    }
}
