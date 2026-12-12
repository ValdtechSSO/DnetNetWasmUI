using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Virtualize;
using NetWasm.UI;
using NetWasm.UI.Dom;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>
/// The call tree, top down. The engine keeps which nodes are open and sends only the visible rows; DnetVirtualize puts in the
/// document the ones in view, so a tree with a hundred thousand nodes costs what the screen shows.
/// </summary>
internal sealed class CallTreeView : Component
{
    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();

        Node Row(TreeRow row)
        {
            var (scope, name) = Ui.Split(store.MethodName(row.Method));
            var total = store.Selection.Peek().Ms;
            var share = total > 0 ? row.TotalMs / total * 100 : 0;
            return Div(Class(() => store.SelectedMethod.Value == row.Method ? "tv-tree-row is-selected" : "tv-tree-row"),
                Attr("role", "row"), Attr("aria-level", (row.Depth + 1).ToString()),
                row.HasCallees ? Attr("aria-expanded", row.Open ? "true" : "false") : Spread(),
                OnClick(() => store.SelectedMethod.Value = row.Method),
                Div(Class("tv-tree-name"), Attr("role", "gridcell"), Style($"padding-left:{row.Depth * 14 + 4}px"),
                    row.HasCallees
                        ? Button(Type("button"), Class("tv-tree-toggle"),
                            Attr("aria-label", () => row.Open ? ui.T("Contraer", "Collapse") : ui.T("Expandir", "Expand")),
                            On("click", _ => TraceBrowser.TreeAction("toggle", row.Node), ListenerFlags.StopPropagation),
                            Chrome.Icon(row.Open ? Chrome.ChevronDown : Chrome.ChevronRight))
                        : Span(Class("tv-tree-leaf")),
                    Span(Class("tv-dot tv-dot-" + store.Category(row.Method))),
                    Span(Class("tv-method"), Attr("title", scope + name), Span(Class("tv-method-scope"), scope), name)),
                Div(Class("tv-tree-number"), Attr("role", "gridcell"), ui.Duration(row.TotalMs)),
                Div(Class("tv-tree-share"), Attr("role", "gridcell"),
                    Span(Class("tv-meter"), Span(Style(FormattableString.Invariant($"width:{share:0.##}%")))), Span(ui.Number(share, 1) + " %")),
                Div(Class("tv-tree-number"), Attr("role", "gridcell"), row.SelfMs > 0 ? ui.Duration(row.SelfMs) : "–"));
        }

        var list = new DnetVirtualize<TreeRow>
        {
            Items = new(() => (ICollection<TreeRow>)store.Tree.Value),
            ItemSize = 28f,
            OverscanCount = 20,
            ItemContent = Row,
        };

        return Div(Class("tv-pane tv-tree-pane"), Id("tv-tree"),
            Div(Class("tv-pane-actions"),
                new DnetButton
                {
                    Variant = DnetButtonVariant.Outlined,
                    Size = DnetButtonSize.Small,
                    Attributes = [Id("tv-tree-hot")],
                    OnClick = () => TraceBrowser.TreeAction("hot", 0),
                    IconContent = new Slot(() => Chrome.Icon(Chrome.Flame)),
                    ChildContent = new Slot(() => Text(() => ui.T("Abrir el camino más costoso", "Open the costliest path"))),
                },
                new DnetButton
                {
                    Variant = DnetButtonVariant.Outlined,
                    Size = DnetButtonSize.Small,
                    Attributes = [Id("tv-tree-collapse")],
                    OnClick = () => TraceBrowser.TreeAction("collapse", 0),
                    ChildContent = new Slot(() => Text(() => ui.T("Contraer todo", "Collapse all"))),
                },
                Span(Class("tv-hint"), Text(() => ui.Integer(store.Tree.Value.Count) + ui.T(" filas visibles", " visible rows")))),
            Div(Class("tv-tree-head"), Attr("role", "row"),
                Div(Attr("role", "columnheader"), Text(() => ui.T("Método", "Method"))),
                Div(Class("tv-tree-number"), Attr("role", "columnheader"), Text(() => "Total")),
                Div(Attr("role", "columnheader"), Text(() => ui.T("% de la selección", "% of the selection"))),
                Div(Class("tv-tree-number"), Attr("role", "columnheader"), Text(() => ui.T("Propio", "Self")))),
            Div(Class("tv-tree-scroll"), Id("tv-tree-scroll"), Attr("role", "treegrid"),
                Attr("aria-label", () => ui.T("Árbol de llamadas", "Call tree")), list.Render()));
    }
}
