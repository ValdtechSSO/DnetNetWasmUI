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
    public async Task The_complex_grid_maximizes_scrolls_and_hovers_rows(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        // The sample's home page sends the browser to /BlGrid.
        await using var s = await Showcase.OpenAsync("/", lang: "en", browserName: browser);
        var page = s.Page;
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("/BlGrid"));
        await Ready(page);
        var grid = page.Locator(".blg-arcadia-theme").First;
        await Assertions.Expect(grid).ToHaveClassAsync("blg-arcadia-theme cvs-bl-grid blg-grid-maximizable");
        await page.ClickAsync(".blg-maximize-button");
        await Assertions.Expect(grid).ToHaveClassAsync("blg-arcadia-theme cvs-bl-grid blg-grid-maximizable blg-grid-maximized");
        await Assertions.Expect(page.Locator(".blg-maximize-button")).ToHaveAttributeAsync("aria-label", "Restore table");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(grid).ToHaveClassAsync("blg-arcadia-theme cvs-bl-grid blg-grid-maximizable");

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
        await page.Locator("#totals-detail-toolbar button").ClickAsync();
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
