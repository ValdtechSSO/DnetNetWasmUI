using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Chips;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Components.SlideToggle;
using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /AirTraffic — a global air traffic control tower: 10,000–100,000 flights simulated in C# (great-circle routes between real
/// airports, climb and descent profiles, a spatial hash that finds separation conflicts, a draggable storm), drawn by a WebGL
/// radar every frame and listed in a BlgGrid that ticks with them. Chips and a search filter the grid; clicking a flight on the
/// radar scrolls the grid to it, clicking a row makes the radar track that flight.
/// </summary>
internal sealed class AirTrafficPage : Component
{
    private const string RadarId = "atc-radar";
    private const string GridHostId = "atc-grid-host";
    private const int RowHeight = 30;
    private const int DefaultFlights = 50_000;
    private const int HistoryLength = 48;
    private const int RowsPerFrame = 600;

    private static readonly List<string> SelectedRowClass = ["atc-row-selected"];
    private static readonly List<string> NoRowClass = [];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var localizer = Inject<DnetLocalizer>();
        var toasts = Inject<IToastService>();
        string T(string es, string en) => s.Culture.Language == "en" ? en : es;
        string Integer(long value) => localizer.Culture.FormatInteger(value, grouped: true);

        var sim = new AirTrafficSim();
        sim.Reset(DefaultFlights);

        // Controls
        var flights = new Signal<double>(DefaultFlights);
        var timeScale = new Signal<double>(4);       // simulated minutes per second
        var stormOn = new Signal<bool>(false);
        var stormRadius = new Signal<double>(9);
        var conflictsOn = new Signal<bool>(true);
        var filter = new Signal<string>("all");
        var search = new Signal<string>("");
        var selected = new Signal<int>(-1);
        var radarError = new Signal<string>("");

        // HUD
        var fps = new Signal<double>(0);
        var csharpMs = new Signal<double>(0);
        var simMs = new Signal<double>(0);
        var hashMs = new Signal<double>(0);
        var flightCount = new Signal<int>(sim.Count);
        var enRoute = new Signal<int>(0);
        var alerts = new Signal<int>(0);
        var delayed = new Signal<int>(0);
        var conflicts = new Signal<int>(0);
        var checksPerSec = new Signal<long>(0);
        var rowsPerSec = new Signal<long>(0);
        var landings = new Signal<long>(0);
        var history = new Signal<double[]>(new double[HistoryLength]);
        var gridCount = new Signal<int>(sim.Count);

        // Inspector (the selected flight, refreshed ten times a second)
        var inspector = new Signal<FlightView?>(null);

