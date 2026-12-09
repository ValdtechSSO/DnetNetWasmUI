using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Live120FpsExample — Real-time 120 FPS high-load streaming BlgGrid demo driven by requestAnimationFrame.</summary>
internal sealed class GridLive120FpsPage : Component
{
    private const string HostId = "live-120fps-grid-host";
    private const int RowHeight = 38;
    private const int SparklineLength = 48;

    private static readonly string[] Prefixes =
        ["DN", "NW", "AX", "QT", "VX", "PL", "KR", "ZN", "MX", "TX", "BL", "SY", "CR", "NV", "OR", "FT"];

    private static readonly string[] Sectors =
        ["Cloud", "Semiconductors", "FinTech", "AI Systems", "Energy", "Biotech", "Robotics", "Logistics", "Aerospace", "Cybersecurity"];

    private static readonly string[] Venues = ["NYSE", "NASDAQ", "BME", "LSE", "XETRA", "EUREX"];

    // Field mapping on SamplePerson (reusing BlgGrid<SamplePerson> avoids monomorphizing an extra generic grid in AOT Wasm):
    // Index = Id, PersonId = Symbol, Company = Sector, Gender = Venue
    // Sales = Last, MetricA = Bid, MetricB = Ask, MetricC = Change, MetricD = ChangePct, MetricE = High, MetricF = Low,
    // LongMetric = Volume, IntMetricA = Ticks, IntMetricB = Direction (+1/-1/0), Age = Open * 100 (cents).
    private static SamplePerson NextTick(SamplePerson row, double delta, int volumeStep)
    {
        var open = (row.Age ?? 10000) / 100.0;
        var nextLast = Math.Max(1.0, Math.Round((row.Sales ?? open) + delta, 2));
        var spread = Math.Round(0.01 + ((row.Index ?? 0) % 5) * 0.01, 2);
        var change = Math.Round(nextLast - open, 2);
        var pct = open > 0 ? Math.Round(change / open * 100.0, 2) : 0;
        var copy = row.Copy();
        copy.Sales = nextLast;
        copy.MetricA = Math.Round(nextLast - spread, 2);
        copy.MetricB = Math.Round(nextLast + spread, 2);
        copy.MetricC = change;
        copy.MetricD = pct;
        if (nextLast > copy.MetricE) copy.MetricE = nextLast;
        if (nextLast < copy.MetricF) copy.MetricF = nextLast;
        copy.LongMetric += volumeStep;
        copy.IntMetricA += 1;
        copy.IntMetricB = delta > 0 ? 1 : delta < 0 ? -1 : 0;
        return copy;
    }

    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        var s = Inject<SampleLocalizer>();

        bool IsEn() => localizer.Culture.Language == "en";
        string T(string es, string en) => IsEn() ? en : es;

        var running = new Signal<bool>(true);
        var autoScroll = new Signal<bool>(false);
        var rowCount = new Signal<int>(50_000);
        var rowsPerFrame = new Signal<int>(250);

        var fps = new Signal<double>(0);
        var frameMs = new Signal<double>(0);
        var updateMs = new Signal<double>(0);
        var rowsPerSec = new Signal<long>(0);
        var cellsPerSec = new Signal<long>(0);
        var mountedCells = new Signal<int>(0);
        var totalFrames = new Signal<long>(0);
        var sparkBars = new Signal<double[]>(new double[SparklineLength]);

        var rows = GenerateRows(rowCount.Peek());
        GridApi<SamplePerson>? gridApi = null;
        var columns = CreateColumns(api => gridApi ??= api);

