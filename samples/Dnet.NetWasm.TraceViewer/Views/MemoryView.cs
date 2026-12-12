using System;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>The garbage collector's side of the trace: collections, pauses, the heap after each one and what was allocated.</summary>
internal sealed class MemoryView : Component
{
    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();
        var trace = store.Trace.Peek()!;

        OnMount(TraceBrowser.MountHeap);
        OnCleanup(TraceBrowser.Unmount);

        Node Tile(Func<string> label, Func<string> value, Func<string> note) =>
            Div(Class("tv-kpi"), Span(Class("tv-kpi-label"), Text(label)), Strong(Class("tv-kpi-value"), Text(value)), Span(Class("tv-kpi-note"), Text(note)));

        var collections = trace.Gen0 + trace.Gen1 + trace.Gen2;
        var allocations = store.Allocations.Peek();
        var largest = allocations.Count > 0 ? allocations[0].Bytes : 0;
        var shown = Math.Min(allocations.Count, 14);
        var rows = Div(Class("tv-alloc"));
        for (var i = 0; i < shown; i++)
        {
            var allocation = allocations[i];
            rows.Add(Div(Class("tv-alloc-row"),
                Span(Class("tv-alloc-type"), Attr("title", allocation.Type), allocation.Type),
                Span(Class("tv-meter"), Span(Style(FormattableString.Invariant($"width:{(largest > 0 ? allocation.Bytes / largest * 100 : 0):0.##}%")))),
                Span(Class("tv-alloc-bytes"), Text(() => ui.Megabytes(allocation.Bytes))),
                Span(Class("tv-alloc-share"), Text(() => ui.Percent(allocation.Bytes, trace.AllocatedBytes)))));
        }

        return Div(Class("tv-pane tv-memory-pane"), Id("tv-memory"),
            Div(Class("tv-memory-tiles"),
                Tile(() => ui.T("Colecciones", "Collections"), () => ui.Integer(collections),
                    () => "gen 0: " + ui.Integer(trace.Gen0) + " · gen 1: " + ui.Integer(trace.Gen1) + " · gen 2: " + ui.Integer(trace.Gen2)),
                Tile(() => ui.T("Tiempo en pausa", "Time paused"), () => ui.Duration(trace.PauseMs),
                    () => ui.Percent(trace.PauseMs, trace.DurationMs) + ui.T(" de la traza · ", " of the trace · ") + ui.Integer(trace.Pauses) + ui.T(" pausas", " pauses")),
                Tile(() => ui.T("Pausa más larga", "Longest pause"), () => ui.Duration(trace.LongestPauseMs),
                    () => ui.T("la aplicación entera se detiene", "the whole application stops")),
                Tile(() => ui.T("Memoria asignada", "Memory allocated"), () => trace.AllocatedBytes > 0 ? ui.Megabytes(trace.AllocatedBytes) : "–",
                    () => trace.AllocatedBytes > 0
                        ? ui.T("según los eventos GCAllocationTick", "from the GCAllocationTick events")
                        : ui.T("la traza no trae eventos de asignación", "the trace has no allocation events"))),
            Div(Class("tv-memory-grid"),
                Section(Class("tv-card"),
                    H3(Text(() => ui.T("Tamaño del heap después de cada colección", "Heap size after each collection"))),
                    collections > 0
                        ? Div(Class("tv-heap-stage"), El("canvas", Id("tv-heap"), Attr("role", "img"), Attr("aria-label",
                            () => ui.T("Tamaño del heap gestionado a lo largo de la traza", "Size of the managed heap along the trace"))))
                        : P(Class("tv-empty-inline"), Text(() => ui.T("No hubo colecciones durante la traza.", "There were no collections during the trace.")))),
                Section(Class("tv-card"),
                    H3(Text(() => ui.T("Tipos que más memoria asignan", "Types that allocate the most"))),
                    shown > 0
                        ? rows
                        : P(Class("tv-empty-inline"), Text(() => ui.T(
                            "Esta traza no incluye eventos de asignación. Captúrala con --profile gc-verbose para verlos.",
                            "This trace has no allocation events. Capture it with --profile gc-verbose to see them."))))));
    }
}
