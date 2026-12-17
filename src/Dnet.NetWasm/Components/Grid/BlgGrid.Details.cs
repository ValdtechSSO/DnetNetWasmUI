using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Grid;

// Row detail panels. Not in Dnet.Blazor (ADR-0020).
//
// Every row of the grid has the same height: the virtual window, its spacers and the browser's scroll position are whole rows. An
// expanded row therefore gets rows of its own after it, as many as its panel's height takes, and the panel is drawn over them, across
// the three zones. Those rows are in the page's rows only (renderedRowNodes), after pagination: they are not data, not counted by the
// paginator, and each zone renders one empty cell for them.
public sealed partial class BlgGrid<TItem>
{
    private static readonly List<BlgDetailPanel> NoDetailPanels = new();

    // The expanded rows: by stable key when the grid has a RowKeySelector, so that they stay expanded when the data is replaced,
    // else by the data object (or, for a value type, by the row).
    private readonly Dictionary<object, DetailState> expandedByKey = new();
    private readonly Dictionary<object, DetailState> expandedByRef = new(ReferenceEqualityComparer.Instance);
    private List<RowNode<TItem>> pageRowNodes = new();
    private int detailSlotCount;
    private long nextDetailId = -1;

    private sealed class DetailState
    {
        public RowNode<TItem>[] Slots = [];
        public BlgDetailPanel? Panel;
    }

    /// <summary>An expanded row's panel: its content is built once for the row, and its place follows the virtual window.</summary>
    internal sealed class BlgDetailPanel
    {
        private readonly Signal<string> style = new("");
        private readonly Slot<RowNode<TItem>> template;

        public BlgDetailPanel(RowNode<TItem> row, Slot<RowNode<TItem>> template, string id)
        {
            Row = row;
            Data = row.RowData;
            this.template = template;
            Id = id;
        }

        public RowNode<TItem> Row { get; }

        public TItem? Data { get; }

        public string Id { get; }

        public string Style => style.Value;

        public bool IsFor(RowNode<TItem> row, Slot<RowNode<TItem>> current) =>
            ReferenceEquals(Row, row) && ReferenceEquals(template, current) && EqualityComparer<TItem?>.Default.Equals(Data, row.RowData);

        public void Place(int top, int height)
        {
            // Where rows are cards (a theme's row gap, radius and border), the panel is one too: it takes the rows' tokens.
            var next = "position: absolute; left: 0; right: 0; top: " + Px(top) + "; height: calc(" + Px(height)
                + " - var(--_row-gap, 0px)); margin-block: calc(var(--_row-gap, 0px) / 2); z-index: 102; box-sizing: border-box; overflow: auto;"
                + " padding: var(--dnet-grid-detail-padding, 12px 16px); border-radius: var(--_row-radius, 0px); background: "
                + "var(--dnet-grid-detail-background-color, var(--dnet-grid-cell-default-background-color, var(--blg-cell-default-background-color, var(--dnet-sys-surface))))"
                + "; border: var(--dnet-grid-row-border, 1px solid transparent); border-bottom: var(--dnet-grid-row-border, "
                + "var(--dnet-grid-cell-border-bottom, var(--blg-cell-border-bottom, 1px solid var(--dnet-sys-border))));";
            if (style.Peek() != next) style.Value = next;
        }

        public Content Content() => template.With(Row);
    }

    /// <summary>
    /// Raised when the user or the app expands or collapses a row's detail panel. The rows that
    /// <see cref="GridOptions{TItem}.DetailExpandSingle"/> or <see cref="CollapseAllRowDetailsAsync"/> collapse are not reported.
    /// </summary>
    public Action<RowDetailToggledData<TItem>>? OnRowDetailToggled { get; set; }

    internal bool HasRowDetails => GridOptions.Value.DetailTemplate is not null;

    // The zone whose first column holds the expand button: the first one with columns.
    internal Pinned DetailToggleZone => pinnedLeft ? Pinned.Left : Pinned.None;

    internal bool HasExpandedDetails => expandedByKey.Count + expandedByRef.Count > 0;

    private static object DetailRef(RowNode<TItem> row) => !typeof(TItem).IsValueType && row.RowData is not null ? row.RowData : row;

