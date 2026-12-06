using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Tabs.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tabs;

/// <summary>
/// Material-style tabs: a header of tab labels with keyboard navigation and scroll buttons when the
/// labels overflow, and the selected tab's content below. Port of Dnet.Blazor's <c>DnetTabGroup</c>
/// (same <c>mat-tab-*</c> markup). Measurements use the framework's <c>GetRect</c> instead of JS interop.
/// </summary>
public sealed class DnetTabGroup : Component
{
    internal static readonly Context<DnetTabGroup?> Current = new("DnetTabGroup", null);

    private readonly Signal<IReadOnlyList<DnetTab>> tabs = new(Array.Empty<DnetTab>());
    private readonly Signal<int> selectedId = new(1);
    private readonly Signal<bool> showPagination = new(false);
    private readonly Signal<double> scrollDistance = new(0);
    private readonly Signal<bool> disableBefore = new(true);
    private readonly Signal<bool> disableAfter = new(true);
    private readonly Signal<string> transformX = new("0px");
    private readonly Dictionary<DnetTab, Element> labels = new();
    private Element labelContainer = null!;

    /// <summary>The <see cref="DnetTab"/>s.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>The id of the tab to select; a later change selects that tab.</summary>
    public Prop<int> SelectedTabId { get; set; } = 0;

    /// <summary>Draws a border under the header.</summary>
    public Prop<bool> TabHeaderBorder { get; set; } = false;

    /// <summary>Raised after the user selects a tab.</summary>
    public Action<TabClikedEventData>? OnTabClicked { get; set; }

    /// <summary>The registered tabs.</summary>
    public List<DnetTab> GetTabs() => new(tabs.Peek());

    /// <inheritdoc />
    protected override Node Build()
    {
        var initial = SelectedTabId.Value;
        selectedId.Value = initial > 0 ? initial : 1;
        Provide(Current, this);

        new Effect(() =>
        {
            var requested = SelectedTabId.Value;
            var registered = tabs.Value;
            if (requested > 0 && registered.Any(t => t.Id == requested) && selectedId.Peek() != requested) selectedId.Value = requested;
        });

        var ordered = new Computed<IReadOnlyList<DnetTab>>(() => tabs.Value.OrderBy(t => t.Order).ToList());
        var active = new Computed<IReadOnlyList<DnetTab?>>(() => new[] { tabs.Value.FirstOrDefault(t => t.Id == selectedId.Value) });

        labelContainer = Div(Class("mat-tab-label-container"),
            Div(Class("mat-tab-list"), Style(() => "transform: translateX(" + transformX.Value + ")"),
                Div(Class("mat-tab-labels"), Attr("role", "tablist"),
                    Each(ordered, t => t, Label)),
                El("mat-ink-bar")));

        OnMount(Measure);

        return Div(Class("mat-tab-group"), Splat(Attributes),
            Div(Class(() => showPagination.Value ? "mat-tab-header mat-tab-header-pagination-controls-enabled" : "mat-tab-header"),
                Style(() => "border-bottom:" + (TabHeaderBorder.Value ? "1px solid rgba(0,0,0,.12)" : "none")),
                Paginator("mat-tab-header-pagination-before", disableBefore, -1),
                labelContainer,
                Paginator("mat-tab-header-pagination-after", disableAfter, 1)),
            Div(Class("mat-tab-body-wrapper"), Attr("role", "tabpanel"),
                Attr("id", () => "dnet-tab-panel-" + Number(selectedId.Value)),
                Attr("aria-labelledby", () => "dnet-tab-" + Number(selectedId.Value)),
                Attr("tabindex", "0"),
                Each(active, t => t?.Id ?? 0, t => Div(Class("mat-tab-body-content"), t?.ChildContent is { } content ? content : Spread()))),
            ChildContent is null ? Spread() : ChildContent);
    }

    private Node Label(DnetTab tab)
    {
        Element label = null!;
        label = Div(
            Class(() => DnetClasses.Join("mat-tab-label mat-focus-indicator",
                DnetClasses.When(selectedId.Value == tab.Id, "mat-tab-label-active"),
                DnetClasses.When(tab.Disabled.Value, "mat-tab-disabled"))),
            Attr("role", "tab"),
            Id("dnet-tab-" + Number(tab.Id)),
            // Dnet.Blazor writes aria-selected="" / aria-disabled="" (empty = undefined in ARIA); see ADR-0007.
            Attr("aria-selected", () => selectedId.Value == tab.Id ? "true" : "false"),
            Attr("aria-controls", "dnet-tab-panel-" + Number(tab.Id)),
            Attr("aria-disabled", () => tab.Disabled.Value ? "true" : null),
            Attr("tabindex", () => selectedId.Value == tab.Id && !tab.Disabled.Value ? "0" : "-1"),
            Attr("style", () => tab.IsHidden.Value ? "display:none" : null),
            OnClick(() => TabClicked(tab)),
            OnKeyDown(e => KeyDown(tab, e.Key)),
            Div(Class("mat-tab-label-content"),
                tab.HeaderTemplate is { } factory ? factory() : Span(Text(() => tab.Label.Value ?? ""))));
        labels[tab] = label;
        OnCleanup(() => labels.Remove(tab));
        return label;
    }

