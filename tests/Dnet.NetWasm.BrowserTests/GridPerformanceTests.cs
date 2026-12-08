using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit.Abstractions;

namespace Dnet.NetWasm.BrowserTests;

public sealed class GridPerformanceTheoryAttribute : TheoryAttribute
{
    public GridPerformanceTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("DNET_GRID_PERF") != "1")
            Skip = "Set DNET_GRID_PERF=1 to collect the grid benchmark.";
    }
}

public sealed class GridPerformanceTests(ITestOutputHelper output)
{
    private sealed class Scroll
    {
        public double[] FramesMs { get; set; } = [];
        public int MaxMountedRows { get; set; }
        public int DistancePx { get; set; }
        public int BlankSamples { get; set; }
        public int BlankDown { get; set; }
        public int BlankUp { get; set; }
    }

    private sealed record Sample(double FilterMs, double SortMs, double GroupMs, Scroll Scroll, double? UpdateMs = null, double? RefineMs = null,
        double? SortDecimalMs = null, double? UpdateSortedMs = null);

    public static TheoryData<int> RowCounts
    {
        get
        {
            var requested = Environment.GetEnvironmentVariable("DNET_GRID_ROWS");
            if (string.IsNullOrEmpty(requested)) return new() { 1_000, 10_000, 50_000 };
            if (int.TryParse(requested, out var rows) && rows is 1_000 or 10_000 or 50_000) return new() { rows };
            if (rows is 500_000 or 1_000_000 && Environment.GetEnvironmentVariable("DNET_GRID_RUNTIME") is null or "netwasm")
                return new() { rows };
            throw new ArgumentException($"Unsupported grid size {requested} for this runtime.");
        }
    }

