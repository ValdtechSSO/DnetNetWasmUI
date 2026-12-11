using System;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>The selected method: its time in the selection, who calls it and what it calls. Each neighbour is a link to itself.</summary>
internal sealed class InspectorView : Component
{
    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();

        Node Measure(Func<string> label, Func<double> ms) =>
            Div(Class("tv-measure"),
                Div(Span(Text(label)), Strong(Text(() => ui.Duration(ms()))), Span(Class("tv-measure-share"), Text(() => ui.Percent(ms(), store.Selection.Value.Ms)))),
                Span(Class("tv-meter tv-meter-wide"), Span(Style(() =>
                {
                    var whole = store.Selection.Value.Ms;
                    return FormattableString.Invariant($"width:{(whole > 0 ? Math.Min(100, ms() / whole * 100) : 0):0.##}%");
                }))));

        Node Neighbours(Func<string> title, Func<Neighbour[]> read, Func<string> none) =>
            Div(Class("tv-neighbours"),
                H3(Text(title)),
                Ul(Each(() => (System.Collections.Generic.IReadOnlyList<Neighbour>)read(), neighbour => neighbour.Method, neighbour =>
                {
                    // The panel is narrow: the name without its namespace, which the tooltip gives.
                    var (scope, name) = Ui.Split(store.MethodName(neighbour.Method));
                    return Li(Button(Type("button"), Class("tv-neighbour"), Attr("title", scope + name),
                        Disabled(neighbour.Method < 0),
                        OnClick(() => store.SelectedMethod.Value = neighbour.Method),
                        Span(Class("tv-dot tv-dot-" + (neighbour.Method < 0 ? 1 : store.Category(neighbour.Method)))),
                        Span(Class("tv-method"), name),
                        Span(Class("tv-neighbour-ms"), ui.Duration(neighbour.Ms))));
                })),
                When(() => read().Length == 0, () => P(Class("tv-empty-inline"), Text(none))));

        string CategoryName(byte category) => category switch
        {
            0 => ui.T("Fuera del código gestionado", "Outside managed code"),
            1 => ui.T("Sin símbolos", "No symbols"),
            2 => ui.T("Tu código", "Your code"),
            _ => ".NET",
        };

        return El("aside", Class("tv-panel tv-inspector"), Id("tv-inspector"), Attr("aria-label", () => ui.T("Método seleccionado", "Selected method")),
            When(() => store.SelectedMethod.Value < 0,
                () => Div(Class("tv-inspector-empty"),
                    Chrome.Icon(Chrome.Search, "tv-icon tv-icon-xl"),
                    Strong(Text(() => ui.T("Elige un método", "Pick a method"))),
                    P(Text(() => ui.T(
                        "Haz clic en una caja del flame graph, en una fila del árbol o en la tabla de métodos para ver su tiempo, quién lo llama y a qué llama.",
                        "Click a box in the flame graph, a row of the tree or the methods table to see its time, who calls it and what it calls.")))),
                () => Div(Class("tv-inspector-body"),
                    Div(Class("tv-inspector-head"),
                        Span(Class("tv-eyebrow"), Text(() => ui.T("Método seleccionado", "Selected method"))),
                        Button(Type("button"), Class("tv-icon-button"), Id("tv-inspector-close"),
                            Attr("aria-label", () => ui.T("Quitar la selección", "Clear the selection")),
                            OnClick(() => store.SelectedMethod.Value = -1), Chrome.Icon(Chrome.Close))),
                    H2(Class("tv-inspector-name"), Id("tv-inspector-name"),
                        Span(Class("tv-method-scope"), Text(() => Ui.Split(store.MethodName(store.SelectedMethod.Value)).Scope)),
                        Text(() => Ui.Split(store.MethodName(store.SelectedMethod.Value)).Name)),
                    Div(Class("tv-tags"),
                        Span(Class(() => "tv-tag tv-tag-" + store.Category(store.SelectedMethod.Value)),
                            Span(Class(() => "tv-dot tv-dot-" + store.Category(store.SelectedMethod.Value))),
                            Text(() => CategoryName(store.Category(store.SelectedMethod.Value)))),
                        When(() => store.SelectedMethod.Value >= 2 && store.SelectedMethod.Value < store.MethodModules.Length && store.MethodModules[store.SelectedMethod.Value].Length > 0,
                            () => Span(Class("tv-tag"), Text(() => store.SelectedMethod.Value >= 0 && store.SelectedMethod.Value < store.MethodModules.Length
                                ? store.MethodModules[store.SelectedMethod.Value] : "")))),
                    Measure(() => ui.T("Propio", "Self"), () =>
                    {
                        _ = store.Hot.Value;
                        return store.Find(store.SelectedMethod.Value)?.SelfMs ?? 0;
                    }),
                    Measure(() => ui.T("Total, con lo que llama", "Total, with what it calls"), () =>
                    {
                        _ = store.Hot.Value;
                        return store.Find(store.SelectedMethod.Value)?.TotalMs ?? 0;
                    }),
                    Neighbours(() => ui.T("Lo llaman", "Called by"), () => store.Detail.Value?.Callers ?? [],
                        () => ui.T("Nadie en esta selección.", "Nobody in this selection.")),
                    Neighbours(() => ui.T("Llama a", "Calls"), () => store.Detail.Value?.Callees ?? [],
                        () => ui.T("No llama a nada más: es una hoja.", "It calls nothing else: it is a leaf.")))));
    }
}