    private Node Paginator(string side, Signal<bool> disabled, int direction) =>
        Html.Button(Disabled(() => disabled.Value),
            Class(() => "mat-tab-header-pagination " + side + (disabled.Value ? " mat-tab-header-pagination-disabled" : "")),
            OnClick(() =>
            {
                var view = labelContainer.GetRect().Width;
                ScrollTo(scrollDistance.Peek() + direction * view / 3);
            }),
            Div(Class("mat-tab-header-pagination-chevron")));

    internal void AddTab(DnetTab tab)
    {
        var current = tabs.Peek();
        var id = 1;
        foreach (var t in current) id = Math.Max(id, t.Id + 1);
        tab.Id = id;
        tabs.Value = new List<DnetTab>(current) { tab };
    }

    internal void RemoveTab(DnetTab tab)
    {
        var remaining = tabs.Peek().Where(t => !ReferenceEquals(t, tab)).ToList();
        tabs.Value = remaining;
        if (selectedId.Peek() == tab.Id)
        {
            var replacement = remaining.OrderBy(t => t.Order).FirstOrDefault(t => !t.Disabled.Value);
            selectedId.Value = replacement?.Id ?? 0;
        }
    }

    /// <summary>Selects <paramref name="tab"/> as a user click does, unless it is disabled.</summary>
    public void TabClicked(DnetTab tab)
    {
        if (tab is null) throw new ArgumentNullException(nameof(tab));
        if (tab.Disabled.Value) return;
        selectedId.Value = tab.Id;
        ScrollToLabel(tab);
        OnTabClicked?.Invoke(new TabClikedEventData { TabId = tab.Id });
    }

    private void KeyDown(DnetTab tab, string key)
    {
        var candidates = tabs.Peek().Where(t => !t.Disabled.Value && !t.IsHidden.Value).OrderBy(t => t.Order).ToList();
        var index = candidates.IndexOf(tab);
        if (index < 0) return;
        DnetTab? next = key switch
        {
            "ArrowRight" or "ArrowDown" => candidates[(index + 1) % candidates.Count],
            "ArrowLeft" or "ArrowUp" => candidates[(index - 1 + candidates.Count) % candidates.Count],
            "Home" => candidates[0],
            "End" => candidates[candidates.Count - 1],
            "Enter" or " " => tab,
            _ => null,
        };
        if (next is null) return;
        TabClicked(next);
        if (labels.TryGetValue(next, out var element)) element.Focus();
    }

    // Dnet.Blazor measures once after the first render (scrollWidth of the list, container width).
    private void Measure()
    {
        showPagination.Value = TotalLabelWidth() > labelContainer.GetRect().Width;
        CheckScrollingControls();
    }

    private double TotalLabelWidth()
    {
        double total = 0;
        foreach (var label in labels.Values) total += label.GetRect().Width;
        return total;
    }

    private double MaxScrollDistance() => TotalLabelWidth() - Math.Round(labelContainer.GetRect().Width);

    private void ScrollTo(double position)
    {
        scrollDistance.Value = Math.Max(0, Math.Min(MaxScrollDistance(), position));
        UpdateTransform();
        CheckScrollingControls();
    }

    private void ScrollToLabel(DnetTab tab)
    {
        if (!labels.TryGetValue(tab, out var label)) return;
        var container = labelContainer.GetRect();
        var rect = label.GetRect();
        // Offset inside the (translated) list = position relative to the container plus the scroll.
        var before = Math.Round(rect.Left - container.Left + scrollDistance.Peek());
        var after = before + Math.Round(rect.Width);
        var visibleBefore = scrollDistance.Peek();
        var visibleAfter = visibleBefore + container.Width;
        if (before < visibleBefore) scrollDistance.Value = scrollDistance.Peek() - (visibleBefore - before + 60);
        else if (after > visibleAfter) scrollDistance.Value = scrollDistance.Peek() + (after - visibleAfter + 60);
        UpdateTransform();
        CheckScrollingControls();
    }

    private void CheckScrollingControls()
    {
        disableBefore.Value = scrollDistance.Peek() == 0;
        disableAfter.Value = scrollDistance.Peek() == MaxScrollDistance();
    }

    // Dnet.Blazor writes $"-{Convert.ToInt32(distance)}px" after any scroll (so 0 becomes "-0px").
    private void UpdateTransform() => transformX.Value = "-" + Number((int)Math.Round(scrollDistance.Peek(), MidpointRounding.ToEven)) + "px";

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