        var options = new GridOptions<SamplePerson>
        {
            RowHeight = RowHeight,
            HeaderHeight = 52,
            Pagination = false,
            SuppressPaginationPanel = true,
            UseVirtualization = true,
            EnableFilter = true,
            EnableAdvancedFilter = true,
            SuppressFilterRow = false,
            EnableSorting = true,
            EnableGrouping = true,
            GroupDefaultExpanded = false,
            EnableMaximize = true,
            RowKeySelector = static r => r.Index!,
        };

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(rows),
            GridColumns = new(columns),
            GridOptions = new(options),
            GroupGridColumn = new(new GridColumn<SamplePerson> { Width = 190, Height = RowHeight }),
        };

        // Real requestAnimationFrame loop state.
        JSSubscription? frameSub = null;
        var disposed = false;
        var updateInFlight = false;
        var lastTs = 0.0;
        var windowStartTs = 0.0;
        var windowFrames = 0;
        var windowRowsUpdated = 0L;
        var windowUpdateMsSum = 0.0;
        var lastCellUpdateCount = 0L;
        var rngState = 0x5A17_120Fu;
        var strideCursor = 0;
        var barRing = new double[SparklineLength];
        var barPos = 0;
        var updatedIndices = new HashSet<int>(1024);

        int NextRand()
        {
            rngState ^= rngState << 13;
            rngState ^= rngState >> 17;
            rngState ^= rngState << 5;
            return (int)(rngState & 0x7FFF_FFFFu);
        }

        int ApplyBatchUpdates(int count, out Task updateTask)
        {
            var total = rows.Count;
            if (total == 0)
            {
                updateTask = Task.CompletedTask;
                return 0;
            }

            updatedIndices.Clear();
            var packed = (long)BrowserPreferences.GetGridVisibleRange(HostId, RowHeight);
            var firstVisible = (int)(packed >> 12);
            var visibleCount = (int)(packed & 0xFFF);

            // 1. Always update every currently viewport-visible leaf row (excluding overscan and working across sort/filter/group/maximize).
            var viewRows = gridApi?.GetRowNodes() as IList<RowNode<SamplePerson>>;
            if (viewRows is { Count: > 0 })
            {
                var viewCount = viewRows.Count;
                var start = Math.Clamp(firstVisible, 0, viewCount - 1);
                var span = visibleCount > 0 ? visibleCount : Math.Min(24, viewCount);
                var end = Math.Min(viewCount, start + span);
                for (var v = start; v < end; v++)
                {
                    var node = viewRows[v];
                    if (node.IsGroup || node.RowData is null) continue;
                    var dataIdx = (node.RowData.Index ?? 0) - 1;
                    if ((uint)dataIdx >= (uint)total || !updatedIndices.Add(dataIdx)) continue;
                    var delta = ((NextRand() % 201) - 100) * 0.01;
                    rows[dataIdx] = NextTick(rows[dataIdx], delta, 10 + (NextRand() % 400));
                }
            }
            else
            {
                var fallbackCount = Math.Min(visibleCount > 0 ? visibleCount : 24, Math.Min(count, total));
                for (var i = 0; i < fallbackCount; i++)
                {
                    if (!updatedIndices.Add(i)) continue;
                    var delta = ((NextRand() % 201) - 100) * 0.01;
                    rows[i] = NextTick(rows[i], delta, 10 + (NextRand() % 400));
                }
            }

            // 2. Spread the remaining load across the dataset to stress incremental reconciliation under load.
            var remaining = count - updatedIndices.Count;
            if (remaining > 0)
            {
                var step = Math.Max(1, total / Math.Max(1, remaining));
                var cursor = strideCursor % total;
                for (var i = 0; i < remaining; i++)
                {
                    if (updatedIndices.Add(cursor))
                    {
                        var delta = ((NextRand() % 201) - 100) * 0.01;
                        rows[cursor] = NextTick(rows[cursor], delta, 5 + (NextRand() % 250));
                    }

                    cursor += step;
                    if (cursor >= total) cursor -= total;
                }

                strideCursor = (strideCursor + 97) % total;
            }

            // Fast path is synchronous via BlgGrid.TryUpdateRowDataIncrementally; fallback async rebuilds are guarded by updateInFlight.
            updateTask = grid.SetRowDataAsync(rows);
            return updatedIndices.Count;
        }

        void RecordCompletedFrame(double updateElapsedMs, int appliedRows, double dt)
        {
            windowUpdateMsSum += updateElapsedMs;
            windowRowsUpdated += appliedRows;
            windowFrames++;
            barRing[barPos] = dt;
            barPos = (barPos + 1) % SparklineLength;
        }

        void ReportError(Exception ex)
        {
            Console.Error.WriteLine($"GridLive120FpsPage: {ex}");
            if (!disposed && running.Peek())
            {
                Scheduler.Batch(() => running.Value = false);
            }
        }

        async Task ObservePendingFrameAsync(Task pendingTask, long startTicks, int appliedRows, double dt)
        {
            try
            {
                await pendingTask;
                if (!disposed)
                {
                    if (autoScroll.Peek()) BrowserPreferences.ScrollGridBy(HostId, 12);
                    var elapsedMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
                    RecordCompletedFrame(elapsedMs, appliedRows, Math.Max(dt, elapsedMs));
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            finally
            {
                updateInFlight = false;
            }
        }

        void OnFrame(double ts)
        {
            if (disposed) return;

            if (lastTs <= 0)
            {
                lastTs = ts;
                windowStartTs = ts;
                lastCellUpdateCount = grid.GetDiagnostics().CellUpdateCount;
                return;
            }

            var dt = ts - lastTs;
            lastTs = ts;
            if (dt <= 0 || dt > 1000) return;

            if (running.Peek() && !updateInFlight)
            {
                var batch = rowsPerFrame.Peek();
                var startTicks = Stopwatch.GetTimestamp();
                var applied = ApplyBatchUpdates(batch, out var updateTask);
                if (updateTask.IsCompleted)
                {
                    if (updateTask.IsFaulted)
                    {
                        ReportError(updateTask.Exception!);
                    }
                    else
                    {
                        if (autoScroll.Peek()) BrowserPreferences.ScrollGridBy(HostId, 12);
                        RecordCompletedFrame(Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds, applied, dt);
                    }
                }
                else
                {
                    updateInFlight = true;
                    _ = ObservePendingFrameAsync(updateTask, startTicks, applied, dt);
                }
            }

            var elapsedWindow = ts - windowStartTs;
            if (elapsedWindow >= 180)
            {
                var diag = grid.GetDiagnostics();
                var cellDelta = Math.Max(0, diag.CellUpdateCount - lastCellUpdateCount);
                lastCellUpdateCount = diag.CellUpdateCount;
                var seconds = elapsedWindow / 1000.0;
                var measuredFps = running.Peek() ? windowFrames / seconds : 0;
                var avgFrameMs = windowFrames > 0 ? elapsedWindow / windowFrames : 0;
                var avgUpdateMs = windowFrames > 0 ? windowUpdateMsSum / windowFrames : 0;
                var rps = running.Peek() ? (long)Math.Round(windowRowsUpdated / seconds) : 0L;
                var cps = running.Peek() ? (long)Math.Round(cellDelta / seconds) : 0L;

                var orderedBars = new double[SparklineLength];
                for (var i = 0; i < SparklineLength; i++)
                    orderedBars[i] = barRing[(barPos + i) % SparklineLength];

                var framesAdded = windowFrames;
                windowStartTs = ts;
                windowFrames = 0;
                windowRowsUpdated = 0;
                windowUpdateMsSum = 0;

                Scheduler.Batch(() =>
                {
                    fps.Value = measuredFps;
                    frameMs.Value = avgFrameMs;
                    updateMs.Value = avgUpdateMs;
                    rowsPerSec.Value = rps;
                    cellsPerSec.Value = cps;
                    mountedCells.Value = diag.MountedCellCount;
                    totalFrames.Value = totalFrames.Peek() + framesAdded;
                    sparkBars.Value = orderedBars;
                });
            }
        }

        async Task SwitchRowCountAsync(int nextCount)
        {
            if (disposed || updateInFlight || rowCount.Peek() == nextCount) return;
            updateInFlight = true;
            try
            {
                rows = GenerateRows(nextCount);
                Scheduler.Batch(() => rowCount.Value = nextCount);
                await grid.SetRowDataAsync(rows);
                if (!disposed)
                {
                    var mounted = grid.GetDiagnostics().MountedCellCount;
                    Scheduler.Batch(() => mountedCells.Value = mounted);
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            finally
            {
                updateInFlight = false;
            }
        }

        async Task TriggerBurstAsync()
        {
            if (disposed || updateInFlight) return;
            updateInFlight = true;
            try
            {
                var startTicks = Stopwatch.GetTimestamp();
                _ = ApplyBatchUpdates(Math.Min(5_000, rows.Count), out var updateTask);
                await updateTask;
                if (!disposed)
                {
                    var elapsedMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
                    Scheduler.Batch(() =>
                    {
                        updateMs.Value = elapsedMs;
                        mountedCells.Value = grid.GetDiagnostics().MountedCellCount;
                    });
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            finally
            {
                updateInFlight = false;
            }
        }

        OnMount(() =>
        {
            mountedCells.Value = grid.GetDiagnostics().MountedCellCount;
            frameSub = BrowserPreferences.SubscribeFrames(OnFrame);
        });

        OnCleanup(() =>
        {
            disposed = true;
            frameSub?.Dispose();
            frameSub = null;
        });

        Node PresetButton(string id, string label, Func<bool> active, Action onClick) =>
            Button(Type("button"), Id(id),
                Class(() => active() ? "grid-perf-btn active" : "grid-perf-btn"),
                OnClick(onClick),
                label);

        var sparkIndices = new int[SparklineLength];
        for (var i = 0; i < SparklineLength; i++) sparkIndices[i] = i;

        var content = Div(Class("grid-perf-shell"),
            Div(Class("grid-perf-metrics"),
                Div(Class(() => fps.Value >= 55 ? "grid-perf-kpi grid-perf-kpi-fps" : "grid-perf-kpi grid-perf-kpi-fps warn"),
                    Span(Class("grid-perf-kpi-label"), Text(() => "FPS")),
                    Span(Id("live-fps-value"), Class("grid-perf-kpi-value"), Text(() => fps.Value.ToString("0.0", CultureInfo.InvariantCulture)))),
                Kpi(() => T("Frame / Update", "Frame / Update"),
                    () => string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms / {1:0.00} ms", frameMs.Value, updateMs.Value),
                    "live-frame-ms"),
                Kpi(() => T("Filas / seg", "Rows / sec"),
                    () => localizer.Culture.FormatInteger(rowsPerSec.Value, grouped: true),
                    "live-rows-sec"),
                Kpi(() => T("Celdas DOM / seg", "DOM cells / sec"),
                    () => localizer.Culture.FormatInteger(cellsPerSec.Value, grouped: true),
                    "live-cells-sec"),
                Kpi(() => T("Celdas montadas", "Mounted cells"),
                    () => localizer.Culture.FormatInteger(mountedCells.Value, grouped: true),
                    "live-mounted-cells"),
                Div(Class("grid-perf-sparkline"), Attr("title", "Frame intervals (green <= 9 ms / 120fps, amber <= 17 ms / 60fps)"),
                    Each(() => sparkIndices, static i => i, i =>
                        Span(
                            Class(() =>
                            {
                                var v = sparkBars.Value[i];
                                return v <= 9.5 ? "grid-perf-bar" : v <= 17.5 ? "grid-perf-bar warn" : "grid-perf-bar slow";
                            }),
                            Style(() =>
                            {
                                var v = sparkBars.Value[i];
                                var px = v <= 0 ? 2 : Math.Max(3, Math.Min(28, (int)Math.Round(v / 20.0 * 28.0)));
                                return "height:" + px.ToString(CultureInfo.InvariantCulture) + "px";
                            }))))),
            Div(Class("grid-perf-toolbar"),
                Div(Class("grid-perf-group"),
                    Button(Type("button"), Id("live-toggle-run"),
                        Class(() => running.Value ? "grid-perf-btn active" : "grid-perf-btn"),
                        OnClick(() => running.Value = !running.Peek()),
                        Text(() => running.Value ? T("Pausar", "Pause") : T("Reanudar", "Resume"))),
                    Button(Type("button"), Id("live-toggle-scroll"),
                        Class(() => autoScroll.Value ? "grid-perf-btn active" : "grid-perf-btn"),
                        OnClick(() => autoScroll.Value = !autoScroll.Peek()),
                        Text(() => autoScroll.Value ? T("Auto-scroll: ON", "Auto-scroll: ON") : T("Auto-scroll: OFF", "Auto-scroll: OFF"))),
                    Button(Type("button"), Id("live-burst-btn"), Class("grid-perf-btn"),
                        OnClick(() => _ = TriggerBurstAsync()),
                        Text(() => T("Ráfaga +5.000", "Burst +5,000")))),
                Div(Class("grid-perf-group"),
                    Span(Class("grid-perf-group-label"), Text(() => T("Filas:", "Rows:"))),
                    PresetButton("live-rows-10k", "10k", () => rowCount.Value == 10_000, () => _ = SwitchRowCountAsync(10_000)),
                    PresetButton("live-rows-50k", "50k", () => rowCount.Value == 50_000, () => _ = SwitchRowCountAsync(50_000)),
                    PresetButton("live-rows-100k", "100k", () => rowCount.Value == 100_000, () => _ = SwitchRowCountAsync(100_000)),
                    PresetButton("live-rows-250k", "250k", () => rowCount.Value == 250_000, () => _ = SwitchRowCountAsync(250_000))),
                Div(Class("grid-perf-group"),
                    Span(Class("grid-perf-group-label"), Text(() => T("Carga/frame:", "Load/frame:"))),
                    PresetButton("live-load-100", "100", () => rowsPerFrame.Value == 100, () => rowsPerFrame.Value = 100),
                    PresetButton("live-load-250", "250", () => rowsPerFrame.Value == 250, () => rowsPerFrame.Value = 250),
                    PresetButton("live-load-500", "500", () => rowsPerFrame.Value == 500, () => rowsPerFrame.Value = 500),
                    PresetButton("live-load-1000", "1.000", () => rowsPerFrame.Value == 1_000, () => rowsPerFrame.Value = 1_000))),
            Span(Id("live-frames-counter"), Style("display:none"), Text(() => totalFrames.Value.ToString(CultureInfo.InvariantCulture))),
            Div(Id(HostId), Class("grid-perf-host"), grid));

        return new DemoPage
        {
            Actions = new Slot(() => new DemoInsightButton { Insight = DemoInsights.Live120 }.Render()),
            Id = "demo-live-120fps",
            Fill = true,
            Title = () => T("Actualización en vivo a 120 FPS", "Live 120 FPS High-Load Streaming"),
            Category = () => s["GridPages.ComponentsData"],
            Description = () => T(
                "Streaming real sincronizado con requestAnimationFrame (hasta 120 Hz en pantallas ProMotion/120Hz): muta cientos de filas por frame sobre un grid virtualizado manteniendo cada celda visible viva con actualizaciones granulares por señal.",
                "Real requestAnimationFrame-driven streaming (up to 120 Hz on 120Hz displays): mutates hundreds of rows every frame on a virtualized grid while keeping every visible cell ticking via per-cell signals."),
            ChildContent = new Slot(() => content),
        }.Render();
    }

    private static Node Kpi(Func<string> label, Func<string> value, string valueId) =>
        Div(Class("grid-perf-kpi"),
            Span(Class("grid-perf-kpi-label"), Text(label)),
            Span(Id(valueId), Class("grid-perf-kpi-value"), Text(value)));

    private static List<SamplePerson> GenerateRows(int count)
    {
        var list = new List<SamplePerson>(count);
        for (var i = 0; i < count; i++)
        {
            var id = i + 1;
            var openCents = 1500 + (i * 73 % 48000) + (i % 99);
            var open = openCents / 100.0;
            list.Add(new SamplePerson
            {
                Index = id,
                PersonId = Prefixes[i % Prefixes.Length] + id.ToString("D4", CultureInfo.InvariantCulture),
                Company = Sectors[i % Sectors.Length],
                Gender = Venues[i % Venues.Length],
                Age = openCents,
                Sales = open,
                MetricA = Math.Round(open - 0.02, 2),
                MetricB = Math.Round(open + 0.02, 2),
                MetricC = 0,
                MetricD = 0,
                MetricE = open,
                MetricF = open,
                LongMetric = 10_000L + (i * 137L % 900_000L),
                IntMetricA = 0,
                IntMetricB = 0,
            });
        }

        return list;
    }

    private static List<GridColumn<SamplePerson>> CreateColumns(Action<GridApi<SamplePerson>> captureApi)
    {
        static string TrendStyle(CellParams<SamplePerson> p) => p.RowData!.IntMetricB switch
        {
            > 0 => "color:#16a34a;font-weight:600;font-variant-numeric:tabular-nums;",
            < 0 => "color:#dc2626;font-weight:600;font-variant-numeric:tabular-nums;",
            _ => "font-variant-numeric:tabular-nums;",
        };

        static string SignedStyle(CellParams<SamplePerson> p) => p.RowData!.MetricC switch
        {
            > 0 => "color:#16a34a;font-variant-numeric:tabular-nums;",
            < 0 => "color:#dc2626;font-variant-numeric:tabular-nums;",
            _ => "font-variant-numeric:tabular-nums;",
        };

        var cols = new List<GridColumn<SamplePerson>>(12);
        void Add(string header, string field, int width, Func<SamplePerson, object> read,
            CellDataType type = CellDataType.Number, bool sortable = true, bool filter = true,
            bool group = false, bool isDecimal = false, Func<CellParams<SamplePerson>, string>? styleFn = null)
        {
            var id = cols.Count + 1;
            cols.Add(new GridColumn<SamplePerson>
            {
                ColumnId = id,
                ColumnOrder = id,
                HeaderName = header,
                DataField = field,
                Width = width,
                Height = RowHeight,
                CellDataFn = id == 1
                    ? p => { if (p.GridApi is not null) captureApi(p.GridApi); return read(p.RowData!); }
                    : p => read(p.RowData!),
                CellStyleFn = styleFn,
                CellDataType = type,
                IsDecimalCellDataType = isDecimal,
                Sortable = sortable,
                EnableSimpleFilter = filter,
                EnableAdvancedFilter = filter,
                ShowGroupingButtons = group,
            });
        }

        Add("Symbol", "Symbol", 185, static r => r.PersonId, CellDataType.Text);
        Add("Sector", "Sector", 220, static r => r.Company, CellDataType.Text, group: true);
        Add("Venue", "Venue", 210, static r => r.Gender, CellDataType.Text, group: true);
        Add("Bid", "Bid", 180, static r => r.MetricA, CellDataType.Number, isDecimal: true);
        Add("Ask", "Ask", 180, static r => r.MetricB, CellDataType.Number, isDecimal: true);
        Add("Last", "Last", 185, static r => r.Sales!, CellDataType.Number, isDecimal: true, styleFn: TrendStyle);
        Add("Change", "Change", 185, static r => r.MetricC, CellDataType.Number, isDecimal: true, styleFn: SignedStyle);
        Add("Chg %", "ChangePct", 185, static r => r.MetricD, CellDataType.Number, isDecimal: true, styleFn: SignedStyle);
        Add("High", "High", 180, static r => r.MetricE, CellDataType.Number, isDecimal: true);
        Add("Low", "Low", 180, static r => r.MetricF, CellDataType.Number, isDecimal: true);
        Add("Volume", "Volume", 190, static r => r.LongMetric, CellDataType.Number);
        Add("Ticks", "Ticks", 180, static r => r.IntMetricA, CellDataType.Number);
        return cols;
    }
}