    private DetailState? FindDetail(RowNode<TItem> row)
    {
        if (row.StableKey is { } key) return expandedByKey.TryGetValue(key, out var keyed) ? keyed : null;
        return expandedByRef.TryGetValue(DetailRef(row), out var state) ? state : null;
    }

    /// <summary>Whether the row can show a detail panel: the grid has a detail template and the row is a data row that
    /// <see cref="GridOptions{TItem}.CanExpandRow"/> accepts.</summary>
    public bool CanExpandRowDetail(RowNode<TItem> rowNode)
    {
        if (rowNode is null) throw new ArgumentNullException(nameof(rowNode));
        var options = Options;
        return options.DetailTemplate is not null && !rowNode.IsGroup && !rowNode.IsDetail && rowNode.RowData is not null
            && options.CanExpandRow?.Invoke(rowNode.RowData) != false;
    }

    /// <summary>Whether the row's detail panel is expanded.</summary>
    public bool IsRowDetailExpanded(RowNode<TItem> rowNode)
    {
        if (rowNode is null) throw new ArgumentNullException(nameof(rowNode));
        return HasExpandedDetails && FindDetail(rowNode) is not null;
    }

    /// <summary>Expands the row's detail panel; with <see cref="GridOptions{TItem}.DetailExpandSingle"/>, collapses the others.</summary>
    public async Task ExpandRowDetailAsync(RowNode<TItem> rowNode)
    {
        if (!CanExpandRowDetail(rowNode) || FindDetail(rowNode) is not null) return;
        if (Options.DetailExpandSingle)
        {
            expandedByKey.Clear();
            expandedByRef.Clear();
        }

        if (rowNode.StableKey is { } key) expandedByKey[key] = new DetailState();
        else expandedByRef[DetailRef(rowNode)] = new DetailState();
        await ApplyDetailRowsAsync();
        OnRowDetailToggled?.Invoke(new RowDetailToggledData<TItem> { RowNode = rowNode, Expanded = true });
    }

    /// <summary>Collapses the row's detail panel.</summary>
    public async Task CollapseRowDetailAsync(RowNode<TItem> rowNode)
    {
        if (rowNode is null) throw new ArgumentNullException(nameof(rowNode));
        var removed = rowNode.StableKey is { } key ? expandedByKey.Remove(key) : expandedByRef.Remove(DetailRef(rowNode));
        if (!removed) return;
        await ApplyDetailRowsAsync();
        OnRowDetailToggled?.Invoke(new RowDetailToggledData<TItem> { RowNode = rowNode, Expanded = false });
    }

    /// <summary>Expands the row's detail panel, or collapses it when it is expanded.</summary>
    public Task ToggleRowDetailAsync(RowNode<TItem> rowNode) =>
        IsRowDetailExpanded(rowNode) ? CollapseRowDetailAsync(rowNode) : ExpandRowDetailAsync(rowNode);

    /// <summary>Collapses every detail panel.</summary>
    public async Task CollapseAllRowDetailsAsync()
    {
        if (!HasExpandedDetails) return;
        expandedByKey.Clear();
        expandedByRef.Clear();
        await ApplyDetailRowsAsync();
    }

    internal string DetailPanelId(RowNode<TItem> row) =>
        headerContainerId + "-detail-" + row.RowNodeId.ToString(CultureInfo.InvariantCulture);

    // New data: the rows that are no longer in it are forgotten.
    private void PruneExpandedDetails(List<RowNode<TItem>> rows)
    {
        if (!HasExpandedDetails) return;
        if (expandedByRef.Count > 0)
        {
            var kept = new List<KeyValuePair<object, DetailState>>();
            foreach (var row in rows)
            {
                if (row.StableKey is not null) continue;
                var reference = DetailRef(row);
                if (expandedByRef.TryGetValue(reference, out var state)) kept.Add(new(reference, state));
            }

            expandedByRef.Clear();
            foreach (var pair in kept) expandedByRef[pair.Key] = pair.Value;
        }

        if (expandedByKey.Count > 0)
        {
            var gone = new List<object>();
            foreach (var key in expandedByKey.Keys)
            {
                if (sourceIndicesByKey is null || !sourceIndicesByKey.ContainsKey(key)) gone.Add(key);
            }

            foreach (var key in gone) expandedByKey.Remove(key);
        }
    }

