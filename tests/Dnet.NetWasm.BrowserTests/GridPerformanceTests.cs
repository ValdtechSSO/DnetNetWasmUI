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
            var groupMs = await Measure("group", () => page.Locator("[role=columnheader][title=Company] button:has(.blg-icon-radio-button-off)").ClickAsync());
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
        dir = RunDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"{scenario}.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        output.WriteLine(JsonSerializer.Serialize(summary));

        async Task<double> Measure(string operation, Func<Task> act)
        {
            await page.EvaluateAsync("args => gridPerf.arm(args)", new { operation, rows });
            await act();
            return await page.EvaluateAsync<double>("() => gridPerf.result");
        }
    }

    // The bytes are what the managed heap grew by during the operation, when no collection ran in it.
    private sealed record Cycle(double SortRankMs, double SortSalesMs, double GroupMs, double UngroupMs, double GroupAgeMs, long? MemoryBytes,
        long? SortRankBytes, long? SortSalesBytes, long? GroupBytes, long? UngroupBytes, long? GroupAgeBytes, int Collections);

    // Keeps every WebAssembly memory the page instantiates, before the app loads: the probe reads their size.
    private const string CaptureMemories = """
        (() => {
            const memories = window.__gridPerfMemories = [];
            const keep = result => {
                const instance = result?.instance ?? result;
                for (const value of Object.values(instance?.exports ?? {}))
                    if (value instanceof WebAssembly.Memory && !memories.includes(value)) memories.push(value);
                return result;
            };
            const keepImports = imports => {
                for (const module of Object.values(imports ?? {}))
                    for (const value of Object.values(module ?? {}))
                        if (value instanceof WebAssembly.Memory && !memories.includes(value)) memories.push(value);
            };
            for (const name of ["instantiate", "instantiateStreaming"]) {
                const original = WebAssembly[name];
                WebAssembly[name] = function (source, imports) {
                    keepImports(imports);
                    return original.call(WebAssembly, source, imports).then(keep);
                };
            }
        })()
        """;

    /// <summary>
    /// A session, not a fresh page per trial: the same page sorts by two columns, groups and ungroups, again and again. What an
    /// operation allocates is still there for the next one, which the trials of the benchmark above, each in a new page, do not see.
    /// </summary>
    [GridPerformanceTheory]
    [InlineData(1_000_000)]
    public async Task Measure_repeated_sorts_and_groupings_in_one_page(int defaultRows)
    {
        var rows = int.Parse(Environment.GetEnvironmentVariable("DNET_GRID_ROWS") ?? defaultRows.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(rows is 500_000 or 1_000_000, "The repeated benchmark uses a wide fixture: 500,000 or 1,000,000 rows.");
        Assert.True(Environment.GetEnvironmentVariable("DNET_GRID_RUNTIME") is null or "netwasm");
        var cycles = int.Parse(Environment.GetEnvironmentVariable("DNET_GRID_CYCLES") ?? "20");
        Assert.InRange(cycles, 2, 1000);
        // DNET_GRID_TYPED=1 measures the fixture whose number columns have a typed function (ADR-0031).
        var typed = Environment.GetEnvironmentVariable("DNET_GRID_TYPED") == "1";
        var scenario = $"{rows}x20{(typed ? "-typed" : "")}";
        var path = $"/BlGrid/performance/{scenario}";
        var probe = await File.ReadAllTextAsync(Path.Combine(ShowcaseServer.FindRoot(), "tests/Dnet.NetWasm.BrowserTests/grid-performance.js"));
        await using var s = await Showcase.OpenAsync(path, lang: "en", browserName: "chromium",
            readySelector: ".blg-center-cols-container [role=gridcell]");
        var page = s.Page;
        // Loaded again with the script that keeps the WebAssembly memory, which has to run before the app.
        await page.Context.AddInitScriptAsync(CaptureMemories);
        await s.GotoAsync(path, "light", "en");
        await page.EvaluateAsync(probe);
        await page.EvaluateAsync("rows => gridPerf.ready(rows)", rows);
        var startMemory = await page.EvaluateAsync<long?>("() => gridPerf.memory()");
        var rankSort = page.Locator("[role=columnheader][title=Rank] .blg-header-sort-button");
        var salesSort = page.Locator("[role=columnheader][title=Sales] .blg-header-sort-button");
        // The fixture's button writes the managed heap's size and the number of collections so far.
        var heapButton = page.Locator("[data-grid-perf=heap]");
        var heapReads = 0;
        var samples = new List<Cycle>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var heap = await Heap();
        for (var cycle = 0; cycle <= cycles; cycle++)
        {
            // Each sort is by another column than the previous one, so it is a full sort and never a reversal of the last.
            var sortRankMs = await Measure("sort", () => rankSort.ClickAsync());
            var sortRankBytes = await Grown();
            await page.EvaluateAsync("() => gridPerf.columns(true)");
            var sortSalesMs = await Measure("sortSales", () => salesSort.ClickAsync());
            var sortSalesBytes = await Grown();
            await page.EvaluateAsync("() => gridPerf.columns(false)");
            var groupMs = await Measure("group", () => page.Locator("[role=columnheader][title=Company] button:has(.blg-icon-radio-button-off)").ClickAsync());
            var groupBytes = await Grown();
            var ungroupMs = await Measure("ungroup", () => page.Locator("button:has(.blg-icon-radio-button-on)").ClickAsync());
            var ungroupBytes = await Grown();
            // And by an integer column, the ages, whose header is a few columns to the right.
            var ageHeader = page.Locator("[role=columnheader][title=Age]");
            await page.EvaluateAsync("() => { document.querySelector('.blg-body-horizontal-scroll-viewport').scrollLeft = 640; }");
            await Assertions.Expect(ageHeader).ToBeInViewportAsync(new() { Ratio = 1 });
            var groupAgeMs = await Measure("groupAge", () => ageHeader.Locator("button:has(.blg-icon-radio-button-off)").ClickAsync());
            var groupAgeBytes = await Grown();
            await page.EvaluateAsync("args => gridPerf.arm(args)", new { operation = "ungroup", rows });
            await page.Locator("button:has(.blg-icon-radio-button-on)").ClickAsync();
            await page.EvaluateAsync<double>("() => gridPerf.result");
            await page.EvaluateAsync("() => gridPerf.columns(false)");
            heap = await Heap();
            var memory = await page.EvaluateAsync<long?>("() => gridPerf.memory()");
            // The first cycle makes what the later ones reuse: it is reported, not summarised.
            samples.Add(new(sortRankMs, sortSalesMs, groupMs, ungroupMs, groupAgeMs, memory, sortRankBytes, sortSalesBytes, groupBytes, ungroupBytes,
                groupAgeBytes, heap.Collections));
        }

        watch.Stop();
        Assert.Empty(s.AppErrors);
        var measured = samples.Skip(1).ToList();
        var half = measured.Count / 2;
        static long? MedianBytes(IEnumerable<long?> values)
        {
            var sorted = values.Where(v => v is not null).Select(v => v!.Value).Order().ToArray();
            return sorted.Length == 0 ? null : sorted[sorted.Length / 2];
        }
        object Summary(Func<Cycle, double> value) => new
        {
            All = Stats(measured.Select(value)), Max = measured.Max(value),
            FirstHalf = Stats(measured.Take(half).Select(value)), SecondHalf = Stats(measured.Skip(half).Select(value)),
        };
        var summary = new
        {
            SortRankMs = Summary(c => c.SortRankMs), SortSalesMs = Summary(c => c.SortSalesMs), GroupMs = Summary(c => c.GroupMs),
            UngroupMs = Summary(c => c.UngroupMs), GroupAgeMs = Summary(c => c.GroupAgeMs),
            CycleMs = Summary(c => c.SortRankMs + c.SortSalesMs + c.GroupMs + c.UngroupMs + c.GroupAgeMs),
            SortRankBytes = MedianBytes(measured.Select(c => c.SortRankBytes)), SortSalesBytes = MedianBytes(measured.Select(c => c.SortSalesBytes)),
            GroupBytes = MedianBytes(measured.Select(c => c.GroupBytes)), UngroupBytes = MedianBytes(measured.Select(c => c.UngroupBytes)),
            GroupAgeBytes = MedianBytes(measured.Select(c => c.GroupAgeBytes)),
            Collections = samples[^1].Collections - samples[0].Collections,
            MemoryAtStartBytes = startMemory, MemoryAfterFirstCycleBytes = samples[0].MemoryBytes, MemoryAtEndBytes = samples[^1].MemoryBytes,
            WallClockMs = watch.Elapsed.TotalMilliseconds,
        };
        var report = new { Runtime = "netwasm", Rows = rows, Columns = 20, Typed = typed, Cycles = cycles, Warmups = 1, Chromium = page.Context.Browser!.Version,
            OS = RuntimeInformation.OSDescription, Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Summary = summary, Samples = samples };
        var dir = Directory.CreateDirectory(Path.Combine(ShowcaseServer.FindRoot(), "artifacts/grid-performance/netwasm"));
        dir = RunDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"{scenario}-repeated.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        output.WriteLine(JsonSerializer.Serialize(summary));

        async Task<double> Measure(string operation, Func<Task> act)
        {
            await page.EvaluateAsync("args => gridPerf.arm(args)", new { operation, rows });
            await act();
            return await page.EvaluateAsync<double>("() => gridPerf.result");
        }

        async Task<(long Bytes, int Collections)> Heap()
        {
            await heapButton.ClickAsync();
            heapReads++;
            await Assertions.Expect(heapButton).ToHaveTextAsync(new System.Text.RegularExpressions.Regex($"^{heapReads} "));
            var parts = (await heapButton.TextContentAsync())!.Split(' ');
            return (long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
        }

        // What the heap grew by since the previous reading, or nothing when a collection ran in between.
        async Task<long?> Grown()
        {
            var previous = heap;
            heap = await Heap();
            return heap.Collections == previous.Collections ? heap.Bytes - previous.Bytes : null;
        }
    }

    // DNET_GRID_RUN names the run's folder: "before", "after" or another name of lowercase letters, digits and hyphens.
    private static DirectoryInfo RunDirectory(DirectoryInfo dir)
    {
        var label = Environment.GetEnvironmentVariable("DNET_GRID_RUN");
        if (string.IsNullOrEmpty(label)) return dir;
        if (!label.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')) throw new ArgumentException($"Not a run name: {label}.");
        return dir.CreateSubdirectory(label);
    }

    private static object Stats(IEnumerable<double> observations)
    {
        var sorted = observations.Order().ToArray();
        var mid = sorted.Length / 2;
        return new { Median = (sorted[(sorted.Length - 1) / 2] + sorted[mid]) / 2, P95 = sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1] };
    }
}