        // Grid
        var rows = BuildRows(sim);
        var viewRows = rows;
        var membership = Array.Empty<int>();
        var filtered = false;
        GridApi<SamplePerson>? gridApi = null;
        var selectedId = 0;   // 1-based, for RowClassFn
        var trackedLabel = "";

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(rows),
            GridColumns = new(CreateColumns(api => gridApi ??= api, T)),
            GridOptions = new(new GridOptions<SamplePerson>
            {
                RowHeight = RowHeight,
                HeaderHeight = 40,
                Pagination = false,
                SuppressPaginationPanel = true,
                UseVirtualization = true,
                EnableSorting = true,
                EnableFilter = false,
                SuppressFilterRow = true,
                EnableGrouping = false,
                EnableMaximize = false,
                RowKeySelector = static r => r.Index!,
                RowClassFn = p => p.RowData?.Index == selectedId ? SelectedRowClass : NoRowClass,
            }),
            OnRowClicked = node =>
            {
                if (node.RowData?.Index is { } id) Select(id - 1, fromGrid: true);
            },
        };

        // Frame loop state
        JSSubscription? frameSub = null;
        JSSubscription? radarSub = null;
        var disposed = false;
        var inFlight = false;
        var lastTs = 0.0;
        var windowStart = 0.0;
        var windowFrames = 0;
        var csharpSum = 0.0;
        var simSum = 0.0;
        var hashSum = 0.0;
        var checksSum = 0L;
        var rowsSum = 0L;
        var lastInspector = 0.0;
        var lastMembership = 0.0;
        var flightsChangedAt = 0.0;
        var appliedFlights = sim.Count;
        var historyRing = new double[HistoryLength];
        var historyPos = 0;
        var frame = 0;
        var visibleFirst = 0;
        var visibleCount = 20;
        var cursor = 0;
        var touched = new HashSet<int>(1024);

        new Effect(() =>
        {
            _ = flights.Value;
            flightsChangedAt = lastTs;
        });

        new Effect(() =>
        {
            _ = filter.Value;
            _ = search.Value;
            lastMembership = double.NegativeInfinity;   // refresh on the next frame
        });

        SamplePerson ToRow(int i) => new()
        {
            Index = i + 1,
            PersonId = sim.Callsign(i),
            Company = sim.RouteText(i),
            Age = sim.Altitude(i),
            Sales = sim.Speed(i),
            IntMetricA = sim.Progress(i),
            IntMetricB = sim.Heading(i),
            IntMetricC = (int)sim.StatusOf(i),
            MetricA = sim.Delay(i),
            MetricB = sim.Fuel(i),
        };

        bool Matches(int i, string mode, string query)
        {
            var status = sim.StatusOf(i);
            var ok = mode switch
            {
                "all" => true,
                "enroute" => status == FlightStatus.EnRoute,
                "alert" => status is FlightStatus.Alert or FlightStatus.Conflict,
                "delayed" => status == FlightStatus.Delayed,
                _ => throw new ArgumentOutOfRangeException(nameof(mode)),
            };
            return ok && (query.Length == 0 || sim.Matches(i, query));
        }

        void RefreshMembership()
        {
            var mode = filter.Peek();
            var query = search.Peek().Trim();
            filtered = mode != "all" || query.Length > 0;
            if (!filtered)
            {
                if (!ReferenceEquals(viewRows, rows))
                {
                    viewRows = rows;
                    membership = Array.Empty<int>();
                }

                return;
            }

            var list = new List<int>(Math.Min(sim.Count, 8192));
            for (var i = 0; i < sim.Count; i++)
                if (Matches(i, mode, query)) list.Add(i);
            var next = list.ToArray();
            if (next.AsSpan().SequenceEqual(membership) && !ReferenceEquals(viewRows, rows)) return;
            membership = next;
            var view = new List<SamplePerson>(membership.Length);
            foreach (var i in membership) view.Add(rows[i]);
            viewRows = view;
        }

        async Task ObserveGrid(Task pending)
        {
            try
            {
                await pending;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"AirTrafficPage grid: {ex.Message}");
            }
            finally
            {
                inFlight = false;
            }
        }

        void Push(Task task)
        {
            if (task.IsCompleted) return;
            inFlight = true;
            _ = ObserveGrid(task);
        }

        void UpdateGrid(double ts)
        {
            if (inFlight) return;
            if (ts - lastMembership >= 300)
            {
                lastMembership = ts;
                RefreshMembership();
            }

            touched.Clear();
            // The visible range costs a layout read: refresh it every 8th frame.
            if (frame++ % 8 == 0)
            {
                var packed = (long)BrowserPreferences.GetGridVisibleRange(GridHostId, RowHeight);
                visibleFirst = (int)(packed >> 12);
                visibleCount = (int)(packed & 0xFFF);
            }

            if (gridApi?.GetRowNodes() is IList<RowNode<SamplePerson>> { Count: > 0 } nodes)
            {
                var end = Math.Min(nodes.Count, visibleFirst + (visibleCount > 0 ? visibleCount + 1 : 20));
                for (var v = Math.Clamp(visibleFirst, 0, nodes.Count - 1); v < end; v++)
                {
                    if (nodes[v].RowData is { Index: { } id }) touched.Add(id - 1);
                }
            }

            var sel = selected.Peek();
            if (sel >= 0) touched.Add(sel);
            var n = sim.Count;
            var step = Math.Max(1, n / RowsPerFrame);
            for (var k = 0; k < RowsPerFrame && k < n; k++)
            {
                touched.Add(cursor);
                cursor += step;
                if (cursor >= n) cursor = (cursor + 1) % step;
            }

            foreach (var i in touched)
                if ((uint)i < (uint)n) rows[i] = ToRow(i);
            rowsSum += touched.Count;

            if (filtered)
            {
                for (var k = 0; k < membership.Length; k++) viewRows[k] = rows[membership[k]];
            }

            Push(grid.SetRowDataAsync(viewRows));
        }

        void ScrollGridTo(int index)
        {
            if (gridApi?.GetRowNodes() is not IList<RowNode<SamplePerson>> nodes) return;
            for (var v = 0; v < nodes.Count; v++)
            {
                if (nodes[v].RowData?.Index == index + 1)
                {
                    AtcBrowser.ScrollGridToRow(GridHostId, v, nodes.Count, RowHeight);
                    visibleFirst = v;
                    frame = 1;
                    return;
                }
            }
        }

        void Select(int index, bool fromGrid)
        {
            if ((uint)index >= (uint)sim.Count) return;
            var previous = selected.Peek();
            selectedId = index + 1;
            if ((uint)previous < (uint)sim.Count) rows[previous] = ToRow(previous);
            rows[index] = ToRow(index);
            Scheduler.Batch(() =>
            {
                selected.Value = index;
                inspector.Value = FlightView.Of(sim, index);
            });
            trackedLabel = sim.Callsign(index) + "  " + sim.RouteText(index);
            AtcBrowser.TrackFlight(index, trackedLabel);
            if (!fromGrid) ScrollGridTo(index);
        }

        void OnRadarInput(string message)
        {
            if (disposed) return;
            var parts = message.Split('|');
            switch (parts[0])
            {
                case "pick" when parts.Length == 4:
                    var x = double.Parse(parts[1], CultureInfo.InvariantCulture);
                    var y = double.Parse(parts[2], CultureInfo.InvariantCulture);
                    var radius = double.Parse(parts[3], CultureInfo.InvariantCulture);
                    var index = sim.Nearest(x, y, Math.Max(0.05, radius));
                    if (index >= 0) Select(index, fromGrid: false);
                    break;
                case "storm" when parts.Length == 3:
                    sim.StormLon = double.Parse(parts[1], CultureInfo.InvariantCulture) * 360 - 180;
                    sim.StormLat = 90 - double.Parse(parts[2], CultureInfo.InvariantCulture) * 180;
                    break;
                case "error":
                    Scheduler.Batch(() => radarError.Value = message[6..]);
                    break;
            }
        }

        void ApplyFlightCount(int count)
        {
            if (inFlight) return;
            appliedFlights = count;
            sim.Reset(count);
            rows = BuildRows(sim);
            viewRows = rows;
            membership = Array.Empty<int>();
            filtered = false;
            cursor = 0;
            selectedId = 0;
            lastMembership = double.NegativeInfinity;
            Scheduler.Batch(() =>
            {
                selected.Value = -1;
                inspector.Value = null;
                flightCount.Value = count;
            });
            AtcBrowser.ResetView();
            Push(grid.SetRowDataAsync(rows));
        }

        void ToggleStorm()
        {
            var on = !stormOn.Peek();
            stormOn.Value = on;
            if (!on) return;
            sim.StormLat = 48;
            sim.StormLon = -38;
            toasts.Show(new ToastConfig
            {
                Title = T("Tormenta eléctrica sobre el Atlántico Norte", "Thunderstorm over the North Atlantic"),
                Text = T("Arrástrala sobre el radar: C# recalcula en cada frame qué vuelos quedan dentro.",
                         "Drag it across the radar: C# works out which flights are inside it every frame."),
                ToastType = ToastType.Warning,
                ToastPostion = ToastPostion.BottomRight,
                Duration = 4500,
            });
        }

        void OnFrame(double ts)
        {
            if (disposed) return;
            if (lastTs <= 0)
            {
                lastTs = ts;
                windowStart = ts;
                return;
            }

            var dt = ts - lastTs;
            lastTs = ts;
            if (dt <= 0) return;
            if (dt > 1000)
            {
                // The tab was hidden: start a fresh measurement window.
                windowStart = ts;
                windowFrames = 0;
                return;
            }

            // A slow frame still advances the simulation, by at most 100 ms, so a slow device keeps moving instead of freezing.
            dt = Math.Min(dt, 100);

            var target = (int)Math.Round(flights.Peek());
            if (target != appliedFlights && ts - flightsChangedAt > 350) ApplyFlightCount(target);

            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            sim.StormOn = stormOn.Peek();
            sim.StormRadiusDeg = stormRadius.Peek();
            sim.DetectConflicts = conflictsOn.Peek();
            sim.Step(dt / 1000.0 * timeScale.Peek() * 60.0);
            var n = sim.Count;
            AtcBrowser.DrawRadar(sim.Positions.AsSpan(0, n * 2), sim.Status.AsSpan(0, n), n, sim.StormOn,
                (sim.StormLon + 180) / 360, (90 - sim.StormLat) / 180, sim.StormRadiusDeg);
            Scheduler.Batch(() => UpdateGrid(ts));
            csharpSum += System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            simSum += sim.StepMs;
            hashSum += sim.HashMs;
            checksSum += sim.PairChecks;
            windowFrames++;

            var sel = selected.Peek();
            if (sel >= 0 && ts - lastInspector >= 100)
            {
                lastInspector = ts;
                Scheduler.Batch(() => inspector.Value = FlightView.Of(sim, sel));
                // A landed flight turns around on a new route: keep the radar's label in step.
                var label = sim.Callsign(sel) + "  " + sim.RouteText(sel);
                if (label != trackedLabel)
                {
                    trackedLabel = label;
                    AtcBrowser.TrackFlight(sel, label);
                }
            }

            var elapsed = ts - windowStart;
            if (elapsed < 250) return;
            windowStart = ts;
            var seconds = elapsed / 1000.0;
            var frames = Math.Max(1, windowFrames);
            historyRing[historyPos] = sim.Alerts;
            historyPos = (historyPos + 1) % HistoryLength;
            var bars = new double[HistoryLength];
            for (var i = 0; i < HistoryLength; i++) bars[i] = historyRing[(historyPos + i) % HistoryLength];
            var measured = windowFrames / seconds;
            var cs = csharpSum / frames;
            var sm = simSum / frames;
            var hm = hashSum / frames;
            var cps = (long)Math.Round(checksSum / seconds);
            var rps = (long)Math.Round(rowsSum / seconds);
            windowFrames = 0;
            csharpSum = simSum = hashSum = 0;
            checksSum = rowsSum = 0;
            Scheduler.Batch(() =>
            {
                fps.Value = measured;
                csharpMs.Value = cs;
                simMs.Value = sm;
                hashMs.Value = hm;
                enRoute.Value = sim.EnRoute;
                alerts.Value = sim.Alerts;
                delayed.Value = sim.Delayed;
                conflicts.Value = sim.Conflicts;
                checksPerSec.Value = cps;
                rowsPerSec.Value = rps;
                landings.Value = sim.Landings;
                history.Value = bars;
                gridCount.Value = viewRows.Count;
            });
        }

        OnMount(() =>
        {
            radarSub = AtcBrowser.StartRadar(RadarId, PackAirports(), OnRadarInput);
            frameSub = BrowserPreferences.SubscribeFrames(OnFrame);
        });

        OnCleanup(() =>
        {
            disposed = true;
            frameSub?.Dispose();
            radarSub?.Dispose();
        });

        Node Kpi(string id, Func<string> label, Func<string> value, Func<string>? cssClass = null) =>
            Div(cssClass is null ? Class("atc-kpi") : Class(cssClass),
                Span(Class("atc-kpi-label"), Text(label)),
                Span(Id(id), Class("atc-kpi-value"), Text(value)));

        Node Chip(string value, Func<string> label, Func<int> count, string dot) =>
            new DnetChip
            {
                Value = value,
                ChipSize = ChipSize.Medium,
                Removable = false,
                Selected = new(() => filter.Value == value),
                ChildContent = new Slot(() => Span(Class("atc-chip"),
                    Span(Class("atc-chip-dot atc-dot-" + dot)),
                    Span(Text(label)),
                    Span(Class("atc-chip-count"), Text(() => Integer(count()))))),
            }.Render();

        Node Detail(Func<string> label, Func<FlightView, string> value) =>
            Div(Class("atc-detail"),
                Span(Class("atc-detail-label"), Text(label)),
                Span(Class("atc-detail-value"), Text(() => inspector.Value is { } f ? value(f) : "—")));

        string StatusText(FlightStatus status) => status switch
        {
            FlightStatus.EnRoute => T("En ruta", "En route"),
            FlightStatus.Delayed => T("Retrasado", "Delayed"),
            FlightStatus.Alert => T("Alerta: tormenta", "Alert: storm"),
            FlightStatus.Conflict => T("Alerta: separación", "Alert: separation"),
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

        string StatusClass(FlightStatus status) => status switch
        {
            FlightStatus.EnRoute => "atc-badge atc-badge-enroute",
            FlightStatus.Delayed => "atc-badge atc-badge-delayed",
            FlightStatus.Alert => "atc-badge atc-badge-alert",
            FlightStatus.Conflict => "atc-badge atc-badge-conflict",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

        var historyIndices = new int[HistoryLength];
        for (var i = 0; i < HistoryLength; i++) historyIndices[i] = i;

        double HistoryMax()
        {
            var max = 1.0;
            foreach (var v in history.Value) if (v > max) max = v;
            return max;
        }

        string Percent(int part) => flightCount.Value <= 0 ? "0%" : string.Create(CultureInfo.InvariantCulture, $"{100.0 * part / flightCount.Value:0.##}%");

        var content = Div(Class("atc-shell"),
            Div(Class("atc-hud"),
                Kpi("atc-fps", () => "FPS", () => fps.Value.ToString("0", CultureInfo.InvariantCulture),
                    () => fps.Value >= 55 ? "atc-kpi atc-kpi-fps good" : fps.Value >= 40 ? "atc-kpi atc-kpi-fps warn" : "atc-kpi atc-kpi-fps bad"),
                Kpi("atc-csharp", () => "C# / frame", () => csharpMs.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms"),
                Kpi("atc-sim", () => T("Simulación", "Simulation"), () => simMs.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms"),
                Kpi("atc-hash", () => "Spatial hash", () => hashMs.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms"),
                Kpi("atc-flights", () => T("Vuelos", "Flights"), () => Integer(flightCount.Value)),
                Kpi("atc-enroute", () => T("En ruta", "En route"), () => Integer(enRoute.Value), () => "atc-kpi atc-kpi-enroute"),
                Kpi("atc-alerts", () => T("Alerta", "Alert"), () => Integer(alerts.Value), () => "atc-kpi atc-kpi-alert"),
                Kpi("atc-delayed", () => T("Retrasados", "Delayed"), () => Integer(delayed.Value), () => "atc-kpi atc-kpi-delayed"),
                Kpi("atc-conflicts", () => T("Conflictos", "Conflicts"), () => Integer(conflicts.Value)),
                Kpi("atc-checks", () => T("Comprobaciones/s", "Pair checks/s"), () => Integer(checksPerSec.Value)),
                Kpi("atc-rows", () => T("Filas/s", "Rows/s"), () => Integer(rowsPerSec.Value)),
                Kpi("atc-landings", () => T("Aterrizajes", "Landings"), () => Integer(landings.Value))),
            Div(Class("atc-controls"),
                Div(Class("atc-control"),
                    Span(Class("atc-control-label"), Text(() => T("Vuelos", "Flights"))),
                    new DnetSlider
                    {
                        Value = flights, Min = 10_000, Max = AirTrafficSim.MaxFlights, Step = 10_000, Color = DnetSliderColor.Primary,
                        AriaLabel = new(() => T("Número de vuelos", "Number of flights")), Attributes = [Id("atc-flights-slider")],
                    },
                    Span(Id("atc-flights-readout"), Class("atc-readout"), Text(() => Integer((long)flights.Value)))),
                Div(Class("atc-control"),
                    Span(Class("atc-control-label"), Text(() => T("Tiempo", "Time"))),
                    new DnetSlider
                    {
                        Value = timeScale, Min = 1, Max = 30, Step = 1, Color = DnetSliderColor.Primary,
                        AriaLabel = new(() => T("Minutos simulados por segundo", "Simulated minutes per second")),
                    },
                    Span(Class("atc-readout"), Text(() => ((int)timeScale.Value).ToString(CultureInfo.InvariantCulture) + " min/s"))),
                new DnetButton
                {
                    Size = DnetButtonSize.Small,
                    Variant = new(() => stormOn.Value ? DnetButtonVariant.Filled : DnetButtonVariant.Outlined),
                    OnClick = ToggleStorm,
                    Attributes = [Id("atc-storm"), Class("atc-storm-btn")],
                    ChildContent = new Slot(() => Text(() => stormOn.Value ? T("⛈ Quitar tormenta", "⛈ Clear storm") : T("⛈ Tormenta eléctrica", "⛈ Thunderstorm"))),
                },
                Div(Class(() => stormOn.Value ? "atc-control" : "atc-control atc-muted"),
                    Span(Class("atc-control-label"), Text(() => T("Radio", "Radius"))),
                    new DnetSlider
                    {
                        Value = stormRadius, Min = 3, Max = 25, Step = 1, Color = DnetSliderColor.Danger,
                        AriaLabel = new(() => T("Radio de la tormenta", "Storm radius")),
                    },
                    Span(Class("atc-readout"), Text(() => ((int)stormRadius.Value).ToString(CultureInfo.InvariantCulture) + "°"))),
                Div(Class("atc-control atc-toggle"),
                    new DnetSlideToggle { Value = conflictsOn, Variant = DnetSlideToggleVariant.Lens, Attributes = [Id("atc-conflicts-toggle")] },
                    Span(Class("atc-control-label"), Text(() => T("Conflictos", "Conflicts")))),
                new DnetButton
                {
                    Size = DnetButtonSize.Small,
                    Variant = DnetButtonVariant.Outlined,
                    OnClick = AtcBrowser.ResetView,
                    Attributes = [Id("atc-reset-view")],
                    ChildContent = new Slot(() => Text(() => T("🌍 Vista global", "🌍 World view"))),
                }),
            Div(Class("atc-main"),
                Div(Class("atc-radar-wrap"),
                    Div(Id(RadarId), Class("atc-radar"), Attr("role", "img"),
                        Attr("aria-label", () => T("Radar con ", "Radar showing ") + Integer(flightCount.Value) + T(" vuelos", " flights"))),
                    Div(Class("atc-legend"), Attr("aria-hidden", "true"),
                        Span(Class("atc-legend-item"), Span(Class("atc-chip-dot atc-dot-enroute")), Text(() => T("En ruta", "En route"))),
                        Span(Class("atc-legend-item"), Span(Class("atc-chip-dot atc-dot-delayed")), Text(() => T("Retrasado", "Delayed"))),
                        Span(Class("atc-legend-item"), Span(Class("atc-chip-dot atc-dot-alert")), Text(() => T("Tormenta", "Storm"))),
                        Span(Class("atc-legend-item"), Span(Class("atc-chip-dot atc-dot-conflict")), Text(() => T("Separación", "Separation")))),
                    Div(Class("atc-radar-hint"), Attr("aria-hidden", "true"),
                        Text(() => T("Rueda: zoom · arrastrar: mover · clic: seguir un vuelo · doble clic: vista global",
                                     "Wheel: zoom · drag: pan · click: track a flight · double-click: world view"))),
                    When(() => radarError.Value.Length > 0, () => Div(Class("atc-radar-error"), Attr("role", "alert"),
                        Text(() => T("El radar necesita WebGL: ", "The radar needs WebGL: ") + radarError.Value)))),
                Div(Class("atc-bottom"),
                    Div(Class("atc-grid-pane"),
                        Div(Class("atc-toolbar"),
                            Div(Class("atc-chips"), Attr("role", "group"), Attr("aria-label", () => T("Filtrar por estado", "Filter by status")),
                                new DnetChipList
                                {
                                    OnSelectionChange = chips =>
                                    {
                                        var value = "all";
                                        foreach (var c in chips)
                                            if (c.IsSelected() && c.Value is not null) value = c.Value;
                                        filter.Value = value;
                                    },
                                    ChildContent = new Slot(() => Spread(
                                        Chip("all", () => T("Todos", "All"), () => flightCount.Value, "all"),
                                        Chip("enroute", () => T("En ruta", "En route"), () => enRoute.Value, "enroute"),
                                        Chip("alert", () => T("Alerta", "Alert"), () => alerts.Value, "alert"),
                                        Chip("delayed", () => T("Retrasado", "Delayed"), () => delayed.Value, "delayed"))),
                                }),
                            Input(Id("atc-search"), Class("atc-search"), Attr("type", "search"),
                                Attr("placeholder", () => T("Buscar vuelo o aeropuerto (IBE, MAD…)", "Search flight or airport (IBE, MAD…)")),
                                Attr("aria-label", () => T("Buscar vuelo o aeropuerto", "Search flight or airport")),
                                Value(() => search.Value),
                                On("input", e => search.Value = e.Value ?? ""),
                                OnKeyDown(e =>
                                {
                                    if (e.Key != "Enter") return;
                                    var query = search.Peek().Trim();
                                    if (query.Length == 0) return;
                                    for (var i = 0; i < sim.Count; i++)
                                    {
                                        if (sim.Matches(i, query))
                                        {
                                            Select(i, fromGrid: false);
                                            break;
                                        }
                                    }
                                })),
                            Span(Class("atc-grid-count"), Text(() => Integer(gridCount.Value) + T(" filas", " rows")))),
                        Div(Id(GridHostId), Class("atc-grid-host"), grid)),
                    El("aside", Class("atc-side"),
                        Div(Class("atc-card"),
                            When(() => inspector.Value is null, () => Div(Class("atc-empty"),
                                Span(Class("atc-empty-icon"), "✈"),
                                Span(Text(() => T("Haz clic en un avión del radar o en una fila del grid.", "Click a plane on the radar or a row in the grid."))))),
                            When(() => inspector.Value is not null, () => Div(Class("atc-inspector"),
                                Div(Class("atc-ins-head"),
                                    Span(Id("atc-ins-callsign"), Class("atc-ins-callsign"), Text(() => inspector.Value?.Callsign ?? "")),
                                    Span(Class(() => inspector.Value is { } f ? StatusClass(f.Status) : "atc-badge"),
                                        Text(() => inspector.Value is { } f ? StatusText(f.Status) : ""))),
                                Span(Class("atc-ins-route"), Text(() => inspector.Value?.Cities ?? "")),
                                Div(Class("atc-progress"), Attr("aria-hidden", "true"),
                                    Span(Class("atc-progress-bar"), Style(() => string.Create(CultureInfo.InvariantCulture, $"width:{inspector.Value?.Progress ?? 0}%")))),
                                Div(Class("atc-details"),
                                    Detail(() => T("Altitud", "Altitude"), f => Integer(f.Altitude) + " ft"),
                                    Detail(() => T("Velocidad", "Speed"), f => f.Speed.ToString(CultureInfo.InvariantCulture) + " kt"),
                                    Detail(() => T("Rumbo", "Heading"), f => f.Heading.ToString("000", CultureInfo.InvariantCulture) + "°"),
                                    Detail(() => T("Retraso", "Delay"), f => f.Delay.ToString("0", CultureInfo.InvariantCulture) + " min"),
                                    Detail(() => T("Combustible", "Fuel"), f => f.Fuel.ToString("0", CultureInfo.InvariantCulture) + " %"),
                                    Detail(() => T("Posición", "Position"), f => string.Create(CultureInfo.InvariantCulture, $"{f.Lat:0.00}°, {f.Lon:0.00}°"))),
                                Div(Class("atc-ins-actions"),
                                    new DnetButton
                                    {
                                        Size = DnetButtonSize.Small, Variant = DnetButtonVariant.Outlined,
                                        OnClick = () => { var i = selected.Peek(); if (i >= 0) Select(i, fromGrid: false); },
                                        ChildContent = new Slot(() => Text(() => T("Seguir en radar", "Track on radar"))),
                                    })))),
                        Div(Class("atc-card"),
                            Div(Class("atc-card-head"),
                                Span(Class("atc-card-title"), Text(() => T("Vuelos en alerta", "Flights on alert"))),
                                Span(Class("atc-card-value"), Text(() => Integer(alerts.Value)))),
                            Div(Class("atc-history"), Attr("aria-hidden", "true"),
                                Each(() => historyIndices, static i => i, i =>
                                    Span(Class("atc-history-bar"), Style(() => string.Create(CultureInfo.InvariantCulture,
                                        $"height:{Math.Max(2, history.Value[i] / HistoryMax() * 100):0}%"))))),
                            Div(Class("atc-mix"), Attr("aria-hidden", "true"),
                                Span(Class("atc-mix-seg atc-mix-enroute"), Style(() => "width:" + Percent(enRoute.Value))),
                                Span(Class("atc-mix-seg atc-mix-delayed"), Style(() => "width:" + Percent(delayed.Value))),
                                Span(Class("atc-mix-seg atc-mix-alert"), Style(() => "width:" + Percent(alerts.Value)))))))));

        return new DemoPage
        {
            Actions = new Slot(() => new DemoInsightButton { Insight = DemoInsights.AirTraffic }.Render()),
            Id = "demo-air-traffic",
            Fill = true,
            Title = () => T("Torre de control global", "Global Air Traffic Control"),
            Category = () => "Demos",
            Description = () => T(
                "Hasta 100.000 vuelos simulados en C# compilado a WebAssembly: rutas de círculo máximo entre aeropuertos reales, detección de conflictos con un spatial hash y una tormenta que puedes arrastrar. Un radar WebGL y un BlgGrid sincronizado se actualizan en cada frame, en el mismo hilo.",
                "Up to 100,000 flights simulated in C# compiled to WebAssembly: great-circle routes between real airports, conflict detection with a spatial hash and a storm you can drag. A WebGL radar and a synchronized BlgGrid update every frame, on the same thread."),
            ChildContent = new Slot(() => content),
        }.Render();
    }

    private static List<SamplePerson> BuildRows(AirTrafficSim sim)
    {
        var list = new List<SamplePerson>(sim.Count);
        for (var i = 0; i < sim.Count; i++)
        {
            list.Add(new SamplePerson
            {
                Index = i + 1,
                PersonId = sim.Callsign(i),
                Company = sim.RouteText(i),
                Age = sim.Altitude(i),
                Sales = sim.Speed(i),
                IntMetricA = sim.Progress(i),
                IntMetricB = sim.Heading(i),
                IntMetricC = (int)sim.StatusOf(i),
                MetricA = sim.Delay(i),
                MetricB = sim.Fuel(i),
            });
        }

        return list;
    }

    private static string PackAirports()
    {
        var b = new StringBuilder();
        foreach (var a in AirTrafficSim.Airports)
        {
            b.Append(a.Code).Append('|')
                .Append(((a.Lon + 180) / 360).ToString("0.#####", CultureInfo.InvariantCulture)).Append('|')
                .Append(((90 - a.Lat) / 180).ToString("0.#####", CultureInfo.InvariantCulture)).Append('|')
                .Append(a.Weight.ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        return b.ToString();
    }

    private static List<GridColumn<SamplePerson>> CreateColumns(Action<GridApi<SamplePerson>> captureApi, Func<string, string, string> T)
    {
        static string StatusStyle(CellParams<SamplePerson> p) => (FlightStatus)p.RowData!.IntMetricC switch
        {
            FlightStatus.EnRoute => "color:#0891b2;font-weight:600;",
            FlightStatus.Delayed => "color:#d97706;font-weight:700;",
            FlightStatus.Alert => "color:#dc2626;font-weight:700;",
            FlightStatus.Conflict => "color:#c026d3;font-weight:700;",
            _ => "",
        };

        static string DelayStyle(CellParams<SamplePerson> p) => p.RowData!.MetricA >= 15
            ? "color:#d97706;font-weight:600;font-variant-numeric:tabular-nums;"
            : "font-variant-numeric:tabular-nums;";

        static string FuelStyle(CellParams<SamplePerson> p) => p.RowData!.MetricB < 20
            ? "color:#dc2626;font-weight:600;font-variant-numeric:tabular-nums;"
            : "font-variant-numeric:tabular-nums;";

        string Status(SamplePerson r) => (FlightStatus)r.IntMetricC switch
        {
            FlightStatus.EnRoute => T("En ruta", "En route"),
            FlightStatus.Delayed => T("Retrasado", "Delayed"),
            FlightStatus.Alert => T("Tormenta", "Storm"),
            FlightStatus.Conflict => T("Separación", "Separation"),
            _ => "",
        };

        var cols = new List<GridColumn<SamplePerson>>(9);
        void Add(string header, string field, int width, Func<SamplePerson, object> read, CellDataType type,
            bool isDecimal = false, Func<CellParams<SamplePerson>, string>? style = null)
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
                CellStyleFn = style,
                CellDataType = type,
                IsDecimalCellDataType = isDecimal,
                Sortable = true,
                EnableSimpleFilter = false,
                EnableAdvancedFilter = false,
            });
        }

        Add(T("Vuelo", "Flight"), "Flight", 110, static r => r.PersonId, CellDataType.Text);
        Add(T("Ruta", "Route"), "Route", 120, static r => r.Company, CellDataType.Text);
        Add(T("Estado", "Status"), "Status", 120, Status, CellDataType.Text, style: StatusStyle);
        Add(T("Altitud (ft)", "Altitude (ft)"), "Altitude", 120, static r => r.Age!, CellDataType.Number);
        Add(T("Velocidad (kt)", "Speed (kt)"), "Speed", 125, static r => r.Sales!, CellDataType.Number);
        Add(T("Rumbo", "Heading"), "Heading", 95, static r => r.IntMetricB, CellDataType.Number);
        Add(T("Retraso (min)", "Delay (min)"), "Delay", 125, static r => r.MetricA, CellDataType.Number, isDecimal: true, style: DelayStyle);
        Add(T("Combustible %", "Fuel %"), "Fuel", 130, static r => r.MetricB, CellDataType.Number, isDecimal: true, style: FuelStyle);
        Add(T("Progreso %", "Progress %"), "Progress", 115, static r => r.IntMetricA, CellDataType.Number);
        return cols;
    }

    /// <summary>A snapshot of one flight for the inspector.</summary>
    private sealed record FlightView(
        string Callsign, string Cities, FlightStatus Status, int Altitude, int Speed, int Heading, double Delay, double Fuel,
        int Progress, double Lat, double Lon)
    {
        public static FlightView Of(AirTrafficSim sim, int i) => new(
            sim.Callsign(i), sim.RouteCities(i), sim.StatusOf(i), sim.Altitude(i), sim.Speed(i), sim.Heading(i), sim.Delay(i), sim.Fuel(i),
            sim.Progress(i), sim.Lat(i), sim.Lon(i));
    }
}