    // The page's rows with, after each expanded row, the rows that hold its panel's space. The same list when nothing is expanded.
    private List<RowNode<TItem>> WithDetailRows(List<RowNode<TItem>> page)
    {
        pageRowNodes = page;
        detailSlotCount = 0;
        var options = Options;
        if (!HasExpandedDetails || options.DetailTemplate is null) return page;
        List<RowNode<TItem>>? result = null;
        var rowHeight = Math.Max(1, options.RowHeight);
        for (var i = 0; i < page.Count; i++)
        {
            var row = page[i];
            result?.Add(row);
            if (row.IsGroup || row.RowData is null) continue;
            var state = FindDetail(row);
            if (state is null || options.CanExpandRow?.Invoke(row.RowData) == false) continue;
            var height = options.DetailRowHeightFn?.Invoke(row.RowData) ?? options.DetailRowHeight;
            var count = Math.Max(1, (int)Math.Ceiling(Math.Max(1, height) / (double)rowHeight));
            if (state.Slots.Length != count)
            {
                state.Slots = new RowNode<TItem>[count];
                for (var slot = 0; slot < count; slot++)
                {
                    // Ids below the data rows' (which start at 0) and below -1, which the bodies use for "no row".
                    state.Slots[slot] = new RowNode<TItem> { RowNodeId = --nextDetailId, Show = true, AdvShow = true, Selectable = false };
                }
            }

            if (result is null)
            {
                result = new List<RowNode<TItem>>(page.Count + count);
                for (var before = 0; before <= i; before++) result.Add(page[before]);
            }

            for (var slot = 0; slot < count; slot++)
            {
                var node = state.Slots[slot];
                node.DetailOf = row;
                node.DetailSlot = slot;
                node.DetailSlots = count;
                result.Add(node);
            }

            detailSlotCount += count;
        }

        return result ?? page;
    }

    // A panel was expanded or collapsed: the page's rows are listed again and the virtual window stays where it is.
    private Task ApplyDetailRowsAsync()
    {
        renderedRowNodes = WithDetailRows(pageRowNodes);
        ManageGridCellSpanning();
        gridApi.RenderedRowNodes = renderedRowNodes;
        if (!Options.UseVirtualization)
        {
            itemsToShow = renderedRowNodes;
            Changed();
            return Task.CompletedTask;
        }

        if (firstRender)
        {
            SeedInitialVirtualWindow();
            Changed();
            return Task.CompletedTask;
        }

        itemCount = renderedRowNodes.Count;
        virtualDataRevision++;
        loadedItems = renderedRowNodes;
        loadedItemsStartIndex = 0;
        return UpdateItemDistributionAsync(itemsBefore, Math.Max(1, visibleItemCapacity), forceRefresh: true);
    }

    // The panels of the expanded rows in the window, each placed over the rows that hold its space. A panel whose first rows are
    // above the window starts above the window's first row.
    private List<BlgDetailPanel> DetailPanels()
    {
        TrackCells();
        var options = GridOptions.Value;
        var template = options.DetailTemplate;
        if (detailSlotCount == 0 || template is null) return NoDetailPanels;
        var rowHeight = options.RowHeight;
        var panels = new List<BlgDetailPanel>();
        RowNode<TItem>? last = null;
        for (var i = 0; i < itemsToShow.Count; i++)
        {
            var row = itemsToShow[i];
            var parent = row.DetailOf;
            if (parent is null || ReferenceEquals(parent, last)) continue;
            last = parent;
            var state = FindDetail(parent);
            if (state is null) continue;
            var panel = state.Panel;
            if (panel is null || !panel.IsFor(parent, template)) state.Panel = panel = new BlgDetailPanel(parent, template, DetailPanelId(parent));
            panel.Place((i - row.DetailSlot) * rowHeight, row.DetailSlots * rowHeight);
            panels.Add(panel);
        }

        return panels;
    }
}