    [GridPerformanceTheory]
    [MemberData(nameof(RowCounts))]
    public async Task Measure_filter_sort_group_and_virtual_scroll(int rows)
    {
        var repetitions = int.Parse(Environment.GetEnvironmentVariable("DNET_GRID_REPETITIONS") ?? "20");
        Assert.InRange(repetitions, 1, 1000);
        var runtime = Environment.GetEnvironmentVariable("DNET_GRID_RUNTIME") ?? "netwasm";
        if (runtime is not ("netwasm" or "blazor-release" or "blazor-aot"))
            throw new ArgumentException($"Unknown benchmark runtime {runtime}.");
        var columns = int.Parse(Environment.GetEnvironmentVariable("DNET_GRID_COLUMNS") ?? (rows == 1_000_000 ? "20" : "3"));
        var wide = columns == 20;
        Assert.True(columns == 3 || (wide && runtime == "netwasm" && rows is 500_000 or 1_000_000));
        var scenario = wide ? $"{rows}x20" : rows.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var path = $"/BlGrid/performance/{scenario}";
        var probe = await File.ReadAllTextAsync(Path.Combine(ShowcaseServer.FindRoot(), "tests/Dnet.NetWasm.BrowserTests/grid-performance.js"));
        await using var s = await Showcase.OpenAsync(path, lang: "en", browserName: "chromium",
            readySelector: ".blg-center-cols-container [role=gridcell]");
        var page = s.Page;
        await Assertions.Expect(page.Locator("script[src*='blazor.webassembly.js']")).ToHaveCountAsync(runtime == "netwasm" ? 0 : 1);
        var samples = new List<Sample>();
        for (var run = 0; run <= repetitions; run++)
        {
            // Reload the fixture between trials: identical order, filters, groups and scroll position.
            if (run > 0) await s.GotoAsync(path, "light", "en");
            await page.EvaluateAsync(probe);
            await page.EvaluateAsync("rows => gridPerf.ready(rows)", rows);
            if (wide)
            {
                await Assertions.Expect(page.Locator(".blg-center-cols-container")).ToHaveAttributeAsync("aria-colcount", "20");
                if (run == 0)
                {
                    await page.EvaluateAsync("() => { const s = document.querySelector('.blg-body-horizontal-scroll-viewport'); s.scrollLeft = s.scrollWidth; }");
                    await Assertions.Expect(page.Locator("[role=gridcell][aria-colindex='20']").First).ToHaveTextAsync("avatar-a");
                    await page.EvaluateAsync("() => { const s = document.querySelector('.blg-body-horizontal-scroll-viewport'); s.scrollLeft = 0; }");
                    await Assertions.Expect(page.Locator("[role=gridcell][aria-colindex='1']").First).ToBeVisibleAsync();
                }
            }
            var scroll = await page.EvaluateAsync<Scroll>("() => gridPerf.scroll()");
            Assert.Equal(6000, scroll.DistancePx);
            Assert.InRange(scroll.MaxMountedRows, 1, rows - 1);

            // NetWasm's wide fixture replaces 1,000 rows (all the mounted ones among them) through SetRowDataAsync.
            double? updateMs = null, sortDecimalMs = null, updateSortedMs = null;
            if (wide && runtime == "netwasm")
            {
                // Scroll horizontally to bring Greeting (col 17) and Sales (col 19) into the visible column window.
                await page.EvaluateAsync("() => { const s = document.querySelector('.blg-body-horizontal-scroll-viewport'); s.scrollLeft = s.scrollWidth; }");
                await Assertions.Expect(page.Locator("[role=gridcell][aria-colindex='19']").First).ToBeVisibleAsync();
                var update = page.Locator("[data-grid-perf=update]");
                var salesSort = page.Locator("[role=columnheader][title=Sales] .blg-header-sort-button");
                updateMs = await Measure("update", () => update.ClickAsync());
                // A decimal column of doubles, then an update in that sorted view: the updated rows move to the top.
                sortDecimalMs = await Measure("sortDecimal", () => salesSort.ClickAsync());
                updateSortedMs = await Measure("updateSorted", () => update.ClickAsync());
                // Descending, then unsorted: the rows' own order again, and scroll back to columns 1..3.
                await salesSort.ClickAsync();
                await salesSort.ClickAsync();
                await page.EvaluateAsync("() => { const s = document.querySelector('.blg-body-horizontal-scroll-viewport'); s.scrollLeft = 0; }");
                await page.EvaluateAsync("rows => gridPerf.ready(rows)", rows);
            }

            var filter = page.Locator(".blg-filter-cell input");
            var filterMs = await Measure("filter", () => filter.FillAsync("Match"));
            // Typing on: a longer text in the same filter.
            var refineMs = await Measure("refine", () => filter.FillAsync("Match 9"));
            await filter.FillAsync("");
            await page.EvaluateAsync("rows => gridPerf.ready(rows)", rows);
            var sortMs = await Measure("sort", () => page.Locator("[role=columnheader][title=Rank] .blg-header-sort-button").ClickAsync());
            var groupMs = await Measure("group", () => page.Locator("button:has(.blg-icon-radio-button-off)").ClickAsync());
            if (run > 0) samples.Add(new(filterMs, sortMs, groupMs, scroll, updateMs, refineMs, sortDecimalMs, updateSortedMs));
        }

        JsonElement? endOfScroll = null;
        if (rows >= 500_000)
        {
            // Use an unsorted, unfiltered grid; keep this independent from action timings.
            await s.GotoAsync(path, "light", "en");
            await page.EvaluateAsync(probe);
            await page.EvaluateAsync("rows => gridPerf.ready(rows)", rows);
            endOfScroll = await page.EvaluateAsync<JsonElement>("rows => gridPerf.endOfScroll(rows)", rows);
        }
        Assert.Empty(s.AppErrors);
        var frames = samples.SelectMany(s => s.Scroll.FramesMs).ToArray();
        var summary = new
        {
            FilterMs = Stats(samples.Select(s => s.FilterMs)), SortMs = Stats(samples.Select(s => s.SortMs)),
            GroupMs = Stats(samples.Select(s => s.GroupMs)), ScrollFrameMs = Stats(frames),
            UpdateMs = samples.All(s => s.UpdateMs is not null) ? Stats(samples.Select(s => s.UpdateMs!.Value)) : null,
            SortDecimalMs = samples.All(s => s.SortDecimalMs is not null) ? Stats(samples.Select(s => s.SortDecimalMs!.Value)) : null,
            UpdateSortedMs = samples.All(s => s.UpdateSortedMs is not null) ? Stats(samples.Select(s => s.UpdateSortedMs!.Value)) : null,
            RefineMs = Stats(samples.Select(s => s.RefineMs!.Value)),
            ScrollFrames = frames.Length, ScrollFramesOver33Ms = frames.Count(ms => ms > 33.4),
            BlankDown = samples.Sum(s => s.Scroll.BlankDown), BlankUp = samples.Sum(s => s.Scroll.BlankUp),
            BlankScrollSamples = samples.Sum(s => s.Scroll.BlankSamples),
            MaxMountedRows = samples.Max(s => s.Scroll.MaxMountedRows),
        };
        var report = new { Runtime = runtime, Rows = rows, Columns = wide ? 20 : 3, EndOfScroll = endOfScroll, Repetitions = repetitions, Warmups = 1, Chromium = page.Context.Browser!.Version,
            OS = RuntimeInformation.OSDescription, Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Summary = summary, Samples = samples };
        var dir = Directory.CreateDirectory(Path.Combine(ShowcaseServer.FindRoot(), "artifacts/grid-performance", runtime));
        var runLabel = Environment.GetEnvironmentVariable("DNET_GRID_RUN");
        if (runLabel is "before" or "after") dir = dir.CreateSubdirectory(runLabel);
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"{scenario}.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        output.WriteLine(JsonSerializer.Serialize(summary));

        async Task<double> Measure(string operation, Func<Task> act)
        {
            await page.EvaluateAsync("args => gridPerf.arm(args)", new { operation, rows });
            await act();
            return await page.EvaluateAsync<double>("() => gridPerf.result");
        }
    }

    private static object Stats(IEnumerable<double> observations)
    {
        var sorted = observations.Order().ToArray();
        var mid = sorted.Length / 2;
        return new { Median = (sorted[(sorted.Length - 1) / 2] + sorted[mid]) / 2, P95 = sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1] };
    }
}
