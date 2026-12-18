namespace Dnet.NetWasm.BrowserTests;

public sealed class GridVirtualScrollTests
{
    private static async Task InstallProbe(IPage page)
    {
        var path = Path.Combine(ShowcaseServer.FindRoot(), "tests/Dnet.NetWasm.BrowserTests/grid-virtual-scroll.js");
        await page.EvaluateAsync(await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Million_rows_reach_the_last_cell_and_filter_from_the_bottom()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/BlGrid/performance/1000000x20", lang: "en", readySelector: "[role=gridcell]");
        var page = s.Page;
        await InstallProbe(page);
        var uncovered = await page.EvaluateAsync<int>("""
            async () => {
                await view.frames(3);
                view.observe();
                let blanks = 0;
                for (const direction of [1, -1]) {
                    for (let i = 0; i < 60; i++) {
                        view.v.scrollBy(0, direction * 40);
                        await view.frames(1);
                        if (!view.top() || !view.bottom()) blanks++;
                    }
                }
                return blanks;
            }
            """);
        Assert.Equal(0, uncovered);
        Assert.False(await page.EvaluateAsync<bool>("view.trace.some(entry => entry.mounted > 1000)"));
        await page.EvaluateAsync("view.seek(1)");
        await page.WaitForFunctionAsync("view.bottom() === 1000000");
        var last = page.Locator("[aria-colindex='1'][aria-rowindex='1000000']");
        await Assertions.Expect(last).ToHaveTextAsync("Match 999999");
        await page.Locator(".blg-filter-cell input").FillAsync("Match");
        await page.WaitForFunctionAsync("view.grid.getAttribute('aria-rowcount') === '100000' && view.bottom() === 100000 && view.top() > 0");
        await Assertions.Expect(page.Locator("[aria-colindex='1'][aria-rowindex='100000']")).ToHaveTextAsync("Match 999999");
        await page.Locator(".blg-filter-cell input").FillAsync("");
        await page.WaitForFunctionAsync("view.grid.getAttribute('aria-rowcount') === '1000000' && view.bottom() === 1000000");
        await page.Locator("[role=columnheader][title=Company] button:has(.blg-icon-radio-button-off)").ClickAsync();
        await page.WaitForFunctionAsync("view.grid.getAttribute('aria-rowcount') === '10' && view.v.scrollTop <= 1");
        await Assertions.Expect(page.Locator(".blg-tree-group-content")).ToHaveCountAsync(10);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Dragging_the_native_thumb_moves_proportionally_even_for_a_small_delta()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/BlGrid/performance/10000", lang: "en", browserName: "chromium",
            readySelector: "[role=gridcell]", nativeScrollbars: true);
        var page = s.Page;
        await InstallProbe(page);
        await page.AddStyleTagAsync(new() { Content = """
            .blg-viewport::-webkit-scrollbar { width: 16px }
            .blg-viewport::-webkit-scrollbar-thumb { background: #777; min-height: 20px }
            """ });
        await page.EvaluateAsync("document.querySelector('dnet-blgrid-behaviors').dataset.surfaceLimit = '40000'");
        await page.WaitForFunctionAsync("Math.abs(view.v.scrollHeight - 40000) <= 1");
        await page.EvaluateAsync("view.seek(0.5)");
        await page.WaitForFunctionAsync("Math.abs(view.top() - 4996) <= 2");
        var pos = await page.EvaluateAsync<float[]>("""
            () => {
                const r = view.v.getBoundingClientRect();
                return [r.right - 8, r.top + view.v.clientHeight / 2, view.v.scrollTop];
            }
            """);
        await page.EvaluateAsync("view.frames(3)");
        await page.Mouse.MoveAsync(pos[0], pos[1]);
        await page.Mouse.DownAsync();
        try
        {
            await page.Mouse.MoveAsync(pos[0], pos[1] + 2);
            await page.EvaluateAsync("view.frames(5)");
            var physical = await page.EvaluateAsync<double>("view.v.scrollTop");
            Assert.True(physical > pos[2], $"Dragging at ({pos[0]}, {pos[1]}) left the thumb at {physical} (start {pos[2]})");
            var expected = await page.EvaluateAsync<double>("1 + view.v.scrollTop / 40 + Math.round(9000 * view.v.scrollTop / (view.v.scrollHeight - view.v.clientHeight))");
            Assert.InRange((double)await page.EvaluateAsync<int>("view.top()"), expected - 1, expected + 1);
        }
        finally
        {
            await page.Mouse.UpAsync();
        }
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    [InlineData("firefox")]
    public async Task Paged_scroll_keeps_logical_rows_and_nodes_across_a_page_boundary(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/BlGrid/performance/10000", lang: "en", browserName: browser, readySelector: "[role=gridcell]");
        var page = s.Page;
        await InstallProbe(page);
        await page.EvaluateAsync("document.querySelector('dnet-blgrid-behaviors').dataset.surfaceLimit = '40000'");
        await page.WaitForFunctionAsync("Math.abs(view.v.scrollHeight - 40000) <= 1");
        await page.EvaluateAsync("view.seek(0.5)");
        await page.WaitForFunctionAsync("Math.abs(view.top() - 4996) <= 2 && view.bottom() > view.top()");
        var errors = await page.EvaluateAsync<int>("""
            async () => {
                let failures = 0;
                for (const direction of [1, -1]) {
                    for (let i = 0; i < 80; i++) {
                        const first = view.top();
                        const node = view.grid.querySelector('[aria-colindex="1"][aria-rowindex="' + (first + 5) + '"]');
                        view.v.scrollBy(0, direction * 40);
                        await view.frames(2);
                        if (view.top() !== first + direction || !view.bottom() || !node?.isConnected) failures++;
                    }
                    const first = view.top();
                    const physical = view.v.scrollTop;
                    const node = view.grid.querySelector('[aria-colindex="1"][aria-rowindex="' + first + '"]');
                    const deadline = performance.now() + 1500;
                    while (physical === view.v.scrollTop && performance.now() < deadline) await view.frames(1);
                    if (physical === view.v.scrollTop || first !== view.top() || !node?.isConnected) failures++;
                }
                return failures;
            }
            """);
        Assert.Equal(0, errors);
        // Approach the edge in small native steps, then make the focused cell cross it.
        await page.EvaluateAsync("""
            async () => {
                for (let i = 0; i < 32; i++) {
                    view.v.scrollBy(0, 40);
                    await view.frames(1);
                }
            }
            """);
        var index = await page.EvaluateAsync<int>("view.top() + 3");
        var cell = page.Locator($"[aria-colindex='1'][aria-rowindex='{index}']");
        await cell.FocusAsync();
        // A page is the rows in view (ADR-0021), so it takes a few of them to cross the edge. The surface is then anchored again:
        // the scrollbar goes back while the focused cell stays the same row, in view.
        var focusedRow = index;
        var physicalBeforeKey = 0d;
        var crossed = false;
        for (var press = 0; press < 12 && !crossed; press++)
        {
            physicalBeforeKey = await page.EvaluateAsync<double>("view.v.scrollTop");
            await page.Keyboard.PressAsync("PageDown");
            await page.WaitForFunctionAsync("row => Number(document.activeElement.getAttribute('aria-rowindex')) > row && view.bottom() >= Number(document.activeElement.getAttribute('aria-rowindex'))", focusedRow);
            focusedRow = await page.EvaluateAsync<int>("Number(document.activeElement.getAttribute('aria-rowindex'))");
            try
            {
                await page.WaitForFunctionAsync("physical => view.v.scrollTop < physical", physicalBeforeKey, new() { Timeout = 700 });
                crossed = true;
            }
            catch (TimeoutException)
            {
            }
        }

        Assert.True(crossed);
        await page.WaitForFunctionAsync("""
            ([physical, row]) => view.v.scrollTop < physical && view.top() <= row && view.bottom() >= row
                && Number(document.activeElement.getAttribute('aria-rowindex')) === row
            """, new double[] { physicalBeforeKey, focusedRow });
        await page.EvaluateAsync("view.seek(0)");
        await page.WaitForFunctionAsync("view.top() === 1");
        await page.EvaluateAsync("view.seek(0.5)");
        await page.WaitForFunctionAsync("Math.abs(view.top() - 4996) <= 2");
        await page.Locator(".blg-viewport").HoverAsync(new() { Position = new() { X = 25, Y = 40 } });
        var start = await page.EvaluateAsync<double[]>("[view.top(), view.v.scrollTop]");
        await page.Mouse.WheelAsync(0, 400);
        // Firefox may limit wheel travel to less than the requested pixel delta.
        // Compare logical rows with the movement the browser actually applied.
        await page.WaitForFunctionAsync("""
            ([row, top]) => view.top() > row && view.v.scrollTop > top
                && Math.abs(view.top() - row - (view.v.scrollTop - top) / 40) <= 1
            """, start);
        await page.EvaluateAsync("view.seek(1)");
        await page.WaitForFunctionAsync("view.bottom() === 10000");
        await page.Locator(".blg-header-sort-button").ClickAsync();
        await Assertions.Expect(page.Locator("[aria-colindex='2'][aria-rowindex='10000']")).ToHaveTextAsync("9999");
        Assert.Equal(10000, await page.EvaluateAsync<int>("view.bottom()"));
        await page.EvaluateAsync("view.seek(0)");
        await page.WaitForFunctionAsync("view.top() === 1");
        Assert.Empty(s.AppErrors);
    }

    [Theory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Horizontal_virtualization_aligns_columns_with_headers_without_gaps(string browser)
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/BlGrid/performance/500000x20", lang: "en", browserName: browser,
            readySelector: ".blg-center-cols-container [role=gridcell]");
        var page = s.Page;
        await Assertions.Expect(page.Locator(".blg-center-cols-container")).ToHaveAttributeAsync("aria-colcount", "20");

        // Fewer than all 20 columns are mounted initially on a 1280px viewport.
        var initialCols = await page.EvaluateAsync<int>(
            "() => new Set(Array.from(document.querySelectorAll('.blg-center-cols-container [role=gridcell][aria-rowindex=\"1\"]')).map(c => c.getAttribute('aria-colindex'))).size");
        Assert.InRange(initialCols, 6, 14);

        // Scroll horizontally across the grid in steps: verify zero horizontal gaps and exact header alignment at start, middle and end.
        var checkResult = await page.EvaluateAsync<string>("""
            async () => {
                const scroller = document.querySelector('.blg-body-horizontal-scroll-viewport');
                const clipper = document.querySelector('.blg-center-cols-clipper');
                const headers = Array.from(document.querySelectorAll('.blg-header-viewport [role="columnheader"]'));
                const waitFrames = n => new Promise(r => { let i = 0; const step = () => ++i >= n ? r() : requestAnimationFrame(step); requestAnimationFrame(step); });
                const maxLeft = scroller.scrollWidth - scroller.clientWidth;
                for (const frac of [0, 0.25, 0.5, 0.75, 1, 0]) {
                    scroller.scrollLeft = Math.round(maxLeft * frac);
                    await waitFrames(3);
                    const cRect = clipper.getBoundingClientRect();
                    const row1 = Array.from(document.querySelectorAll('.blg-center-cols-container [role=gridcell][aria-rowindex="1"]'));
                    if (row1.length === 0) return `no cells at frac=${frac}`;
                    const y = row1[0].getBoundingClientRect().top + 10;
                    for (const px of [cRect.left + 12, cRect.left + cRect.width / 2, cRect.right - 12]) {
                        const hit = document.elementFromPoint(px, y)?.closest('[role="gridcell"]');
                        if (!hit) return `gap at frac=${frac} x=${px}`;
                    }
                    for (const cell of row1) {
                        const colIdx = Number(cell.getAttribute('aria-colindex')) - 1;
                        const hRect = headers[colIdx].getBoundingClientRect();
                        const cellRect = cell.getBoundingClientRect();
                        if (Math.abs(cellRect.left - hRect.left) > 1.5 || Math.abs(cellRect.width - hRect.width) > 1.5)
                            return `misaligned col ${colIdx + 1} at frac=${frac}: cell(${cellRect.left.toFixed(1)},${cellRect.width.toFixed(1)}) vs hdr(${hRect.left.toFixed(1)},${hRect.width.toFixed(1)})`;
                    }
                }
                return "ok";
            }
            """);
        Assert.Equal("ok", checkResult);

        // Far right mounts column 20 with expected text and returns cleanly to column 1.
        await page.EvaluateAsync("() => { const s = document.querySelector('.blg-body-horizontal-scroll-viewport'); s.scrollLeft = s.scrollWidth; }");
        await Assertions.Expect(page.Locator("[role=gridcell][aria-colindex='20'][aria-rowindex='1']")).ToHaveTextAsync("avatar-a");
        await page.EvaluateAsync("() => { const s = document.querySelector('.blg-body-horizontal-scroll-viewport'); s.scrollLeft = 0; }");
        await Assertions.Expect(page.Locator("[role=gridcell][aria-colindex='1'][aria-rowindex='1']")).ToHaveTextAsync("Person 0");
        Assert.Empty(s.AppErrors);
    }
}
