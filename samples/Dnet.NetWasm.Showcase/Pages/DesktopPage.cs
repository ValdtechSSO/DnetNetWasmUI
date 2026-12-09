using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /Desktop — a Liquid Glass desktop in the browser, as a stress test: draggable, resizable windows that each run a live app
/// (views of one 1,000,000-cell reactive workbook, BlgGrid markets ticking every frame, a control center of Dnet components),
/// one requestAnimationFrame loop for all of them, a HUD of real measurements and a "storm" that opens windows until the frame
/// rate drops below 50 FPS.
/// </summary>
internal sealed class DesktopPage : Component
{
    private const string DeskId = "dk-desktop";
    private const string LayerId = "dk-layer";
    private const string ShellId = "dk-shell";
    private const int HudWindowMs = 500;
    private const int StormWindowMs = 250;
    private const int StormMinFps = 50;
    private const int StormMaxWindows = 120;
    private const int SparkLength = 48;
    private const int CrowdedWindows = 6;

    /// <summary>Sheet edits a second for a load of 0–100: quadratic, 300/s at full load.</summary>
    internal static double EditsPerSecond(double load) => Math.Round(load * load * 0.03);

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var localizer = Inject<DnetLocalizer>();
        var toasts = Inject<IToastService>();
        string T(string es, string en) => s.Culture.Language == "en" ? en : es;

        var ctx = new DeskContext { T = T };
        var windows = new Signal<IReadOnlyList<DeskWindow>>(Array.Empty<DeskWindow>());
        var nextId = 1;
        var numbers = new int[3];

