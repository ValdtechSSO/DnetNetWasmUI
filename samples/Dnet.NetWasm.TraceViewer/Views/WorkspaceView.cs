using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.PillTabs;
using Dnet.NetWasm.Components.SlideToggle;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>
/// A loaded trace: what it adds up to, the threads over time (where a time range and a thread are chosen), and the views of the
/// chosen samples (flame graph, call tree, methods, memory) beside the inspector of the selected method.
/// </summary>
internal sealed class WorkspaceView : Component
{
    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();
        var trace = store.Trace.Peek()!;

        OnMount(TraceBrowser.MountWorkspace);
        OnCleanup(TraceBrowser.Unmount);

        double managedMs = 0, threadMs = 0;
        foreach (var thread in trace.Threads)
        {
            managedMs += thread.ManagedMs;
            threadMs += thread.Ms;
        }

        Node Tile(Func<string> label, Func<string> value, Func<string> note, string id, string className = "tv-kpi") =>
            Div(Class(className), Span(Class("tv-kpi-label"), Text(label)), Strong(Class("tv-kpi-value"), Id(id), Text(value)),
                Span(Class("tv-kpi-note"), Text(note)));

        Node Key(string className, Func<string> label) => Span(Class("tv-key"), Span(Class("tv-key-mark " + className)), Text(label));

        Content Chip(Func<bool> shown, Func<string> label, Action clear, string id) =>
            When(shown, () => Span(Class("tv-chip"), Id(id), Span(Text(label)),
                Button(Type("button"), Attr("aria-label", () => ui.T("Quitar el filtro", "Remove the filter")), OnClick(clear), Chrome.Icon(Chrome.Close))));

        var tabs = new DnetPillTabs<string>
        {
            Value = store.View,
            AriaLabel = new(() => ui.T("Vistas", "Views")),
            Items = new(() => new List<DnetPillTabItem<string>>
            {
                new("flame", "Flame graph"),
                new("tree", ui.T("Árbol de llamadas", "Call tree")),
                // The count follows the selection: how many methods have time in it.
                new("methods", ui.T("Métodos", "Methods"), store.Hot.Value.Count),
                new("memory", ui.T("Memoria", "Memory")),
            }),
        };

