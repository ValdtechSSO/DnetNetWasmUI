using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>The grid pages (BlGridPages), the same steps as the comparison with the running Blazor sample.</summary>
public sealed class GridPagesTests
{
    private static ILocator Column(IPage page, int index) => page.Locator($".blg-center-cols-container [role=gridcell][aria-colindex='{index}']");

    private static async Task<string[]> Texts(ILocator cells, int count = 4) => (await cells.AllTextContentsAsync()).Take(count).Select(t => t.Trim()).ToArray();

    private static async Task Ready(IPage page) => await page.Locator(".blg-center-cols-container [role=gridcell]").First.WaitForAsync(new() { Timeout = 30_000 });

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Row_selection_and_the_advanced_filter_behave_as_in_Dnet_Blazor(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/RowSelectionExample", lang: "en", browserName: browser);
        var page = s.Page;
        await Ready(page);
        await Assertions.Expect(Column(page, 1)).ToHaveCountAsync(25);
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 25 of 217");
        await page.Locator(".blg-center-cols-container input[type=checkbox]").Nth(0).ClickAsync();
        await page.Locator(".blg-center-cols-container input[type=checkbox]").Nth(2).ClickAsync();
        await Assertions.Expect(Column(page, 1).Nth(0)).ToHaveClassAsync(new Regex("blg-row-selected"));
        await Assertions.Expect(Column(page, 1).Nth(1)).Not.ToHaveClassAsync(new Regex("blg-row-selected"));
        await Assertions.Expect(Column(page, 1).Nth(2)).ToHaveAttributeAsync("aria-selected", "true");
        await page.Locator(".blg-header-container input[type=checkbox]").ClickAsync();
        await Assertions.Expect(page.Locator(".blg-center-cols-container .blg-row-selected[aria-colindex='1']")).ToHaveCountAsync(25);

        // The name column's advanced filter: Filter is enabled once the value is complete; Reset brings every row back.
        await page.Locator(".blg-adv-toggle-button").First.ClickAsync();
        var ok = page.Locator(".blg-adv-filter-buttom-ok");
        await Assertions.Expect(ok).ToBeDisabledAsync();
        await page.Locator(".blg-adv-filter-value input").FillAsync("son");
        await Assertions.Expect(ok).ToBeEnabledAsync();
        await ok.ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 16 of 16");
        await Assertions.Expect(page.Locator(".blg-adv-toggle-button span").First).ToHaveClassAsync("blg-adv-toggle-button-filtered-image");
        Assert.Equal(["Sonja Carrillo dsgfdfghdfg fdghdfghdf fdghdfghdf", "Sosa Carson", "Johnson Mccarthy", "Sonya Mejia"], await Texts(Column(page, 1)));
        await page.Locator(".blg-adv-toggle-button").First.ClickAsync();
        await page.Locator(".blg-adv-filter-buttom-reset").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 25 of 217");
        await Assertions.Expect(page.Locator(".blg-adv-toggle-button span").First).ToHaveClassAsync("blg-adv-toggle-button-image");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Sorting_and_simple_filters_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/SortingExample", lang: "en");
        var page = s.Page;
        await Ready(page);
        // Sorted by age at start; nulls first.
        var initialNames = await Texts(Column(page, 3));
        Assert.Equal(["Sonja Carrillo dsgfdfghdfg fdghdfghdf fdghdfghdf", "Rosella Hawkins", "Adrian Mcdowell", "Penny Graves"], initialNames);
        await Assertions.Expect(page.Locator(".blg-header-container [role=columnheader]").Nth(1)).ToHaveAttributeAsync("aria-sort", "ascending");

        // Clicking Age's sort icon flips to descending and actually reorders the rows (oldest first).
        await page.Locator(".blg-header-container .blg-header-icon-button").Nth(0).ClickAsync();
        await Assertions.Expect(page.Locator(".blg-header-container [role=columnheader]").Nth(1)).ToHaveAttributeAsync("aria-sort", "descending");
        var ageDescAges = (await Texts(Column(page, 2))).Select(t => int.Parse(t, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.True(ageDescAges[0] >= ageDescAges[1] && ageDescAges[1] >= ageDescAges[2] && ageDescAges[0] >= 35,
            $"Expected Age descending, got [{string.Join(", ", ageDescAges)}]");

        // Clicking Name sorts text ascending and actually reorders the rows alphabetically.
        await page.Locator(".blg-header-sort-button").Nth(1).ClickAsync();
        await Assertions.Expect(page.Locator(".blg-header-container [role=columnheader]").Nth(2)).ToHaveAttributeAsync("aria-sort", "ascending");
        await Assertions.Expect(page.Locator(".blg-header-container [role=columnheader]").Nth(1)).ToHaveAttributeAsync("aria-sort", "none");
        await Assertions.Expect(page.Locator(".blg-header-container .blg-icon-asc")).ToHaveCountAsync(1);
        var nameAsc = await Texts(Column(page, 3));
        Assert.NotEqual(initialNames, nameAsc);
        Assert.True(string.Compare(nameAsc[0], nameAsc[1], StringComparison.OrdinalIgnoreCase) <= 0
            && string.Compare(nameAsc[1], nameAsc[2], StringComparison.OrdinalIgnoreCase) <= 0,
            $"Expected Name ascending, got [{string.Join(", ", nameAsc)}]");

        // Clicking Name's sort icon flips to descending (Z -> A).
        await page.Locator(".blg-header-container .blg-header-icon-button").Nth(1).ClickAsync();
        await Assertions.Expect(page.Locator(".blg-header-container [role=columnheader]").Nth(2)).ToHaveAttributeAsync("aria-sort", "descending");
        var nameDesc = await Texts(Column(page, 3));
        Assert.True(string.Compare(nameDesc[0], nameDesc[1], StringComparison.OrdinalIgnoreCase) >= 0
            && string.Compare(nameDesc[0], nameAsc[0], StringComparison.OrdinalIgnoreCase) > 0,
            $"Expected Name descending, got [{string.Join(", ", nameDesc)}]");

        // Clicking Company and Email also actually sort the rows.
        await page.Locator(".blg-header-sort-button").Nth(2).ClickAsync();
        var companiesAsc = await Texts(Column(page, 5));
        Assert.True(string.Compare(companiesAsc[0], companiesAsc[1], StringComparison.OrdinalIgnoreCase) <= 0,
            $"Expected Company ascending, got [{string.Join(", ", companiesAsc)}]");

        await page.Locator(".blg-header-sort-button").Nth(3).ClickAsync();
        var emailsAsc = await Texts(Column(page, 6));
        Assert.True(string.Compare(emailsAsc[0], emailsAsc[1], StringComparison.OrdinalIgnoreCase) <= 0,
            $"Expected Email ascending, got [{string.Join(", ", emailsAsc)}]");

        await s.GotoAsync("/FilteringExample", "light", "en");
        await Ready(page);
        await page.Locator(".blg-filter-cell input").Nth(2).FillAsync("son");
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 16 of 16");
        await page.Locator(".blg-filter-cell input").Nth(1).FillAsync("3");
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 5 of 5");
        Assert.Equal(["Bernice Hanson", "Diana Allison", "Vaughn Larson", "Spencer Dodson"], await Texts(Column(page, 3)));
        await Assertions.Expect(page.Locator(".blg-filter-cell input").Nth(2)).ToHaveClassAsync(new Regex("modified valid"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Grouping_and_click_selection_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/GroupingExample", lang: "en");
        var page = s.Page;
        await page.Locator(".blg-tree-toggle").First.WaitForAsync(new() { Timeout = 30_000 });
        var groups = page.Locator(".blg-center-cols-container .blg-tree-group-content");
        await Assertions.Expect(groups).ToHaveCountAsync(23);
        Assert.Equal(["36", "False", "True"], await Texts(groups, 3));
        await page.Locator(".blg-tree-toggle").First.ClickAsync();
        await Assertions.Expect(groups).ToHaveCountAsync(25);
        await Assertions.Expect(page.Locator(".blg-tree-toggle").First).ToHaveAttributeAsync("aria-expanded", "false");
        await page.Locator(".blg-header-container .blg-header-icon-button").First.ClickAsync();
        await Assertions.Expect(groups).ToHaveCountAsync(22);
        await Assertions.Expect(page.Locator(".blg-center-cols-container [role=gridcell]")).ToHaveCountAsync(0);

        await s.GotoAsync("/MultipleRowSelectionExample", "light", "en");
        await Ready(page);
        await Column(page, 3).Nth(0).ClickAsync();
        await Column(page, 3).Nth(2).ClickAsync();
        await Assertions.Expect(page.Locator(".blg-center-cols-container .blg-row-selected[aria-colindex='1']")).ToHaveCountAsync(2);
        await Column(page, 3).Nth(0).ClickAsync();
        await Assertions.Expect(page.Locator(".blg-center-cols-container .blg-row-selected[aria-colindex='1']")).ToHaveCountAsync(1);
        await Assertions.Expect(Column(page, 1).Nth(2)).ToHaveClassAsync(new Regex("blg-row-selected"));
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_complex_grid_scrolls_and_hovers_rows(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        // The sample's home page sends the browser to /BlGrid.
        await using var s = await Showcase.OpenAsync("/", lang: "en", browserName: browser);
        var page = s.Page;
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/BlGrid"));
        await Ready(page);
        // This page leaves out the maximize button the Blazor sample has; the million-rows demo covers it.
        var grid = page.Locator(".blg-arcadia-theme").First;
        await Assertions.Expect(grid).ToHaveClassAsync("blg-arcadia-theme cvs-bl-grid");
        await Assertions.Expect(page.Locator(".blg-maximize-button")).ToHaveCountAsync(0);

        // The grid's scrollbar moves the columns; the header's width sizes the scrollbar.
        await Assertions.Expect(page.Locator(".blg-body-horizontal-scroll-container")).ToHaveAttributeAsync("style", new Regex(@"width:\d{4}px"));
        await page.Locator(".blg-body-horizontal-scroll-viewport").EvaluateAsync("v => v.scrollLeft = 300");
        await Assertions.Expect(page.Locator(".blg-center-cols-container")).ToHaveAttributeAsync("style", new Regex(@"transform: translateX\(-300px\)"));
        await Assertions.Expect(page.Locator(".blg-header-container")).ToHaveAttributeAsync("style", new Regex(@"transform: translateX\(-300px\)"));
        await Column(page, 3).Nth(2).HoverAsync(new() { Force = true });
        await Assertions.Expect(page.Locator(".blg-center-cols-container .blg-hover-class").First).ToBeVisibleAsync();
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Headers_follow_the_language()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/SortingExample", lang: "en");
        var page = s.Page;
        await Ready(page);
        var headers = page.Locator(".blg-header-container .blg-header-cell-text");
        Assert.Equal(["IsActive", "Age", "Name"], await Texts(headers, 3));
        await HeaderPreferences.SelectAsync(page, "language", "es");
        await Assertions.Expect(headers.Nth(2)).ToHaveTextAsync("Nombre");
        await Assertions.Expect(page.Locator(".blg-header-sort-button").First).ToHaveAttributeAsync("aria-label", "Ordenar por Edad");
        Assert.Empty(s.AppErrors);
    }

    // Not in the Blazor sample (ADR-0020).
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Totals_and_row_detail_follow_the_groups_the_scroll_and_the_filter(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser);
        var page = s.Page;
        await Ready(page);
        // The totals row under each zone, and the same aggregates in the collapsed groups.
        var leftTotal = page.Locator(".blg-totals-left .blg-totals-cell");
        await Assertions.Expect(leftTotal).ToHaveTextAsync(new Regex(@"^\s*n\s*217\s*$"));
        await Assertions.Expect(page.Locator(".blg-totals-container")).ToContainTextAsync("547,203.43");
        await Assertions.Expect(page.Locator(".blg-pinned-left-cols-container [role=gridcell]").First).ToHaveTextAsync("n 117");
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 2 of 2");

        // A row of the first group shows its detail panel across the zones, over the rows that hold its space.
        await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
        var toggles = page.Locator(".blg-pinned-left-cols-container .blg-row-detail-toggle");
        await Assertions.Expect(toggles.Nth(1)).ToHaveAttributeAsync("aria-label", "Show more");
        await toggles.Nth(1).ClickAsync();
        var panel = page.Locator(".blg-row-detail");
        await Assertions.Expect(panel).ToContainTextAsync("rosellahawkins@jetsilk.com");
        await Assertions.Expect(toggles.Nth(1)).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(toggles.Nth(1)).ToHaveAttributeAsync("aria-label", "Show less");
        // The button's click is not a click on its row, and the paginator still counts data rows.
        await Assertions.Expect(page.Locator(".blg-row-clicked")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 119");
        var geometry = await page.EvaluateAsync<string>(@"() => {
            const grid = document.querySelector('.blg-arcadia-theme');
            const panel = grid.querySelector('.blg-row-detail').getBoundingClientRect();
            const wrapper = grid.querySelector('.blg-viewport-wrapper').getBoundingClientRect();
            const space = [...grid.querySelectorAll('.blg-center-cols-container .blg-row-detail-space')].map(e => e.getBoundingClientRect());
            const button = grid.querySelector('.blg-row-detail-toggle[aria-expanded=true]').closest('[role=gridcell]').getBoundingClientRect();
            const near = (a, b) => Math.abs(a - b) <= 6;
            const ok = space.length === 3 && near(panel.left, wrapper.left) && near(panel.right, wrapper.right)
                && near(panel.top, space[0].top) && near(panel.bottom, space[2].bottom) && panel.top >= button.bottom - 6;
            return ok ? 'OK' : JSON.stringify({ panel, wrapper, space, button });
        }");
        Assert.Equal("OK", geometry);

        // The arrow keys move past the rows under the panel.
        var ageOfExpanded = page.Locator(".blg-center-cols-container [role=gridcell][aria-rowindex='3'][aria-colindex='3']");
        await ageOfExpanded.ClickAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        Assert.Equal("7|3", await page.EvaluateAsync<string>("() => document.activeElement.getAttribute('aria-rowindex') + '|' + document.activeElement.getAttribute('aria-colindex')"));
        await page.Keyboard.PressAsync("ArrowUp");
        Assert.Equal("3|3", await page.EvaluateAsync<string>("() => document.activeElement.getAttribute('aria-rowindex') + '|' + document.activeElement.getAttribute('aria-colindex')"));

        // The totals' centre zone moves with the header and the columns.
        await page.Locator(".blg-body-horizontal-scroll-viewport").EvaluateAsync("v => { v.scrollLeft = 150; }");
        await Assertions.Expect(page.Locator(".blg-totals-container")).ToHaveAttributeAsync("style", new Regex(@"translateX\(-150px\)"));
        Assert.Equal("OK", await page.EvaluateAsync<string>(@"() => {
            const left = selector => Math.round(document.querySelector(selector).getBoundingClientRect().left);
            const header = left('.blg-header-container:not(.blg-totals-container)'), totals = left('.blg-totals-container'), body = left('.blg-center-cols-container');
            return header === totals && totals === body ? 'OK' : JSON.stringify({ header, totals, body });
        }"));

        // Collapsing the panel gives its rows back; the totals follow the name filter.
        await toggles.Nth(1).ClickAsync();
        await Assertions.Expect(panel).ToHaveCountAsync(0);
        await page.Locator(".blg-pinned-left-header .blg-filter-cell input").FillAsync("son");
        await Assertions.Expect(leftTotal).ToHaveTextAsync(new Regex(@"^\s*n\s*16\s*$"));
        Assert.Empty(s.AppErrors);
    }

    // Not in the Blazor sample (ADR-0020).
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Page_sizes_change_the_rows_per_page_and_a_reload_shows_the_loading_status(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser);
        var page = s.Page;
        await Ready(page);
        await Assertions.Expect(page.Locator(".blg-grid-loading")).ToHaveCountAsync(0);
        var sizes = page.Locator(".dnet-paginator-page-size button");
        await Assertions.Expect(sizes).ToHaveTextAsync(new[] { "25", "50", "100" });
        await Assertions.Expect(sizes.Nth(2)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.Locator(".dnet-paginator-page-size")).ToHaveAttributeAsync("aria-label", "Rows per page");

        var range = page.Locator(".dnet-paginator-range-label");
        await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
        await Assertions.Expect(range).ToHaveTextAsync("1 - 100 of 119");
        await page.Locator(".dnet-paginator-navigation-next").ClickAsync();
        await Assertions.Expect(range).ToHaveTextAsync("101 - 119 of 119");

        // Another size goes back to the first page.
        await sizes.Nth(0).ClickAsync();
        await Assertions.Expect(range).ToHaveTextAsync("1 - 25 of 119");
        await Assertions.Expect(sizes.Nth(0)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(sizes.Nth(2)).ToHaveAttributeAsync("aria-pressed", "false");
        await Assertions.Expect(page.Locator(".dnet-paginator-page-input")).ToHaveValueAsync("1");
        // The buttons take no room from the range or the controls, whatever the theme's layout.
        Assert.Equal("OK", await page.EvaluateAsync<string>(@"() => {
            const box = selector => document.querySelector(selector).getBoundingClientRect();
            const apart = (a, b) => a.right <= b.left + 1 || b.right <= a.left + 1 || a.bottom <= b.top + 1 || b.bottom <= a.top + 1;
            const sizes = box('.dnet-paginator-page-size'), range = box('.dnet-paginator-range-label'), controls = box('.dnet-paginator .control-container'),
                input = box('.dnet-paginator-page-input');
            return sizes.width > 0 && apart(sizes, range) && apart(sizes, controls) && apart(sizes, input) ? 'OK' : JSON.stringify({ sizes, range, controls, input });
        }"));

        // Reload: the status shows over the rows, the grid is busy and the paginator waits; then the rows come back with the chosen size.
        await page.Locator("#totals-detail-toolbar button").First.ClickAsync();
        var status = page.Locator(".blg-grid-loading");
        await Assertions.Expect(status).ToHaveTextAsync("Loading…");
        await Assertions.Expect(page.Locator(".blg-center-cols-container")).ToHaveAttributeAsync("aria-busy", "true");
        await Assertions.Expect(sizes.Nth(1)).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator(".dnet-paginator-page-input")).ToBeDisabledAsync();
        await Assertions.Expect(status).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator(".blg-center-cols-container")).Not.ToHaveAttributeAsync("aria-busy", "true");
        await Assertions.Expect(range).ToHaveTextAsync("1 - 2 of 2");
        await Assertions.Expect(sizes.Nth(0)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(sizes.Nth(1)).ToBeEnabledAsync();
        Assert.Empty(s.AppErrors);
    }

    // Not in the Blazor sample (ADR-0021).
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Columns_resize_with_the_pointer_and_the_arrow_keys_within_their_bounds(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser, width: 1500);
        var page = s.Page;
        await Ready(page);
        var resized = page.Locator("#totals-detail-resized");
        var name = page.Locator(".blg-pinned-left-header [role=separator]");
        var age = page.Locator(".blg-header-container [role=separator][data-blg-column=Age]");
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-label", "Resize Name");
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-valuenow", "260");
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-valuemin", "180");
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-valuemax", "420");
        await Assertions.Expect(page.Locator("[role=separator][data-blg-column]")).ToHaveCountAsync(7);

        // The pinned column follows the pointer, outside the header and the grid too (the handle keeps it), up to its maximum.
        async Task<(float X, float Y)> Grip(ILocator handle)
        {
            var box = (await handle.BoundingBoxAsync())!;
            // The header cell shows the handle's first pixels; the rest is past the cell's edge.
            return (box.X + 1.5f, box.Y + box.Height / 2);
        }
        var (x, y) = await Grip(name);
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 40, y + 300, new() { Steps = 4 });
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-valuenow", "300");
        await Assertions.Expect(resized).ToHaveTextAsync("");
        Assert.Equal("300|300|300", await page.EvaluateAsync<string>(@"() => ['.blg-pinned-left-header', '.blg-pinned-left-cols-container', '.blg-totals-left']
            .map(selector => Math.round(document.querySelector(selector).getBoundingClientRect().width)).join('|')"));
        await page.Mouse.MoveAsync(x + 900, y + 300, new() { Steps = 4 });
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-valuenow", "420");
        await page.Mouse.UpAsync();
        await Assertions.Expect(resized).ToHaveTextAsync("Name: 420px");
        // Released, the handle no longer follows the mouse.
        await page.Mouse.MoveAsync(x, y);
        await Assertions.Expect(name).ToHaveAttributeAsync("aria-valuenow", "420");

        // A centre column that grows keeps the width it is given, narrower than it was drawn too; the header, the rows and the
        // totals stay aligned.
        (x, y) = await Grip(age);
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 500, y, new() { Steps = 4 });
        await page.Mouse.UpAsync();
        await Assertions.Expect(resized).ToHaveTextAsync("Age: 100px");
        Assert.Equal("OK", await page.EvaluateAsync<string>(@"() => {
            const lefts = selector => [...document.querySelectorAll(selector)].map(e => Math.round(e.getBoundingClientRect().left)).join(',');
            const header = lefts('.blg-header-container > [role=columnheader]'), rows = lefts('.blg-center-cols-container > [data-blg-row-index=""1""]'),
                totals = lefts('.blg-totals-container > *');
            const width = Math.round(document.querySelector('.blg-header-container [role=separator][data-blg-column=Age]').closest('.blg-header-cell').getBoundingClientRect().width);
            return header === rows && rows === totals && width === 100 ? 'OK' : JSON.stringify({ header, rows, totals, width });
        }"));

        // The arrow keys on a focused handle: 10 pixels, 50 with Shift, and nothing beyond a bound.
        await age.FocusAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(resized).ToHaveTextAsync("Age: 110px");
        await page.Keyboard.PressAsync("Shift+ArrowRight");
        await Assertions.Expect(resized).ToHaveTextAsync("Age: 160px");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await Assertions.Expect(resized).ToHaveTextAsync("Age: 100px");
        await Assertions.Expect(age).ToBeFocusedAsync();
        await Assertions.Expect(age).ToHaveAttributeAsync("aria-valuenow", "100");

        // A finger drags a handle as the mouse does.
        Assert.Equal("Name: 380px", await page.EvaluateAsync<string>(@"async () => {
            const handle = document.querySelector('.blg-pinned-left-header [role=separator]');
            const fire = (type, x) => handle.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 9, pointerType: 'touch', isPrimary: true, button: 0, clientX: x, clientY: 10 }));
            fire('pointerdown', 600);
            fire('pointermove', 560);
            await new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)));
            fire('pointerup', 560);
            await new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)));
            return document.querySelector('#totals-detail-resized').textContent;
        }"));
        Assert.Equal("none", await name.EvaluateAsync<string>("handle => getComputedStyle(handle).touchAction"));
        Assert.Empty(s.AppErrors);
    }

    // Not in the Blazor sample (ADR-0021).
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_arrow_keys_cross_the_zones_and_the_group_rows_and_scroll_to_the_cell(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        // Narrow enough for the centre columns to scroll, so only a window of them is mounted.
        await using var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser, width: 1000);
        var page = s.Page;
        await Ready(page);
        await Assertions.Expect(page.Locator("dnet-blgrid-behaviors")).ToHaveAttributeAsync("data-columns", "6");
        await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 119");

        // Where the focus is: zone, row and stop (a data cell's column, the group's button).
        const string where = @"() => {
            const element = document.activeElement, cell = element.closest('[data-blg-row-index]');
            if (!cell) return element.tagName;
            const zone = cell.parentElement.classList.contains('blg-pinned-left-cols-container') ? 'left' : 'centre';
            return zone + ' ' + cell.dataset.blgRowIndex + ' ' + (element === cell ? cell.getAttribute('aria-colindex') : 'group');
        }";
        await page.EvaluateAsync("window.blgFocus = " + where);
        async Task Press(string key, string expected)
        {
            await page.Keyboard.PressAsync(key);
            try
            {
                await page.WaitForFunctionAsync("expected => window.blgFocus() === expected", expected, new() { Timeout = 5_000 });
            }
            catch (TimeoutException)
            {
                Assert.Equal(expected, await page.EvaluateAsync<string>(where));
            }
        }

        // Left and Right cross from the centre to the pinned zone and back.
        await page.Locator(".blg-center-cols-container [role=gridcell][aria-rowindex='3'][aria-colindex='1']").ClickAsync();
        Assert.Equal("centre 3 1", await page.EvaluateAsync<string>(where));
        await Press("ArrowRight", "centre 3 2");
        await Press("ArrowLeft", "centre 3 1");
        await Press("ArrowLeft", "left 3 1");
        await Press("ArrowLeft", "left 3 1");
        await Press("ArrowDown", "left 4 1");
        await Press("ArrowRight", "centre 4 1");

        // End scrolls to the last column, which was not mounted, and Home comes back to the row's first cell.
        Assert.Equal(0, await page.Locator(".blg-center-cols-container [role=gridcell][aria-rowindex='4'][aria-colindex='6']").CountAsync());
        // The focused cell is inside the centre's view once the columns have moved. With a vertical scrollbar that takes room
        // (WebKit here), the horizontal one ends that much before the last column's edge.
        const string shown = @"() => {
            const cell = document.activeElement.getBoundingClientRect(), clip = document.querySelector('.blg-center-cols-clipper').getBoundingClientRect();
            const view = document.querySelector('.blg-viewport'), gutter = view.offsetWidth - view.clientWidth;
            return cell.width > 0 && cell.left >= clip.left - 1 && cell.right <= clip.right + gutter + 1;
        }";
        async Task Shown()
        {
            try
            {
                await page.WaitForFunctionAsync(shown, null, new() { Timeout = 5_000 });
            }
            catch (TimeoutException)
            {
                Assert.Fail(await page.EvaluateAsync<string>(@"() => {
                    const cell = document.activeElement.getBoundingClientRect(), clip = document.querySelector('.blg-center-cols-clipper'), bar = document.querySelector('.blg-body-horizontal-scroll-viewport');
                    return JSON.stringify({ cell, clip: clip.getBoundingClientRect(), clipWidth: clip.clientWidth, bar: [bar.scrollLeft, bar.scrollWidth, bar.clientWidth],
                        offset: [document.activeElement.offsetLeft, document.activeElement.offsetWidth, document.activeElement.offsetParent?.className],
                        transform: document.querySelector('.blg-center-cols-container').style.transform, view: document.querySelector('.blg-viewport').clientWidth + '/' + document.querySelector('.blg-viewport').offsetWidth });
                }"));
            }
        }
        await Press("End", "centre 4 6");
        await Shown();
        var scrolledToEnd = await page.Locator(".blg-body-horizontal-scroll-viewport").EvaluateAsync<double>("bar => bar.scrollLeft");
        Assert.True(scrolledToEnd > 0);
        await Press("ArrowLeft", "centre 4 5");
        await Shown();
        await Press("Home", "left 4 1");
        await Press("ArrowRight", "centre 4 1");
        await Shown();
        Assert.True(await page.Locator(".blg-body-horizontal-scroll-viewport").EvaluateAsync<double>("bar => bar.scrollLeft") < scrolledToEnd);

        // Up reaches the group's row: its button takes the focus, Left collapses the group and Right expands it again; Down
        // returns to the column the focus came from.
        await Press("ArrowRight", "centre 4 2");
        await Press("ArrowUp", "centre 3 2");
        await Press("ArrowUp", "centre 2 2");
        await Press("ArrowUp", "centre 1 group");
        await Assertions.Expect(page.Locator(":focus")).ToHaveAttributeAsync("aria-expanded", "true");
        await page.Keyboard.PressAsync("ArrowLeft");
        await Assertions.Expect(page.Locator(":focus")).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 2 of 2");
        await page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(page.Locator(":focus")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 119");
        await Press("ArrowDown", "centre 2 2");

        // Ctrl+End goes to the last cell of the last row, PageUp a page of rows above it, and Ctrl+Home back to the first row.
        await Press("Control+End", "centre 100 6");
        await page.WaitForFunctionAsync(@"() => {
            const cell = document.activeElement.getBoundingClientRect(), view = document.querySelector('.blg-viewport').getBoundingClientRect();
            return cell.height > 0 && cell.top >= view.top - 1 && cell.bottom <= view.bottom + 1;
        }", null, new() { Timeout = 5_000 });
        await Press("PageUp", await page.EvaluateAsync<string>(@"() => {
            const view = document.querySelector('.blg-viewport');
            return 'centre ' + (100 - Math.max(1, Math.floor(view.clientHeight / 48) - 1)) + ' 6';
        }"));
        await Press("Control+Home", "centre 1 group");
        await Assertions.Expect(page.Locator(".blg-viewport")).ToHaveJSPropertyAsync("scrollTop", 0);
        // One data cell is the grid's tab stop.
        await Assertions.Expect(page.Locator(".blg-viewport [role=gridcell][tabindex='0']")).ToHaveCountAsync(1);
        Assert.Empty(s.AppErrors);
    }

    // ADR-0022: options Dnet.Blazor declares and does not use, localized booleans and partly selected groups.
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Booleans_are_localized_rows_without_an_age_sort_last_and_a_group_shows_a_partial_selection(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using (var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "es", browserName: browser, width: 1600))
        {
            var page = s.Page;
            await Ready(page);
            // The column declared without a width takes the grid's.
            await Assertions.Expect(page.Locator(".blg-header-container:not(.blg-totals-container)")).ToHaveAttributeAsync("style", new Regex(@"minmax\(150px, 1fr\)"));
            await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
            var active = page.Locator(".blg-center-cols-container [role=gridcell][tabindex][aria-colindex='6']");
            await Assertions.Expect(active.First).ToHaveTextAsync(new Regex("^(Verdadero|Falso)$"));
            var range = page.Locator(".dnet-paginator-range-label");
            await Assertions.Expect(range).ToHaveTextAsync("1 - 100 de 119");

            // The filter field takes the word the cells show.
            var filter = page.Locator(".blg-header-container .blg-filter-cell input[aria-label='Filtrar Activo']");
            await filter.FillAsync("fal");
            await Assertions.Expect(range).Not.ToHaveTextAsync("1 - 100 de 119");
            Assert.Equal("Falso", await page.EvaluateAsync<string>(@"() => [...new Set([...document.querySelectorAll(
                '.blg-center-cols-container [role=gridcell][tabindex][aria-colindex=""6""]')].map(cell => cell.textContent.trim()))].join('|')"));
            await filter.FillAsync("");
            await Assertions.Expect(range).ToHaveTextAsync("1 - 100 de 119");

            // Ascending, the two rows without an age come after the others: the first rows have one, the last two do not.
            await page.Locator(".blg-header-container [aria-label='Ordenar por Edad']").ClickAsync();
            var ages = page.Locator(".blg-center-cols-container [role=gridcell][tabindex][aria-colindex='2']");
            await Assertions.Expect(ages.First).ToHaveTextAsync(new Regex(@"^\d+$"));
            await page.Locator(".dnet-paginator-navigation-next").ClickAsync();
            await Assertions.Expect(range).ToHaveTextAsync("101 - 119 de 119");
            await Assertions.Expect(ages.Last).ToHaveTextAsync("");
            Assert.Equal("|", await page.EvaluateAsync<string>(@"() => [...document.querySelectorAll(
                '.blg-center-cols-container [role=gridcell][tabindex][aria-colindex=""2""]')].slice(-2).map(cell => cell.textContent.trim()).join('|')"));
            Assert.Empty(s.AppErrors);
        }

        // The Blazor sample's complex grid, grouped: a group's checkbox shows that only some of its rows are selected.
        await using (var s = await Showcase.OpenAsync("/BlGrid", lang: "en", browserName: browser, width: 1600))
        {
            var page = s.Page;
            await Ready(page);
            await page.Locator(".blg-header [aria-label='Group by EyeColor']").ClickAsync();
            await Assertions.Expect(page.Locator(".blg-center-cols-container .blg-tree-group-content").First).ToBeVisibleAsync();
            // The sample repeats its rows at random and disables the active ones: the first group with two rows to select.
            var pick = await page.EvaluateAsync<int[]>(@"() => {
                const center = document.querySelector('.blg-center-cols-container');
                const indexes = [...new Set([...center.querySelectorAll('[data-blg-row-index]')].map(cell => Number(cell.dataset.blgRowIndex)))].sort((a, b) => a - b);
                let group = 0, rows = [];
                for (const index of indexes) {
                    const isGroup = !!center.querySelector(`[data-blg-row-index=""${index}""] .blg-tree-group-content`);
                    if (isGroup) {
                        if (rows.length >= 2) break;
                        group = index;
                        rows = [];
                    } else if (center.querySelector(`[data-blg-row-index=""${index}""] > input[type=checkbox]`)) {
                        rows.push(index);
                    }
                }
                return rows.length >= 2 ? [group, rows[0]] : [];
            }");
            Assert.Equal(2, pick.Length);
            var group = page.Locator($".blg-center-cols-container [data-blg-row-index='{pick[0]}'] > input[type=checkbox]");
            await Assertions.Expect(group).ToHaveCountAsync(1);
            const string state = @"box => (box.checked ? 'checked' : 'empty') + (box.indeterminate ? ' mixed' : '') + (getComputedStyle(box).backgroundSize === '10px 2px' ? ' dash' : '')";
            Assert.Equal("empty", await group.EvaluateAsync<string>(state));
            Assert.Null(await group.GetAttributeAsync("style"));

            await page.Locator($".blg-center-cols-container [data-blg-row-index='{pick[1]}'] > input[type=checkbox]").ClickAsync();
            await Assertions.Expect(group).ToHaveJSPropertyAsync("indeterminate", true);
            Assert.Equal("empty mixed dash", await group.EvaluateAsync<string>(state));
            // Its own click selects every row of the group: checked, and no longer partial.
            await group.ClickAsync();
            await Assertions.Expect(group).ToHaveJSPropertyAsync("indeterminate", false);
            Assert.Equal("checked", await group.EvaluateAsync<string>(state));
            Assert.Null(await group.GetAttributeAsync("style"));
            Assert.Empty(s.AppErrors);
        }
    }

    // Not in the Blazor sample (ADR-0023).
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_page_reads_the_grouped_columns_from_the_search_model(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser);
        var page = s.Page;
        await Ready(page);
        var toolbar = page.Locator("#totals-detail-toolbar button");
        // No maximize button on this page.
        await Assertions.Expect(page.Locator(".blg-arcadia-theme")).Not.ToHaveClassAsync(new Regex("blg-grid-maximizable"));
        await Assertions.Expect(page.Locator(".blg-maximize-button")).ToHaveCountAsync(0);

        // The search model lists the grouped columns, and follows the header's group button.
        var groups = page.Locator("#totals-detail-groups");
        await toolbar.Nth(1).ClickAsync();
        await Assertions.Expect(groups).ToHaveTextAsync("Gender");
        await page.Locator(".blg-header [aria-label='Ungroup by Gender']").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 217");
        await toolbar.Nth(1).ClickAsync();
        await Assertions.Expect(groups).ToHaveTextAsync("");
        await page.Locator(".blg-header [aria-label='Group by Gender']").ClickAsync();
        await Assertions.Expect(page.Locator(".blg-header [aria-label='Ungroup by Gender']")).ToHaveCountAsync(1);
        await toolbar.Nth(1).ClickAsync();
        await Assertions.Expect(groups).ToHaveTextAsync("Gender");
        Assert.Empty(s.AppErrors);
    }

    // The maximize button (GridOptions.EnableMaximize), on a demo that keeps it: the grid fills the window, and Escape or the
    // button brings it back. Dnet.Blazor's sample shows it on its complex grid.
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task A_grid_with_the_maximize_button_fills_the_window_and_Escape_restores_it(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/MillionRowsExample", lang: "en", browserName: browser);
        var page = s.Page;
        await Assertions.Expect(page.Locator("#million-rows-grid-host [role='gridcell']").First).ToBeVisibleAsync();
        var grid = page.Locator("#million-rows-grid-host .blg-arcadia-theme");
        var button = page.Locator("#million-rows-grid-host .blg-maximize-button");
        await Assertions.Expect(grid).ToHaveClassAsync(new Regex(@"blg-grid-maximizable$"));
        await Assertions.Expect(button).ToHaveAttributeAsync("aria-label", "Maximize table");
        await button.ClickAsync();
        await Assertions.Expect(grid).ToHaveClassAsync(new Regex(@"blg-grid-maximized$"));
        await Assertions.Expect(button).ToHaveAttributeAsync("aria-label", "Restore table");
        Assert.True(await grid.EvaluateAsync<bool>("grid => { const box = grid.getBoundingClientRect(); return box.width >= innerWidth - 1 && box.height >= innerHeight - 1; }"));
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(grid).ToHaveClassAsync(new Regex(@"blg-grid-maximizable$"));
        await button.ClickAsync();
        await Assertions.Expect(grid).ToHaveClassAsync(new Regex(@"blg-grid-maximized$"));
        await button.ClickAsync();
        await Assertions.Expect(grid).ToHaveClassAsync(new Regex(@"blg-grid-maximizable$"));
        Assert.Empty(s.AppErrors);
    }

    // WebKit does not reserve the rows' vertical scrollbar in the header, the totals and the horizontal scrollbar's row
    // (scrollbar-gutter on a box that does not scroll): the behaviour element gives them that room.
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_header_and_the_last_column_account_for_the_rows_vertical_scrollbar(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser, width: 2100);
        var page = s.Page;
        await Ready(page);
        // Very wide, with the groups collapsed: the centre's two rows need less room than they have. The pinned zone of the
        // rows keeps its column's width, as the header's does, so the centre's cells stay under their headers (the stylesheet
        // lets the rows' pinned zones grow into that room).
        Assert.Equal("OK", await page.EvaluateAsync<string>(@"() => {
            const box = selector => document.querySelector(selector).getBoundingClientRect();
            const lefts = selector => [...document.querySelectorAll(selector)].map(element => Math.round(element.getBoundingClientRect().left)).join(',');
            const header = box('.blg-pinned-left-header'), rows = box('.blg-pinned-left-cols-container');
            const columns = lefts('.blg-header-container:not(.blg-totals-container) > [role=columnheader]'), cells = lefts('.blg-center-cols-container > [data-blg-row-index=""1""]');
            return Math.round(header.width) === 260 && Math.round(rows.width) === 260 && columns === cells
                ? 'OK' : JSON.stringify({ header: header.width, rows: rows.width, columns, cells });
        }"));

        await page.SetViewportSizeAsync(1700, 900);
        await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 119");

        // Wide: the columns grow, and the header's and the totals' are drawn over the rows' whatever the scrollbar takes.
        const string aligned = @"() => {
            const lefts = selector => [...document.querySelectorAll(selector)].map(element => Math.round(element.getBoundingClientRect().left)).join(',');
            const view = document.querySelector('.blg-viewport');
            const header = lefts('.blg-header-container:not(.blg-totals-container) > [role=columnheader]'), rows = lefts('.blg-center-cols-container > [data-blg-row-index=""2""]'),
                totals = lefts('.blg-totals-container > *');
            const widths = ['.blg-header-viewport', '.blg-center-cols-clipper', '.blg-body-horizontal-scroll-viewport'].map(selector => document.querySelector(selector).clientWidth);
            const scrolls = view.scrollHeight > view.clientHeight;
            return scrolls && header === rows && rows === totals && widths[0] === widths[1] && widths[1] === widths[2]
                ? 'OK' : JSON.stringify({ scrolls, header, rows, totals, widths, gutter: view.offsetWidth - view.clientWidth });
        }";
        Assert.Equal("OK", await page.EvaluateAsync<string>(aligned));

        // Narrow: the horizontal scrollbar's end shows the last column's edge.
        await page.SetViewportSizeAsync(1000, 900);
        await Assertions.Expect(page.Locator("dnet-blgrid-behaviors")).ToHaveAttributeAsync("data-columns", "6");
        await page.Locator(".blg-body-horizontal-scroll-viewport").EvaluateAsync("bar => { bar.scrollLeft = bar.scrollWidth; }");
        var lastCell = page.Locator(".blg-center-cols-container [role=gridcell][tabindex][aria-colindex='6']").First;
        await lastCell.WaitForAsync(new() { State = WaitForSelectorState.Attached });
        await page.WaitForFunctionAsync(@"() => {
            const cell = document.querySelector('.blg-center-cols-container [role=gridcell][tabindex][aria-colindex=""6""]');
            const clip = document.querySelector('.blg-center-cols-clipper').getBoundingClientRect();
            return !!cell && Math.abs(cell.getBoundingClientRect().right - clip.right) <= 1;
        }", null, new() { Timeout = 5_000 });
        Assert.Equal("OK", await page.EvaluateAsync<string>(@"() => {
            const edge = selector => Math.round([...document.querySelectorAll(selector)].pop().getBoundingClientRect().right);
            const header = edge('.blg-header-container:not(.blg-totals-container) > [role=columnheader]'), cell = edge('.blg-center-cols-container > [data-blg-row-index=""2""]'),
                totals = edge('.blg-totals-container > *');
            return Math.abs(header - cell) <= 1 && Math.abs(totals - cell) <= 1 ? 'OK' : JSON.stringify({ header, cell, totals });
        }"));
        Assert.Empty(s.AppErrors);
    }

    // Dnet.Blazor cuts the pages after a select-all from another list of rows, a row off.
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_pages_after_select_all_show_the_same_rows(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        // The Blazor sample's complex grid: a header checkbox, pages of a hundred rows and rows that cannot be selected.
        await using var s = await Showcase.OpenAsync("/BlGrid", lang: "en", browserName: browser);
        var page = s.Page;
        await Ready(page);
        var range = page.Locator(".dnet-paginator-range-label");
        var first = await range.TextContentAsync();
        async Task<string> SecondPage()
        {
            await page.Locator(".dnet-paginator-navigation-next").ClickAsync();
            await Assertions.Expect(range).Not.ToHaveTextAsync(first!);
            var rows = await page.EvaluateAsync<string>(@"() => [...document.querySelectorAll('.blg-center-cols-container [role=gridcell][aria-colindex=""1""]')]
                .slice(0, 5).map(cell => cell.getAttribute('aria-rowindex') + ':' + cell.textContent.trim()).join('|')");
            var label = await range.TextContentAsync();
            await page.Locator(".dnet-paginator-navigation-previous").ClickAsync();
            await Assertions.Expect(range).ToHaveTextAsync(first!);
            return label + " " + rows;
        }

        var before = await SecondPage();
        await page.Locator(".blg-header-container input[type=checkbox]").ClickAsync();
        await Assertions.Expect(page.Locator(".blg-center-cols-container [role=gridcell][aria-selected=true]").First).ToBeAttachedAsync();
        Assert.Equal(before, await SecondPage());
        await page.Locator(".blg-header-container input[type=checkbox]").ClickAsync();
        await Assertions.Expect(page.Locator(".blg-center-cols-container [role=gridcell][aria-selected=true]")).ToHaveCountAsync(0);
        Assert.Equal(before, await SecondPage());
        Assert.Empty(s.AppErrors);
    }

    // ADR-0024: the modern theme's grid takes DnetAngular's look, from a stylesheet of the port's own; no other theme changes.
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_modern_themes_grid_draws_header_rows_and_totals_as_cards(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        const string look = @"() => {
            const grid = document.querySelector('.blg-arcadia-theme');
            const style = (selector, property) => { const element = grid.querySelector(selector); return element ? getComputedStyle(element)[property] : 'none'; };
            const box = selector => grid.querySelector(selector).getBoundingClientRect();
            const headerCell = '.blg-pinned-left-header > .blg-header-cell', rowCell = '.blg-pinned-left-cols-container > [data-blg-row-index=""1""]';
            return JSON.stringify({
                rowGap: Math.round(box('.blg-pinned-left-cols-container > [data-blg-row-index=""2""]').top - box(rowCell).bottom),
                rowRadius: style(rowCell, 'borderTopLeftRadius'),
                rowBorder: style(rowCell, 'borderTopWidth') + ' ' + style(rowCell, 'borderTopStyle'),
                rowShadow: style(rowCell, 'boxShadow') !== 'none',
                headerRadius: style(headerCell, 'borderTopLeftRadius'),
                headerCard: Math.round(box(headerCell).height),
                headerIsBand: style(headerCell, 'backgroundColor') !== style(rowCell, 'backgroundColor'),
                headerWeight: style(headerCell, 'fontWeight'),
                filterRow: Math.round(box('.blg-pinned-left-header > .blg-filter-cell').height),
                totalsRadius: style('.blg-totals-left > .blg-totals-cell', 'borderTopLeftRadius'),
                sizes: style('.dnet-paginator-page-size', 'borderTopLeftRadius') !== '0px',
            });
        }";
        await using (var s = await Showcase.OpenAsync("/TotalsAndDetailExample", theme: "modern", lang: "en", browserName: browser, width: 1500))
        {
            var page = s.Page;
            await Ready(page);
            await Assertions.Expect(page.Locator("link[href$='styles/netwasm/modern-grid.css']")).ToHaveCountAsync(1);
            await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
            await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 119");
            // Rows of 48 with a gap of 8: cards of 40, round at the ends, with a border and a shadow. The header (60) and the
            // filter row are cards too, in a band of their own, and so are the totals.
            Assert.Equal("{\"rowGap\":8,\"rowRadius\":\"12px\",\"rowBorder\":\"1px solid\",\"rowShadow\":true,\"headerRadius\":\"12px\",\"headerCard\":52,"
                + "\"headerIsBand\":true,\"headerWeight\":\"600\",\"filterRow\":50,\"totalsRadius\":\"12px\",\"sizes\":true}", await page.EvaluateAsync<string>(look));

            // A group row with summaries is one card: the last cell of the row closes it, not the group's own cell.
            Assert.Equal("0px|12px", await page.EvaluateAsync<string>(@"() => {
                const cells = [...document.querySelectorAll('.blg-center-cols-container > [data-blg-row-index=""1""]')];
                return getComputedStyle(cells[0]).borderTopRightRadius + '|' + getComputedStyle(cells[cells.length - 1]).borderTopRightRadius;
            }"));

            // A hovered row changes its outline and its shadow (a real pointer: a shadow WebKit could not resolve once hung
            // the page here); the header, the rows and the totals stay one width.
            const string hovered = ".blg-center-cols-container [role=gridcell][aria-rowindex='3'][aria-colindex='1']";
            var idle = await page.Locator(hovered).EvaluateAsync<string>("cell => getComputedStyle(cell).borderTopColor + ' ' + getComputedStyle(cell).boxShadow");
            await page.Locator(hovered).HoverAsync();
            await Assertions.Expect(page.Locator(hovered)).ToHaveClassAsync(new Regex("blg-hover-class"));
            await page.WaitForFunctionAsync(@"([selector, idle]) => { const style = getComputedStyle(document.querySelector(selector));
                return style.borderTopColor + ' ' + style.boxShadow !== idle; }", new[] { hovered, idle }, new() { Timeout = 5_000 });
            await page.Locator(hovered).ClickAsync();
            await Assertions.Expect(page.Locator(hovered)).ToHaveClassAsync(new Regex("blg-row-clicked"));
            Assert.Equal("OK", await page.EvaluateAsync<string>(@"() => {
                const lefts = selector => [...document.querySelectorAll(selector)].map(element => Math.round(element.getBoundingClientRect().left)).join(',');
                const header = lefts('.blg-header-container:not(.blg-totals-container) > [role=columnheader]'), rows = lefts('.blg-center-cols-container > [data-blg-row-index=""2""]'),
                    totals = lefts('.blg-totals-container > *');
                const widths = ['.blg-header-viewport', '.blg-center-cols-clipper', '.blg-body-horizontal-scroll-viewport'].map(selector => document.querySelector(selector).clientWidth);
                return header === rows && rows === totals && widths[0] === widths[1] && widths[1] === widths[2] ? 'OK' : JSON.stringify({ header, rows, totals, widths });
            }"));
            Assert.Empty(s.AppErrors);
        }

        // The default theme is the continuous table, as before.
        await using (var s = await Showcase.OpenAsync("/TotalsAndDetailExample", lang: "en", browserName: browser, width: 1500))
        {
            var page = s.Page;
            await Ready(page);
            await page.Locator(".blg-center-cols-container .blg-tree-toggle").First.ClickAsync();
            await Assertions.Expect(page.Locator(".dnet-paginator-range-label")).ToHaveTextAsync("1 - 100 of 119");
            var plain = await page.EvaluateAsync<string>(look);
            Assert.Contains("\"rowGap\":0,\"rowRadius\":\"0px\"", plain);
            Assert.Contains("\"headerRadius\":\"0px\",\"headerCard\":60", plain);
            Assert.Contains("\"totalsRadius\":\"0px\",\"sizes\":false", plain);
        }
    }

    // Not in the Blazor sample (ADR-0021): a million rows and twenty columns, of which a window is mounted.
    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task The_keys_reach_rows_and_columns_that_are_not_mounted(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/BlGrid/performance/1000000x20", lang: "en", browserName: browser, readySelector: "[role=gridcell]");
        var page = s.Page;
        await Assertions.Expect(page.Locator("dnet-blgrid-behaviors")).ToHaveAttributeAsync("data-columns", "20");
        // The focused cell, "row:column", once it is inside the rows' viewport and the centre's view.
        const string focused = @"() => {
            const cell = document.activeElement;
            if (!cell.matches('[role=gridcell]')) return cell.tagName;
            const box = cell.getBoundingClientRect(), view = document.querySelector('.blg-viewport'), rows = view.getBoundingClientRect(),
                clip = document.querySelector('.blg-center-cols-clipper').getBoundingClientRect(), gutter = view.offsetWidth - view.clientWidth;
            const shown = box.top >= rows.top - 1 && box.bottom <= rows.bottom + 1 && box.left >= clip.left - 1 && box.right <= clip.right + gutter + 1;
            return cell.getAttribute('aria-rowindex') + ':' + cell.getAttribute('aria-colindex') + (shown ? '' : ' hidden');
        }";
        await page.EvaluateAsync("window.blgFocus = " + focused);
        async Task Press(string key, string expected)
        {
            await page.Keyboard.PressAsync(key);
            try
            {
                await page.WaitForFunctionAsync("expected => window.blgFocus() === expected", expected, new() { Timeout = 5_000 });
            }
            catch (TimeoutException)
            {
                Assert.Equal(expected, await page.EvaluateAsync<string>(focused));
            }
        }
        Task<int> Count(string selector) => page.Locator(".blg-center-cols-container " + selector).CountAsync();

        await page.Locator(".blg-center-cols-container [role=gridcell][aria-rowindex='2'][aria-colindex='2']").ClickAsync();
        var pageRows = await page.EvaluateAsync<int>("() => Math.max(1, Math.floor(document.querySelector('.blg-viewport').clientHeight / 40) - 1)");
        Assert.True(pageRows > 2);

        // The last column and the last row are far from the mounted window.
        Assert.Equal(0, await Count("[role=gridcell][aria-colindex='20']"));
        await Press("End", "2:20");
        Assert.Equal(0, await Count("[role=gridcell][aria-colindex='1']"));
        await Press("ArrowLeft", "2:19");
        await Press("Home", "2:1");
        await Press("PageDown", (2 + pageRows) + ":1");
        await Press("PageDown", (2 + 2 * pageRows) + ":1");
        await Press("PageUp", (2 + pageRows) + ":1");

        Assert.Equal(0, await Count("[aria-rowindex='1000000']"));
        await Press("Control+End", "1000000:20");
        await Assertions.Expect(page.Locator(":focus")).ToHaveTextAsync(new Regex(@"\S"));
        await Press("ArrowUp", "999999:20");
        await Press("PageUp", (999999 - pageRows) + ":20");
        Assert.Equal(0, await Count("[aria-rowindex='1']"));
        await Press("Control+Home", "1:1");
        await Press("ArrowDown", "2:1");
        await Press("ArrowRight", "2:2");
        await Assertions.Expect(page.Locator(".blg-viewport [role=gridcell][tabindex='0']")).ToHaveCountAsync(1);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Million_rows_demo_mounts_jumps_to_end_and_updates_1000_rows()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/MillionRowsExample", lang: "en");
        var page = s.Page;
        await Assertions.Expect(page.Locator("#million-rows-grid-host [role='gridcell']").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#million-rows-grid-host")).ToContainTextAsync("EMP-000001");
        await Assertions.Expect(page.Locator("#demo-million-rows")).ToContainTextAsync("gen ");

        await page.ClickAsync("#million-update-1k");
        await Assertions.Expect(page.Locator("#demo-million-rows")).ToContainTextAsync("1,000 rows updated");
        // Scroll horizontally so Salary (col 9) enters the viewport and verify Row #1 updated from 42013 to 42138.5.
        await page.Locator("#million-rows-grid-host .blg-body-horizontal-scroll-viewport").EvaluateAsync("v => { v.scrollLeft = 1400; }");
        await Assertions.Expect(page.Locator("#million-rows-grid-host")).ToContainTextAsync("42138.5");
        await page.Locator("#million-rows-grid-host .blg-body-horizontal-scroll-viewport").EvaluateAsync("v => { v.scrollLeft = 0; }");

        await page.ClickAsync("#million-jump-end");
        await Assertions.Expect(page.Locator("#million-rows-grid-host")).ToContainTextAsync("EMP-1000000");
        await Assertions.Expect(page.Locator("#demo-million-rows")).ToContainTextAsync("Jump to row #1,000,000");

        // Verify simple search inputs exist with comfortable typing width and group icons fit inside their header cells.
        var filterInputs = page.Locator("#million-rows-grid-host .blg-filter-cell input");
        await Assertions.Expect(filterInputs).ToHaveCountAsync(20);
        var millionLayoutReport = await page.EvaluateAsync<string>(@"() => {
            const inputs = Array.from(document.querySelectorAll('#million-rows-grid-host .blg-filter-cell input'));
            const inputWidths = inputs.map(i => Math.round(i.getBoundingClientRect().width));
            const groupIcons = Array.from(document.querySelectorAll('#million-rows-grid-host .blg-icon-radio-button-off, #million-rows-grid-host .blg-icon-radio-button-on'));
            const badGroups = groupIcons.map(icon => {
                const cell = icon.closest('.blg-header-cell');
                const ir = icon.getBoundingClientRect();
                const cr = cell ? cell.getBoundingClientRect() : { right: 0 };
                return { w: Math.round(ir.width), h: Math.round(ir.height), overflow: Math.round(ir.right - cr.right) };
            }).filter(g => g.w < 12 || g.h < 12 || g.overflow > 1);
            const minW = Math.min(...inputWidths);
            return (inputs.length === 20 && minW >= 70 && groupIcons.length === 4 && badGroups.length === 0)
                ? 'OK'
                : JSON.stringify({ inputCount: inputs.length, minW, inputWidths, groupCount: groupIcons.length, badGroups });
        }");
        Assert.Equal("OK", millionLayoutReport);

        await filterInputs.Nth(0).FillAsync("999999");
        await Assertions.Expect(page.Locator("#million-rows-grid-host")).ToContainTextAsync("EMP-999999");
        await filterInputs.Nth(0).FillAsync("");

        // Filter to a single row (data index 41, view index 0) and verify "Update 1,000 rows" updates that exact visible row.
        await filterInputs.Nth(17).FillAsync("emp-000042@datalnet.demo");
        await Assertions.Expect(page.Locator("#million-rows-grid-host")).ToContainTextAsync("EMP-000042");
        await page.ClickAsync("#million-update-1k");
        await Assertions.Expect(page.Locator("#demo-million-rows")).ToContainTextAsync("1 row updated");
        await filterInputs.Nth(17).FillAsync("");

        // Decimal filter on Salary (row #2 starts at 49932.01 and becomes 50057.51 after the +125.50 batch update).
        await filterInputs.Nth(8).FillAsync("50057.51");
        await Assertions.Expect(page.Locator("#million-rows-grid-host")).ToContainTextAsync("EMP-000002");
        await filterInputs.Nth(8).FillAsync("");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Live_120fps_demo_streams_updates_and_pauses_cleanly()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Live120FpsExample", lang: "en");
        var page = s.Page;
        await Assertions.Expect(page.Locator("#live-120fps-grid-host [role='gridcell']").First).ToBeVisibleAsync();

        // Wait for real requestAnimationFrame telemetry windows to advance.
        await page.WaitForFunctionAsync("() => Number(document.getElementById('live-frames-counter')?.textContent || '0') > 5");
        var liveLayoutReport = await page.EvaluateAsync<string>(@"() => {
            const inputs = Array.from(document.querySelectorAll('#live-120fps-grid-host .blg-filter-cell input'));
            const inputWidths = inputs.map(i => Math.round(i.getBoundingClientRect().width));
            const groupIcons = Array.from(document.querySelectorAll('#live-120fps-grid-host .blg-icon-radio-button-off, #live-120fps-grid-host .blg-icon-radio-button-on'));
            const badGroups = groupIcons.map(icon => {
                const cell = icon.closest('.blg-header-cell');
                const ir = icon.getBoundingClientRect();
                const cr = cell ? cell.getBoundingClientRect() : { right: 0 };
                return { w: Math.round(ir.width), h: Math.round(ir.height), overflow: Math.round(ir.right - cr.right) };
            }).filter(g => g.w < 12 || g.h < 12 || g.overflow > 1);
            const minW = Math.min(...inputWidths);
            return (inputs.length === 12 && minW >= 70 && groupIcons.length === 2 && badGroups.length === 0)
                ? 'OK'
                : JSON.stringify({ inputCount: inputs.length, minW, inputWidths, groupCount: groupIcons.length, badGroups });
        }");
        Assert.Equal("OK", liveLayoutReport);
        var fpsText = await page.Locator("#live-fps-value").TextContentAsync();
        Assert.True(double.TryParse(fpsText, System.Globalization.CultureInfo.InvariantCulture, out var fpsValue) && fpsValue > 0,
            $"Expected positive live FPS, got '{fpsText}'.");

        // Scroll past the top overscan (15 rows) and horizontally to Ticks (col 12), then verify BOTH the top-most and
        // bottom-most viewport-visible rows increment on nearly every frame (not just eventually via the ~200-frame background stride).
        await page.Locator("#live-120fps-grid-host .blg-body-horizontal-scroll-viewport").EvaluateAsync("v => { v.scrollLeft = v.scrollWidth; }");
        await page.Locator("#live-120fps-grid-host .blg-viewport").EvaluateAsync("vp => { vp.scrollTop = 2500; }");
        await page.WaitForFunctionAsync(@"() => {
            const vp = document.querySelector('#live-120fps-grid-host .blg-viewport');
            if (!vp) return false;
            const vpRect = vp.getBoundingClientRect();
            const visible = Array.from(document.querySelectorAll('#live-120fps-grid-host .blg-center-cols-container [role=""gridcell""][aria-colindex=""12""]'))
                .filter(c => {
                    const r = c.getBoundingClientRect();
                    return r.bottom > vpRect.top + 4 && r.top < vpRect.bottom - 4;
                });
            return visible.length >= 5 && Number(visible[0].dataset.blgRowIndex || '0') >= 50;
        }");
        var visibleTickReport = await page.EvaluateAsync<string>(@"async () => {
            const getVisible = () => {
                const vp = document.querySelector('#live-120fps-grid-host .blg-viewport');
                const vpRect = vp.getBoundingClientRect();
                return Array.from(document.querySelectorAll('#live-120fps-grid-host .blg-center-cols-container [role=""gridcell""][aria-colindex=""12""]'))
                    .filter(c => {
                        const r = c.getBoundingClientRect();
                        return r.bottom > vpRect.top + 4 && r.top < vpRect.bottom - 4;
                    });
            };
            const before = getVisible();
            const firstId = before[0].dataset.blgRowId;
            const lastId = before[before.length - 1].dataset.blgRowId;
            const firstBefore = Number(before[0].textContent?.trim() || '0');
            const lastBefore = Number(before[before.length - 1].textContent?.trim() || '0');
            for (let i = 0; i < 8; i++) {
                await new Promise(resolve => requestAnimationFrame(resolve));
            }
            const readById = id => {
                const el = document.querySelector(`#live-120fps-grid-host .blg-center-cols-container [role=""gridcell""][aria-colindex=""12""][data-blg-row-id=""${id}""]`);
                return el ? Number(el.textContent?.trim() || '0') : -1;
            };
            const firstDelta = readById(firstId) - firstBefore;
            const lastDelta = readById(lastId) - lastBefore;
            return (firstDelta >= 4 && lastDelta >= 4)
                ? 'OK'
                : JSON.stringify({ firstId, lastId, firstBefore, lastBefore, firstDelta, lastDelta, visibleCount: before.length });
        }");
        Assert.Equal("OK", visibleTickReport);
        await page.Locator("#live-120fps-grid-host .blg-body-horizontal-scroll-viewport").EvaluateAsync("v => { v.scrollLeft = 0; }");

        // Exercise the async fallback rebuild path (10k rows + active sort + 5,000-row burst > 10% threshold) and let frames settle with 0 console errors.
        await page.ClickAsync("#live-rows-10k");
        await Assertions.Expect(page.Locator("#live-rows-10k")).ToHaveClassAsync(new Regex("active"));
        await page.Locator("#live-120fps-grid-host .blg-header-sort-button").First.ClickAsync();
        await page.ClickAsync("#live-load-500");
        await page.ClickAsync("#live-burst-btn");
        await page.EvaluateAsync("async () => { for (let i = 0; i < 6; i++) await new Promise(r => requestAnimationFrame(r)); }");
        await page.ClickAsync("#live-toggle-run");
        await Assertions.Expect(page.Locator("#live-toggle-run")).ToHaveTextAsync("Resume");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Trading_desk_demo_streams_renders_canvases_switches_symbol_and_executes_orders()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TradingDesk", lang: "en", width: 1440, height: 900);
        var page = s.Page;
        await Assertions.Expect(page.Locator("#td-grid-host [role='gridcell']").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#td-active-symbol")).ToHaveTextAsync("NVDA");

        // Wait for live requestAnimationFrame telemetry windows to advance.
        await page.WaitForFunctionAsync("() => Number(document.getElementById('td-frames-counter')?.textContent || '0') > 5");

        // Verify both candlestick and market depth canvases are sized and painted (non-blank).
        var canvasCheck = await page.EvaluateAsync<string>(@"() => {
            const check = id => {
                const c = document.getElementById(id);
                if (!c || c.width < 100 || c.height < 40) return { id, ok: false, w: c?.width || 0, h: c?.height || 0 };
                const ctx = c.getContext('2d');
                const data = ctx.getImageData(0, 0, c.width, c.height).data;
                const firstR = data[0], firstG = data[1], firstB = data[2];
                let distinct = 0;
                for (let i = 0; i < data.length; i += 16) {
                    if (data[i] !== firstR || data[i+1] !== firstG || data[i+2] !== firstB) { distinct++; if (distinct > 50) break; }
                }
                return { id, ok: distinct > 50, w: c.width, h: c.height, distinct };
            };
            const chart = check('td-chart-canvas');
            const depth = check('td-depth-canvas');
            return chart.ok && depth.ok ? 'OK' : JSON.stringify({ chart, depth });
        }");
        Assert.Equal("OK", canvasCheck);

        // Clicking AAPL row in the grid switches the active inspector ticker.
        await page.Locator("#td-grid-host [role='gridcell']", new() { HasTextString = "AAPL" }).First.ClickAsync();
        await Assertions.Expect(page.Locator("#td-active-symbol")).ToHaveTextAsync("AAPL");

        // Execute a BUY 100 mock order and verify position + toast feedback.
        await page.ClickAsync("#td-buy-btn");
        await Assertions.Expect(page.Locator("#td-active-pos")).ToContainTextAsync("+100 @ $");
        await Assertions.Expect(page.Locator(".dnet-toast-container").First).ToBeVisibleAsync();

        // Trigger Flash Crash shockwave and verify active status badge.
        await page.ClickAsync("#td-flash-crash");
        await Assertions.Expect(page.Locator("#td-status-badge")).ToContainTextAsync("FLASH CRASH");

        // Pause streaming cleanly.
        await page.ClickAsync("#td-toggle-run");
        await Assertions.Expect(page.Locator("#td-status-badge")).ToContainTextAsync("Paused");
        Assert.Empty(s.AppErrors);
    }
}
