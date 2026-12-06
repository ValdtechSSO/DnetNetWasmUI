using System;
using System.Collections.Generic;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.ExpansionPanel;

/// <summary>
/// An accordion of <see cref="DnetExpansionPanelItem"/>s: several open at once (<see cref="Multi"/>) or one
/// at a time. Port of Dnet.Blazor's <c>DnetExpansionPanel</c>, including its public methods.
/// </summary>
public sealed class DnetExpansionPanel : Component
{
    internal static readonly Context<DnetExpansionPanel?> Current = new("DnetExpansionPanel", null);

    private readonly List<DnetExpansionPanelItem> items = new();
    private DnetExpansionPanelItem? lastOpened;
    private int nextId;

    /// <summary>Raised after the user expands or collapses an item.</summary>
    public Action<DnetExpansionPanelItem>? OnExpandedChanged { get; set; }

    /// <summary>The items.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Flat (joined) or Spacing (an expanded item separates).</summary>
    public Prop<ExpansionPanelDisplayMode> ExpansionPanelDisplayMode { get; set; } = ExpansionPanel.ExpansionPanelDisplayMode.Flat;

    /// <summary>Whether several items can be expanded at once.</summary>
    public bool Multi { get; set; } = true;

    /// <summary>The registered items, in order; an item's id is its 1-based registration number.</summary>
    public IReadOnlyList<DnetExpansionPanelItem> Items => items;

    /// <inheritdoc />
    protected override Node Build()
    {
        Provide(Current, this);
        return Div(Class("dnet-accordion"), Splat(Attributes), ChildContent is null ? Spread() : ChildContent);
    }

    internal int Add(DnetExpansionPanelItem item)
    {
        items.Add(item);
        return ++nextId;
    }

    internal void Remove(DnetExpansionPanelItem item)
    {
        items.Remove(item);
        if (ReferenceEquals(lastOpened, item)) lastOpened = null;
    }

    /// <summary>Expands or collapses every item. With <see cref="Multi"/> off, expanding all does nothing.</summary>
    public void ExpandAll(bool expand)
    {
        if (!Multi && expand) return;
        if (!Multi && !expand) lastOpened = null;
        Scheduler.Batch(() => { foreach (var item in items) item.Expand(expand); });
    }

    /// <summary>Expands or collapses the items with the given ids. Ignored when <see cref="Multi"/> is off.</summary>
    public void ExpandPanels(List<int> panelItemIds, bool expand)
    {
        if (!Multi && panelItemIds.Count > 0) return;
        Scheduler.Batch(() =>
        {
            foreach (var item in items)
            {
                if (panelItemIds.Contains(item.Id)) item.Expand(expand);
            }
        });
    }

    /// <summary>
    /// Applies the single-open rule after <paramref name="item"/> changed and raises
    /// <see cref="OnExpandedChanged"/>, as Dnet.Blazor does after a user toggle.
    /// </summary>
    public void CloseLastOpenedPanel(DnetExpansionPanelItem item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        if (!Multi && item.IsExpanded() && lastOpened is not null && !ReferenceEquals(lastOpened, item)) lastOpened.Expand(false);
        if (item.IsExpanded()) lastOpened = item;
        OnExpandedChanged?.Invoke(item);
    }
}