        // HUD
        var fps = new Signal<double>(0);
        var p95 = new Signal<double>(0);
        var csharpMs = new Signal<double>(0);
        var blocking = new Signal<double>(0);
        var domNodes = new Signal<int>(0);
        var signalsPerSec = new Signal<long>(0);
        var formulasPerSec = new Signal<long>(0);
        var ticksPerSec = new Signal<long>(0);
        var memory = new Signal<string>("—");
        var clock = new Signal<string>(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture));
        var spark = new Signal<double[]>(new double[SparkLength]);
        var storming = new Signal<bool>(false);
        var record = new Signal<int>(0);
        var stormStatus = new Signal<string>("");

        // Frame loop state
        JSSubscription? frameSub = null;
        JSSubscription? blockingSub = null;
        JSSubscription? deskSub = null;
        var disposed = false;
        var lastTs = 0.0;
        var windowStart = 0.0;
        var windowFrames = 0;
        var blockingAccum = 0.0;
        var workMsSum = 0.0;
        var deltas = new double[256];
        var deltaCount = 0;
        var sparkRing = new double[SparkLength];
        var sparkPos = 0;
        var memoryAvailable = true;

        // Storm state: open two windows, let them settle for one window, measure the next one.
        var stormPhase = 0;
        var stormBest = 0;
        var stormLows = 0;
        var stormKind = 0;

        int OpenCount() => windows.Peek().Count;

        int CountOf(DeskApp app)
        {
            var n = 0;
            foreach (var w in windows.Peek())
                if (w.App == app) n++;
            return n;
        }

        void Open(DeskApp app, bool scatter)
        {
            // Sheets cascade from the left; markets and control centers from the right.
            var slot = OpenCount() % 8;
            var fromRight = app != DeskApp.Sheet;
            var window = new DeskWindow
            {
                Id = nextId++,
                App = app,
                Number = ++numbers[(int)app],
                X = scatter ? -1 : 16 + slot * 34,
                Y = scatter ? -1 : 16 + slot * 30 + (app == DeskApp.Control ? 150 : 0),
                Right = scatter || !fromRight ? -1 : 16 + slot * 34 + (app == DeskApp.Control ? 24 : 0),
            };
            windows.Value = [.. windows.Peek(), window];
        }

        void Close(DeskWindow window)
        {
            var list = new List<DeskWindow>(windows.Peek());
            list.Remove(window);
            windows.Value = list;
        }

        void CloseAll()
        {
            Scheduler.Batch(() =>
            {
                windows.Value = Array.Empty<DeskWindow>();
                if (storming.Peek()) StopStorm(announce: false);
            });
            GC.Collect();
        }

        ctx.Open = app => Open(app, scatter: false);
        ctx.CloseAll = CloseAll;

        void StartStorm()
        {
            stormPhase = 0;
            stormBest = 0;
            stormLows = 0;
            storming.Value = true;
            stormStatus.Value = T("Abriendo ventanas…", "Opening windows…");
            toasts.Show(new ToastConfig
            {
                Title = T("Tormenta en marcha", "Storm started"),
                Text = T("Se abren ventanas hasta que el escritorio baje de 50 FPS.", "Windows keep opening until the desktop drops below 50 FPS."),
                ToastType = ToastType.Information,
                ToastPostion = ToastPostion.BottomRight,
                Duration = 3500,
            });
        }

        void StopStorm(bool announce)
        {
            storming.Value = false;
            if (stormBest > record.Peek()) record.Value = stormBest;
            stormStatus.Value = "";
            if (!announce) return;
            toasts.Show(new ToastConfig
            {
                Title = string.Format(CultureInfo.InvariantCulture, T("Récord: {0} ventanas", "Record: {0} windows"), stormBest),
                Text = string.Format(CultureInfo.InvariantCulture,
                    T("{0} ventanas vivas a ≥{1} FPS: {2} hojas sobre 1.000.000 de celdas y {3} mercados en vivo.",
                      "{0} live windows at ≥{1} FPS: {2} sheets over 1,000,000 cells and {3} live markets."),
                    stormBest, StormMinFps, CountOf(DeskApp.Sheet), CountOf(DeskApp.Market)),
                ToastType = ToastType.Success,
                ToastPostion = ToastPostion.BottomRight,
                Duration = 6000,
            });
        }

        void StormStep(double measuredFps)
        {
            switch (stormPhase)
            {
                case 0:
                    // Sheets and markets alternate; every fifth window is a control center.
                    for (var i = 0; i < 2 && OpenCount() < StormMaxWindows; i++)
                    {
                        var kind = stormKind++ % 5 == 4 ? DeskApp.Control : stormKind % 2 == 0 ? DeskApp.Market : DeskApp.Sheet;
                        Open(kind, scatter: true);
                    }

                    stormPhase = 1;
                    break;
                case 1:
                    stormPhase = 2;
                    break;
                default:
                    stormPhase = 0;
                    if (measuredFps >= StormMinFps)
                    {
                        stormLows = 0;
                        stormBest = Math.Max(stormBest, OpenCount());
                        stormStatus.Value = string.Format(CultureInfo.InvariantCulture,
                            T("{0} ventanas · {1:0} FPS", "{0} windows · {1:0} FPS"), OpenCount(), measuredFps);
                        if (OpenCount() >= StormMaxWindows) StopStorm(announce: true);
                    }
                    else if (++stormLows >= 2)
                    {
                        StopStorm(announce: true);
                    }
                    else
                    {
                        stormPhase = 2;   // measure once more before giving up
                    }

                    break;
            }
        }

        void UpdateHud(double ts, double elapsed)
        {
            var seconds = elapsed / 1000.0;
            var measuredFps = windowFrames / seconds;
            var n = Math.Min(deltaCount, deltas.Length);
            var sorted = new double[n];
            Array.Copy(deltas, sorted, n);
            Array.Sort(sorted);
            var p = n > 0 ? sorted[Math.Min(n - 1, (int)Math.Ceiling(n * 0.95) - 1)] : 0;

            sparkRing[sparkPos] = measuredFps;
            sparkPos = (sparkPos + 1) % SparkLength;
            var bars = new double[SparkLength];
            for (var i = 0; i < SparkLength; i++) bars[i] = sparkRing[(sparkPos + i) % SparkLength];

            var memoryText = memory.Peek();
            if (memoryAvailable)
            {
                try
                {
                    var managed = GC.GetTotalMemory(false) / 1048576.0;
                    var heap = DesktopBrowser.JsHeapMegabytes();
                    memoryText = heap >= 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0} + {1:0} MB", managed, heap)
                        : string.Format(CultureInfo.InvariantCulture, "{0:0} MB", managed);
                }
                catch (Exception)
                {
                    memoryAvailable = false;
                    memoryText = "—";
                }
            }

            var nodes = DesktopBrowser.DomNodeCount();
            var signalRate = (long)Math.Round(ctx.SignalWrites / seconds);
            var formulaRate = (long)Math.Round(ctx.Formulas / seconds);
            var tickRate = (long)Math.Round(ctx.Ticks / seconds);
            var blockingRate = blockingAccum / seconds;
            var workPerFrame = windowFrames > 0 ? workMsSum / windowFrames : 0;
            workMsSum = 0;
            ctx.SignalWrites = 0;
            ctx.Formulas = 0;
            ctx.Ticks = 0;
            blockingAccum = 0;
            windowFrames = 0;
            deltaCount = 0;

            Scheduler.Batch(() =>
            {
                fps.Value = measuredFps;
                p95.Value = p;
                csharpMs.Value = workPerFrame;
                blocking.Value = blockingRate;
                domNodes.Value = nodes;
                signalsPerSec.Value = signalRate;
                formulasPerSec.Value = formulaRate;
                ticksPerSec.Value = tickRate;
                memory.Value = memoryText;
                spark.Value = bars;
                clock.Value = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
                if (storming.Peek()) StormStep(measuredFps);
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
                deltaCount = 0;
                return;
            }

            deltas[deltaCount++ % deltas.Length] = dt;
            windowFrames++;

            var workStart = System.Diagnostics.Stopwatch.GetTimestamp();
            Scheduler.Batch(() =>
            {
                if (ctx.HasBook && CountOf(DeskApp.Sheet) > 0)
                {
                    var book = ctx.Book;
                    if (ctx.AutoEdit.Peek()) book.AutoEdit(EditsPerSecond(ctx.Load.Peek()), dt, ts);
                    ctx.Formulas += book.Flush();
                }

                ctx.RunFrame(ts);
            });
            workMsSum += System.Diagnostics.Stopwatch.GetElapsedTime(workStart).TotalMilliseconds;

            var elapsed = ts - windowStart;
            if (elapsed >= (storming.Peek() ? StormWindowMs : HudWindowMs))
            {
                windowStart = ts;
                UpdateHud(ts, elapsed);
            }
        }

        OnMount(() =>
        {
            deskSub = DesktopBrowser.AttachDesktop(DeskId, LayerId);
            blockingSub = BrowserPreferences.ObserveBlockingTime(delta => blockingAccum += delta);
            frameSub = BrowserPreferences.SubscribeFrames(OnFrame);
            Scheduler.Batch(() =>
            {
                Open(DeskApp.Sheet, scatter: false);
                Open(DeskApp.Market, scatter: false);
                Open(DeskApp.Control, scatter: false);
            });
        });

        OnCleanup(() =>
        {
            disposed = true;
            frameSub?.Dispose();
            blockingSub?.Dispose();
            deskSub?.Dispose();
        });

        string AppIcon(DeskApp app) => app switch
        {
            DeskApp.Sheet => "▦",
            DeskApp.Market => "↗",
            DeskApp.Control => "◐",
            _ => throw new ArgumentOutOfRangeException(nameof(app)),
        };

        string AppClass(DeskApp app) => app switch
        {
            DeskApp.Sheet => "dk-window dk-app-sheet",
            DeskApp.Market => "dk-window dk-app-market",
            DeskApp.Control => "dk-window dk-app-control",
            _ => throw new ArgumentOutOfRangeException(nameof(app)),
        };

        string Title(DeskWindow w) => w.App switch
        {
            DeskApp.Sheet => T("Hoja", "Sheet") + " " + w.Number.ToString(CultureInfo.InvariantCulture) + " — " + T("Libro de 1M celdas", "1M-cell workbook"),
            DeskApp.Market => T("Mercado", "Market") + " " + w.Number.ToString(CultureInfo.InvariantCulture) + " — BlgGrid · 10.000",
            DeskApp.Control => T("Centro de control", "Control center"),
            _ => throw new ArgumentOutOfRangeException(nameof(w)),
        };

        (int W, int H) Size(DeskWindow w) => (w.App, w.X < 0 && w.Right < 0) switch
        {
            (DeskApp.Sheet, false) => (700, 440),
            (DeskApp.Sheet, true) => (470, 300),
            (DeskApp.Market, false) => (540, 340),
            (DeskApp.Market, true) => (460, 290),
            (DeskApp.Control, _) => (350, 420),
            _ => throw new ArgumentOutOfRangeException(nameof(w)),
        };

        Node AppContent(DeskWindow w) => w.App switch
        {
            DeskApp.Sheet => new DeskSheetView { Ctx = ctx, Window = w }.Render(),
            DeskApp.Market => new DeskMarketView { Ctx = ctx, Window = w }.Render(),
            DeskApp.Control => new DeskControlView { Ctx = ctx }.Render(),
            _ => throw new ArgumentOutOfRangeException(nameof(w)),
        };

        Node WindowFrame(DeskWindow w)
        {
            var size = Size(w);
            var appClass = AppClass(w.App);
            return Div(Id(w.DomId),
                Class(() => w.Minimized.Value ? appClass + " minimized" : w.Maximized.Value ? appClass + " maximized" : appClass),
                Attr("role", "region"), Attr("aria-label", () => Title(w)),
                Attr("data-x", w.X.ToString(CultureInfo.InvariantCulture)), Attr("data-y", w.Y.ToString(CultureInfo.InvariantCulture)),
                Attr("data-w", size.W.ToString(CultureInfo.InvariantCulture)), Attr("data-h", size.H.ToString(CultureInfo.InvariantCulture)),
                Attr("data-right", w.Right.ToString(CultureInfo.InvariantCulture)), Attr("data-seq", w.Id.ToString(CultureInfo.InvariantCulture)),
                Div(Class("dk-titlebar"),
                    Span(Class("dk-title-icon"), Attr("aria-hidden", "true"), AppIcon(w.App)),
                    Span(Class("dk-title-text"), Text(() => Title(w))),
                    Div(Class("dk-title-actions"),
                        Button(Type("button"), Class("dk-tbtn dk-tbtn-min"), Attr("aria-label", () => T("Minimizar", "Minimize")),
                            OnClick(() => w.Minimized.Value = true)),
                        Button(Type("button"), Class("dk-tbtn dk-tbtn-max"),
                            Attr("aria-label", () => w.Maximized.Value ? T("Restaurar", "Restore") : T("Maximizar", "Maximize")),
                            OnClick(() =>
                            {
                                w.Maximized.Value = !w.Maximized.Peek();
                                DesktopBrowser.FocusWindow(w.DomId, w.Maximized.Peek());
                            })),
                        Button(Type("button"), Class("dk-tbtn dk-tbtn-close"), Attr("aria-label", () => T("Cerrar", "Close")),
                            OnClick(() => Close(w))))),
                Div(Class("dk-wbody"), AppContent(w)),
                Div(Class("dk-resize"), Attr("aria-hidden", "true")));
        }

        Node Launcher(DeskApp app, string id, Func<string> label) =>
            Button(Type("button"), Id(id), Class("dk-launch"), Attr("title", label), Attr("aria-label", label),
                OnClick(() => Open(app, scatter: false)),
                Span(Class("dk-launch-icon"), Attr("aria-hidden", "true"), AppIcon(app)));

        Node Kpi(string id, Func<string> label, Func<string> value, Func<string>? cssClass = null) =>
            Div(cssClass is null ? Class("dk-kpi") : Class(cssClass),
                Span(Class("dk-kpi-label"), Text(label)),
                Span(Id(id), Class("dk-kpi-value"), Text(value)));

        var sparkIndices = new int[SparkLength];
        for (var i = 0; i < SparkLength; i++) sparkIndices[i] = i;

        string Integer(long value) => localizer.Culture.FormatInteger(value, grouped: true);

        var content = Div(Id(ShellId), Class("dk-shell"),
            Div(Class("dk-hud"),
                Kpi("dk-fps", () => "FPS", () => fps.Value.ToString("0", CultureInfo.InvariantCulture),
                    () => fps.Value >= 55 ? "dk-kpi dk-kpi-fps good" : fps.Value >= 40 ? "dk-kpi dk-kpi-fps warn" : "dk-kpi dk-kpi-fps bad"),
                Div(Class("dk-spark"), Attr("aria-hidden", "true"),
                    Each(() => sparkIndices, static i => i, i =>
                        Span(Class("dk-spark-bar"), Style(() => string.Create(CultureInfo.InvariantCulture,
                            $"height:{Math.Clamp(spark.Value[i] / 1.2, 2, 100):0}%"))))),
                Kpi("dk-p95", () => "p95", () => p95.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms"),
                Kpi("dk-csharp", () => T("C# / frame", "C# / frame"), () => csharpMs.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms"),
                Kpi("dk-blocking", () => T("Bloqueo", "Blocking"), () => blocking.Value.ToString("0", CultureInfo.InvariantCulture) + " ms/s"),
                Kpi("dk-windows", () => T("Ventanas", "Windows"), () => windows.Value.Count.ToString(CultureInfo.InvariantCulture)),
                Kpi("dk-dom", () => T("Nodos DOM", "DOM nodes"), () => Integer(domNodes.Value)),
                Kpi("dk-signals", () => T("Señales/s", "Signals/s"), () => Integer(signalsPerSec.Value)),
                Kpi("dk-formulas", () => T("Fórmulas/s", "Formulas/s"), () => Integer(formulasPerSec.Value)),
                Kpi("dk-ticks", () => T("Filas/s", "Rows/s"), () => Integer(ticksPerSec.Value)),
                Kpi("dk-memory", () => T("Memoria", "Memory"), () => memory.Value)),
            Div(Class("dk-controls"),
                Div(Class("dk-load"),
                    Span(Class("dk-control-label"), Text(() => T("Carga", "Load"))),
                    new DnetSlider
                    {
                        Value = ctx.Load,
                        Min = 0,
                        Max = 100,
                        Step = 1,
                        Color = DnetSliderColor.Primary,
                        AriaLabel = new(() => T("Carga del sistema", "System load")),
                        Attributes = [Id("dk-load-slider")],
                    },
                    Span(Id("dk-load-readout"), Class("dk-load-readout"), Text(() => ((int)ctx.Load.Value).ToString(CultureInfo.InvariantCulture) + "%"))),
                new DnetButton
                {
                    Size = DnetButtonSize.Small,
                    Variant = new(() => storming.Value ? DnetButtonVariant.Filled : DnetButtonVariant.Outlined),
                    OnClick = () => { if (storming.Peek()) StopStorm(announce: true); else StartStorm(); },
                    Attributes = [Id("dk-storm"), Class("dk-storm-btn")],
                    ChildContent = new Slot(() => Text(() => storming.Value ? T("■ Detener tormenta", "■ Stop storm") : T("⚡ Tormenta", "⚡ Storm"))),
                },
                new DnetButton
                {
                    Size = DnetButtonSize.Small,
                    Variant = DnetButtonVariant.Outlined,
                    OnClick = () => DesktopBrowser.ToggleFullscreen(ShellId),
                    Attributes = [Id("dk-fullscreen")],
                    ChildContent = new Slot(() => Text(() => T("⛶ Pantalla completa", "⛶ Full screen"))),
                },
                new DnetButton
                {
                    Size = DnetButtonSize.Small,
                    Variant = DnetButtonVariant.Outlined,
                    OnClick = CloseAll,
                    Attributes = [Id("dk-close-all")],
                    ChildContent = new Slot(() => Text(() => T("Cerrar todo", "Close all"))),
                },
                Span(Id("dk-storm-status"), Class("dk-storm-status"), Attr("role", "status"),
                    Text(() => storming.Value ? stormStatus.Value
                        : record.Value > 0 ? string.Format(CultureInfo.InvariantCulture, T("Récord: {0} ventanas a ≥50 FPS", "Record: {0} windows at ≥50 FPS"), record.Value)
                        : T("Pulsa Tormenta para buscar el límite", "Press Storm to find the limit")))),
            Div(Id(DeskId),
                Class(() => "dk-desktop" + (ctx.Glass.Value ? " glass" : "") + (ctx.Wallpaper.Value ? " animated" : "")
                    + (windows.Value.Count > CrowdedWindows ? " crowded" : "")),
                Div(Class("dk-wallpaper"), Attr("aria-hidden", "true"),
                    Span(Class("dk-aurora a1")), Span(Class("dk-aurora a2")), Span(Class("dk-aurora a3"))),
                Div(Id(LayerId), Class("dk-layer"),
                    Each(() => windows.Value, static w => w.Id, WindowFrame)),
                Div(Class("dk-taskbar"),
                    Div(Class("dk-launchers"),
                        Launcher(DeskApp.Sheet, "dk-open-sheet", () => T("Nueva hoja", "New sheet")),
                        Launcher(DeskApp.Market, "dk-open-market", () => T("Nuevo mercado", "New market")),
                        Launcher(DeskApp.Control, "dk-open-control", () => T("Centro de control", "Control center"))),
                    Div(Class("dk-tasks"),
                        Each(() => windows.Value, static w => w.Id, w =>
                            Button(Type("button"), Class(() => w.Minimized.Value ? "dk-task min" : "dk-task"),
                                Attr("title", () => Title(w)),
                                OnClick(() =>
                                {
                                    w.Minimized.Value = false;
                                    DesktopBrowser.FocusWindow(w.DomId, w.Maximized.Peek());
                                }),
                                Span(Class("dk-task-icon"), Attr("aria-hidden", "true"), AppIcon(w.App)),
                                Span(Class("dk-task-text"), Text(() => Title(w)))))),
                    Div(Class("dk-clock"), Text(() => clock.Value)))));

        return new DemoPage
        {
            Actions = new Slot(() => new DemoInsightButton { Insight = DemoInsights.Desktop }.Render()),
            Id = "demo-desktop",
            Fill = true,
            Title = () => T("Escritorio Liquid Glass", "Liquid Glass Desktop"),
            Category = () => "Demos",
            Description = () => T(
                "Un escritorio entero en C# compilado a WebAssembly: ventanas que se arrastran y redimensionan, hojas sobre un libro reactivo de 1.000.000 de celdas, mercados BlgGrid en vivo y un centro de control con componentes Dnet. Sube la carga o pulsa Tormenta para buscar el límite.",
                "A whole desktop in C# compiled to WebAssembly: draggable, resizable windows, sheets over one reactive 1,000,000-cell workbook, live BlgGrid markets and a control center of Dnet components. Raise the load or press Storm to find the limit."),
            ChildContent = new Slot(() => content),
        }.Render();
    }
}