        return Div(Class("tv-workspace"), Id("tv-workspace"),
            Header(Class("tv-bar"),
                Chrome.Brand(),
                Div(Class("tv-file"), Id("tv-file"),
                    Strong(trace.Name),
                    Span(Text(() => ui.Megabytes(trace.Bytes) + (trace.Complete ? "" : ui.T(" · incompleta", " · incomplete"))))),
                Div(Class("tv-bar-actions"),
                    new DnetButton
                    {
                        Variant = DnetButtonVariant.Outlined,
                        Size = DnetButtonSize.Small,
                        Attributes = [Id("tv-open")],
                        OnClick = TraceBrowser.PickFile,
                        IconContent = new Slot(() => Chrome.Icon(Chrome.Upload)),
                        ChildContent = new Slot(() => Text(() => ui.T("Abrir otra", "Open another"))),
                    },
                    Button(Type("button"), Class("tv-icon-button"), Id("tv-close"),
                        Attr("aria-label", () => ui.T("Cerrar la traza", "Close the trace")), Attr("title", () => ui.T("Cerrar la traza", "Close the trace")),
                        OnClick(store.Close), Chrome.Icon(Chrome.Close)),
                    Chrome.LanguageSwitch(ui),
                    Chrome.ThemeSwitch(ui, store))),

            Section(Class("tv-kpis"), Attr("aria-label", () => ui.T("Resumen de la traza", "Trace summary")),
                Tile(() => ui.T("Duración", "Duration"), () => ui.Duration(trace.DurationMs),
                    () => ui.Integer(trace.Events) + ui.T(" eventos", " events"), "tv-kpi-duration"),
                Tile(() => ui.T("Tiempo de hilo", "Thread time"), () => ui.Duration(store.Selection.Value.Ms),
                    () => ui.Integer(store.Selection.Value.Samples) + ui.T(" muestras en la selección", " samples in the selection"), "tv-kpi-time"),
                Tile(() => ui.T("En código gestionado", "In managed code"), () => ui.Percent(managedMs, threadMs),
                    () => ui.T("del tiempo de ", "of the time of ") + ui.Integer(trace.Threads.Length) + ui.T(" hilos", " threads"), "tv-kpi-managed"),
                Tile(() => ui.T("Métodos", "Methods"), () => ui.Integer(trace.Methods),
                    () => ui.Integer(trace.Modules) + ui.T(" módulos · ", " modules · ") + ui.Integer(trace.CallNodes) + ui.T(" nodos de llamada", " call nodes"), "tv-kpi-methods"),
                Tile(() => ui.T("Recolector de basura", "Garbage collector"), () => ui.Integer(trace.Gen0 + trace.Gen1 + trace.Gen2),
                    () => ui.Duration(trace.PauseMs) + ui.T(" en pausa · máx. ", " paused · max ") + ui.Duration(trace.LongestPauseMs), "tv-kpi-gc"),
                Tile(() => ui.T("Lector en C#", "C# reader"),
                    () => ui.Integer(trace.Bytes / 1048576 / Math.Max(trace.ParseMs, 0.01) * 1000) + " MB/s",
                    () => ui.Megabytes(trace.Bytes) + ui.T(" leídos y analizados en ", " read and analysed in ") + ui.Duration(trace.ParseMs + trace.BuildMs),
                    "tv-kpi-engine", "tv-kpi tv-kpi-accent")),

            Section(Class("tv-panel tv-timeline-panel"),
                Div(Class("tv-panel-head"),
                    H2(Text(() => ui.T("Actividad por hilo", "Activity by thread"))),
                    Span(Class("tv-hint"), Text(() => ui.T(
                        "Arrastra sobre la línea de tiempo para elegir un intervalo · clic en un hilo para ver solo ese",
                        "Drag over the timeline to choose a time range · click a thread to see only that one"))),
                    Div(Class("tv-chips"),
                        Chip(() => store.Thread.Value >= 0,
                            () => store.Thread.Value >= 0 && store.Thread.Value < trace.Threads.Length
                                ? trace.Threads[store.Thread.Value].Label + " · " + trace.Threads[store.Thread.Value].Id : "",
                            () => store.Thread.Value = -1, "tv-chip-thread"),
                        Chip(() => store.HasRange,
                            () => ui.Duration(store.RangeFrom.Value) + " – " + ui.Duration(store.RangeTo.Value),
                            () =>
                            {
                                store.RangeFrom.Value = 0;
                                store.RangeTo.Value = 0;
                            }, "tv-chip-range")),
                    Div(Class("tv-legend"),
                        Key("is-activity", () => ui.T("Código gestionado", "Managed code")),
                        Key("is-idle", () => ui.T("Nativo o en espera", "Native or waiting")),
                        Key("is-gc", () => ui.T("Pausa del GC", "GC pause")))),
                Div(Class("tv-timeline-scroll"),
                    El("canvas", Id("tv-timeline"), Attr("role", "img"), Attr("aria-label", () => ui.T(
                        "Actividad de cada hilo a lo largo de la traza. La tabla de métodos y el árbol de llamadas muestran los mismos datos como texto.",
                        "Activity of each thread along the trace. The methods table and the call tree show the same data as text."))))),

            Div(Class("tv-main"),
                Section(Class("tv-panel tv-views"),
                    Div(Class("tv-toolbar"),
                        Div(Id("tv-tabs"), tabs.Render()),
                        Div(Class("tv-toolbar-tools"),
                            Span(Class("tv-engine"), Id("tv-engine"),
                                Attr("title", () => ui.T(
                                    "Lo que tardó el motor en C#, en el Web Worker, en recalcular el flame graph, el árbol y los métodos para el último cambio",
                                    "How long the C# engine, in the Web Worker, took to recompute the flame graph, the tree and the methods for the last change")),
                                Chrome.Icon(Chrome.Bolt), Text(() => ui.Number(store.Selection.Value.EngineMs, 1) + " ms")),
                            Label(Class("tv-search"),
                                Chrome.Icon(Chrome.Search),
                                Input(Type("search"), Id("tv-search"), Attr("autocomplete", "off"), Attr("spellcheck", "false"),
                                    Attr("placeholder", () => ui.T("Buscar un método…", "Find a method…")),
                                    Attr("aria-label", () => ui.T("Buscar un método", "Find a method")),
                                    Value(() => store.SearchText.Value), OnInput(e => store.SearchText.Value = e.Value)),
                                Span(Class("tv-search-count"), Id("tv-search-count"), Text(() => store.SearchMatches.Value < 0 ? "" : ui.Integer(store.SearchMatches.Value)))),
                            new DnetSlideToggle
                            {
                                Value = store.ManagedOnly,
                                Attributes = [Id("tv-managed-only")],
                                ChildContent = new Slot(() => Text(() => ui.T("Solo código gestionado", "Managed only"))),
                            })),
                    // The flame graph's canvas stays mounted so its zoom survives a visit to another view.
                    Div(Class(() => store.View.Value == "flame" ? "tv-pane tv-flame-pane" : "tv-pane tv-flame-pane is-hidden"),
                        Div(Class("tv-flame-stage"),
                            El("canvas", Id("tv-flame"), Attr("role", "img"), Attr("aria-label", () => ui.T(
                                "Flame graph: cada caja es un método y su ancho, el tiempo que pasó en él y en lo que llama. El árbol de llamadas muestra lo mismo como texto.",
                                "Flame graph: each box is a method and its width, the time spent in it and in what it calls. The call tree shows the same as text."))),
                            When(() => store.Zoomed.Value, () => Div(Class("tv-flame-zoom"), new DnetButton
                            {
                                Size = DnetButtonSize.Small,
                                Attributes = [Id("tv-zoom-reset")],
                                OnClick = TraceBrowser.ResetZoom,
                                IconContent = new Slot(() => Chrome.Icon(Chrome.Expand)),
                                ChildContent = new Slot(() => Text(() => ui.T("Ver todo", "Show all"))),
                            })),
                            When(() => store.Selection.Value.Samples == 0 && store.Selection.Value.EngineMs > 0,
                                () => P(Class("tv-empty"), Text(() => trace.Samples == 0
                                    ? ui.T("Esta traza no tiene muestras de CPU. Captúrala con el proveedor Microsoft-DotNETCore-SampleProfiler (el perfil por defecto de dotnet-trace).",
                                        "This trace has no CPU samples. Capture it with the Microsoft-DotNETCore-SampleProfiler provider (dotnet-trace's default profile).")
                                    : ui.T("No hay muestras en esta selección.", "There are no samples in this selection."))))),
                        Div(Class("tv-flame-foot"),
                            Div(Class("tv-legend"),
                                Key("is-app", () => ui.T("Tu código", "Your code")),
                                Key("is-framework", () => ".NET"),
                                Key("is-native", () => ui.T("Nativo o en espera", "Native or waiting"))),
                            Span(Class("tv-hint"), Text(() => ui.T(
                                "Doble clic amplía un método · Ctrl o ⌘ + rueda hace zoom · arrastra para moverte",
                                "Double-click zooms into a method · Ctrl or ⌘ + wheel zooms · drag to pan"))))),
                    When(() => store.View.Value == "tree", () => new CallTreeView().Render()),
                    When(() => store.View.Value == "methods", () => new MethodsView().Render()),
                    When(() => store.View.Value == "memory", () => new MemoryView().Render())),
                new InspectorView().Render()));
    }
}
