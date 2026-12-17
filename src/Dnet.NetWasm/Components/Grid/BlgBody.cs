using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// One zone of a <see cref="BlgGrid{TItem}"/> (pinned left, centre, pinned right): the zone's CSS grid and its cells, and the selection
/// they make (single, multiple, or a group with its children). Port of Dnet.Blazor's <c>BlgBody&lt;TItem&gt;</c> and
/// <c>BlgRow&lt;TItem&gt;</c>.
/// </summary>
/// <remarks>
/// <para>Dnet.Blazor has no row element: its rows render their cells straight into the zone's CSS grid. Here the zone's container is
/// the component's root and its cells are one flat list in row order: the selection checkbox, the grouping cell, the data cells with
/// their spans and templates, and the group cells. The cells keep Dnet.Blazor's classes, ids, data attributes and ARIA.
/// <c>aria-selected</c>, <c>aria-disabled</c> and <c>aria-expanded</c> carry <c>true</c>/<c>false</c> (ADR-0007).</para>
/// <para>Each mounted cell has its own signal. A refresh computes the mounted cells' attributes and texts and writes only the cells
/// whose values changed, so a change to some rows of a large set touches those cells only. A cell's data values are computed again
/// when its row's data object changes or after <see cref="BlgGrid{TItem}.SetRowDataAsync"/>; a cell template is built again when its
/// row's node or data object changes, or after <see cref="BlgGrid{TItem}.RefreshDataAsync"/>.</para>
/// </remarks>
public sealed partial class BlgBody<TItem>
{
    private static readonly List<BlgCell<TItem>> NoCells = new();

    private readonly Signal<List<BlgCell<TItem>>> plainCells = new(NoCells);
    private readonly Signal<List<BlgCell<TItem>>> mixedCells = new(NoCells);
    private readonly List<BlgCell<TItem>> plainBufferA = new();
    private readonly List<BlgCell<TItem>> plainBufferB = new();
    private readonly List<BlgCell<TItem>> mixedBufferA = new();
    private readonly List<BlgCell<TItem>> mixedBufferB = new();
    private Dictionary<BlgCellKey, BlgCell<TItem>> cellsByKey = new();
    private Dictionary<BlgCellKey, BlgCell<TItem>> scratchCellsByKey = new();
    private readonly HashSet<object> activeRowKeys = new();
    private readonly Dictionary<GridColumn<TItem>, int> columnIndexMap = new();
    private Queue<BlgCell<TItem>>[] recyclePools = Array.Empty<Queue<BlgCell<TItem>>>();
    private readonly Queue<BlgCell<TItem>> sharedRecyclePool = new();
    private string[] cachedDefaultStyles = Array.Empty<string>();
    private string?[] cachedTextStyles = Array.Empty<string?>();
    private string[] cachedCellIds = Array.Empty<string>();
    private Dictionary<long, RowNode<TItem>> selectedRowNodes = new();
    private RowNode<TItem>? previousSelectedRowNode;
    private RowNode<TItem>? previousClickedRowNode;
    private BlgGrid<TItem>? grid;
    private DnetLocalizer localizer = null!;

    /// <summary>The rows to render.</summary>
    public Prop<List<RowNode<TItem>>> RowNodes { get; set; } = new(new List<RowNode<TItem>>());

    /// <summary>The zone's columns.</summary>
    public Prop<List<GridColumn<TItem>>?> GridColumns { get; set; } = new((List<GridColumn<TItem>>?)null);

    /// <summary>The grouping column.</summary>
    public GridColumn<TItem>? GroupGridColumn { get; set; }

    /// <summary>The grid's options.</summary>
    public GridOptions<TItem> GridOptions
    {
        get => OptionsSource.Value;
        set => OptionsSource = new(value);
    }

    internal Prop<GridOptions<TItem>> OptionsSource { get; set; } = new(new GridOptions<TItem>());

    /// <summary>The grid's API.</summary>
    public GridApi<TItem> GridApi { get; set; } = new();

    /// <summary>The grid is grouped.</summary>
    public Prop<bool> HasGrouping { get; set; } = false;

    /// <summary>The zone.</summary>
    public BlGridMessageEmitter ComponentName { get; set; }

    /// <summary>Raised with a group's id when its toggle is used.</summary>
    public Action<long>? OnChangeExpanded { get; set; }

    /// <summary>Raised with the clicked cell.</summary>
    public Action<CellClikedEventData>? OnCellClicked { get; set; }

    /// <summary>Raised with the clicked row's id.</summary>
    public Action<long>? OnRowClicked { get; set; }

    /// <summary>Raised with the double-clicked row's id.</summary>
    public Action<long>? OnRowDoubleClicked { get; set; }

    /// <summary>Raised with the selected rows' ids after a selection change.</summary>
    public Action<List<long>>? OnSelectionChanged { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not raise it).</summary>
    public Action<long>? OnMouseOver { get; set; }

    /// <summary>The zone.</summary>
    public Pinned Pinned { get; set; }

    /// <summary>The selection checkbox is in this zone.</summary>
    public Prop<bool> CheckboxSelectionPinned { get; set; } = false;

    /// <summary>Rows before the first rendered one (virtualization), added to each row's position.</summary>
    public Prop<int> RowIndexOffset { get; set; } = 0;

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public int RowId { get; set; }

    /// <summary>Re-renders the cells (Dnet.Blazor's <c>ActiveRender</c>); the port's cells follow the grid without it.</summary>
    public void ActiveRender() => grid?.Changed();

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        grid = Use(BlgGrid<TItem>.Current);
        // The zone's cells follow the rows, the columns, the options, the grid's cell versions and the language.
        new Effect(Refresh);
        OnCleanup(() => grid?.CountMountedCells(Pinned, 0));
    }

    // The zone's container: Dnet.Blazor's blg-pinned-left-cols-container, blg-center-cols-container or blg-pinned-right-cols-container.

    private string ContainerClass() => Pinned switch
    {
        Pinned.Left => "blg-pinned-left-cols-container",
        Pinned.None => "blg-center-cols-container",
        Pinned.Right => "blg-pinned-right-cols-container",
        _ => throw new ArgumentOutOfRangeException(nameof(Pinned), Pinned, "Unknown zone."),
    };

    private string ContainerRole() => Pinned == Pinned.None ? "grid" : "presentation";

    private string? ContainerAriaLabel() => Pinned == Pinned.None ? grid?.AriaLabel() : null;

    private string? ContainerAriaRowCount() => Pinned == Pinned.None ? grid?.AriaRowCount() : null;

    private string? ContainerAriaColCount() => Pinned == Pinned.None ? grid?.AriaColCount() : null;

    private string? ContainerAriaMultiselectable() => Pinned == Pinned.None ? grid?.AriaMultiselectable() : null;

    // Set only while the grid's Loading is (ADR-0020).
    private string? ContainerAriaBusy() => Pinned == Pinned.None ? grid?.AriaBusy() : null;

    private string? ContainerStyle() => grid?.BodyStyle(Pinned);

    private List<BlgCell<TItem>> PlainCells() => plainCells.Value;

    private List<BlgCell<TItem>> MixedCells() => mixedCells.Value;

    // Dnet.Blazor's cell content: the template function (when there is no component template), else the component template.
    private Content TemplateContent(BlgCell<TItem> cell)
    {
        if (!cell.HasTemplate) return Spread();
        var column = cell.Column!;
        if (cell.Kind == BlgCellKind.GroupSum)
        {
            var summary = grid?.GroupSummary(cell.RowNode, column);
            return summary is null ? Spread() : column.SummaryCellTemplateFn!(summary);
        }

        var cellParams = Params(cell.RowNode, column);
        if (column.CellTemplateFn != null && column.CellTemplate == null) return column.CellTemplateFn(cellParams);
        return column.CellTemplate!(cellParams);
    }

    // The cells.

    private void Refresh()
    {
        var rows = RowNodes.Value;
        var columns = GridColumns.Value ?? new List<GridColumn<TItem>>();
        var hasGrouping = HasGrouping.Value;
        var checkboxPinned = CheckboxSelectionPinned.Value;
        var offset = RowIndexOffset.Value;
        var options = OptionsSource.Value;
        _ = grid?.CellVersion;
        _ = grid?.AggregateVersion;
        var dataVersion = (grid?.CellDataVersion ?? 0) * 397 + localizer.Culture.Name.GetHashCode();
        var templateVersion = grid?.CellTemplateVersion ?? 0;
        var horizontal = Pinned == Pinned.None && grid != null ? grid.GetHorizontalWindow() : default;
        Build(new Zone(rows, columns, hasGrouping, options.CheckboxSelectionColumn && checkboxPinned, offset, options, dataVersion, templateVersion, horizontal));
    }

    private readonly record struct Zone(
        List<RowNode<TItem>> Rows, List<GridColumn<TItem>> Columns, bool HasGrouping, bool HasCheckboxCell, int Offset,
        GridOptions<TItem> Options, int DataVersion, int TemplateVersion, BlgGrid<TItem>.HorizontalWindowInfo Horizontal);

    private void Build(Zone zone)
    {
        var visible = VisibleColumnsOf(zone.Columns);
        var wideGroups = zone.HasGrouping && zone.Columns.Count > 0 && Pinned == Pinned.None;
        var hasTemplate = false;
        var hasSpan = false;
        for (var i = 0; i < visible.Count; i++)
        {
            var col = visible[i];
            if (col.CellTemplateFn != null || col.CellTemplate != null) hasTemplate = true;
            if (col.ColumnSpanFn != null || col.RowSpanFn != null) hasSpan = true;
        }

        var hasGroupRow = false;
        for (var i = 0; i < zone.Rows.Count; i++)
        {
            if (zone.Rows[i].IsGroup || zone.Rows[i].IsDetail)
            {
                hasGroupRow = true;
                break;
            }
        }

        var hwin = zone.Horizontal;
        var virtualizedX = hwin.Virtualized && !hasSpan && hwin.End <= visible.Count;
        var colStart = virtualizedX ? hwin.Start : 0;
        var colEnd = virtualizedX ? hwin.End : visible.Count;
        var mountedCols = colEnd - colStart;
        var firstDataTrack = virtualizedX ? hwin.FirstDataTrack : 0;

        // The zone whose first column holds the detail panels' button (ADR-0020).
        var togglesDetail = grid is not null && zone.Options.DetailTemplate is not null && !zone.Options.SuppressDetailToggle
            && grid.DetailToggleZone == Pinned;

        // Plain zones (no checkbox, grouping, template or detail button) render the cheapest cells.
        var plain = !zone.HasCheckboxCell && !zone.HasGrouping && !hasTemplate && !hasGroupRow && !togglesDetail;
        var canRecycle = plain && !hasSpan && mountedCols > 0;
        var previous = cellsByKey;
        var next = scratchCellsByKey;
        next.Clear();

        var targetSignal = plain ? plainCells : mixedCells;
        var list = InactiveBuffer(plain, targetSignal.Peek());
        list.Clear();
        var needed = zone.Rows.Count * (mountedCols + (zone.HasCheckboxCell ? 1 : 0));
        if (list.Capacity < needed) list.Capacity = needed;

        PrepareColumnCaches(visible);
        var recycleCount = canRecycle ? PopulateRecyclePools(zone.Rows, visible, colStart, colEnd, plainCells.Peek()) : 0;

        var height = Px(zone.Options.RowHeight);
        var aggregateRevision = grid?.AggregateRevision ?? 0;
        for (var i = 0; i < zone.Rows.Count; ++i)
        {
            var row = zone.Rows[i];
            var rowId = zone.Offset + i + 1;
            if (row.IsDetail)
            {
                list.Add(DetailSpaceCell(Take(previous, next, row, BlgCellKind.Detail, null), row, Number(rowId), height));
                continue;
            }

            var state = new RowState(row, rowId, GetRowCssClasses(row, rowId, zone.Options), IsDisabledRow(row, zone.Options));
            if (zone.HasCheckboxCell) list.Add(CheckboxCell(Take(previous, next, row, BlgCellKind.Checkbox, null), ref state, height));
            if (!row.IsGroup)
            {
                var hasGroupingCell = zone.HasGrouping && zone.Columns.Count > 0 && Pinned == Pinned.None;
                if (hasGroupingCell) list.Add(GroupingCell(Take(previous, next, row, BlgCellKind.Grouping, null), ref state, zone.HasCheckboxCell, height, virtualizedX));
                var toggle = !togglesDetail ? BlgDetailToggle.None
                    : !grid!.CanExpandRowDetail(row) ? BlgDetailToggle.Space
                    : grid.IsRowDetailExpanded(row) ? BlgDetailToggle.Expanded : BlgDetailToggle.Collapsed;
                AddDataCells(list, previous, next, zone, visible, colStart, colEnd, firstDataTrack, row, ref state, i == 0 && Pinned == Pinned.None, hasGroupingCell, recycleCount > 0, toggle);
            }
            else if (grid is not null && (grid.HasGroupSums || grid.HasGroupAggregates))
            {
                if (wideGroups)
                    list.Add(GroupRowCell(Take(previous, next, row, BlgCellKind.GroupRow, null), ref state, zone, height, virtualizedX, labelOnly: true));
                for (var j = colStart; j < colEnd; j++)
                {
                    var column = visible[j];
                    var cell = Take(previous, next, row, BlgCellKind.GroupSum, column);
                    // GroupSum's incremental sum when the column has one, else the column's aggregate over the group (ADR-0020).
                    var sum = grid.GroupSumFor(row, column);
                    var summary = sum is null ? grid.GroupSummary(row, column) : null;
                    var summaryTemplate = summary is not null && column.SummaryCellTemplateFn is not null;
                    if (cell.HasTemplate != summaryTemplate || (summaryTemplate && cell.DataVersion != aggregateRevision))
                    {
                        // A summary template shows the summary it was built for: another one builds the cell again.
                        cell = new BlgCell<TItem>(BlgCellKind.GroupSum, column, row) { HasTemplate = summaryTemplate, DataVersion = aggregateRevision };
                        next[new BlgCellKey(row.RenderKey, BlgCellKind.GroupSum, column)] = cell;
                    }

                    cell.RowNode = row;
                    var style = cachedDefaultStyles[j];
                    if (virtualizedX)
                        style = "grid-column-start: " + Number(firstDataTrack + j - colStart) + "; " + style;
                    var text = sum is not null ? sum.Value.ToString(CultureInfo.InvariantCulture)
                        : summary is null || summaryTemplate ? ""
                        : summary.Label.Length == 0 ? summary.Text : summary.Label + " " + summary.Text;
                    // A group row with summaries is as long as a data row: its first and last cells hold its ends, as theirs do,
                    // so a theme that draws rows as cards closes it at the same places.
                    var opens = j == 0 && !zone.HasCheckboxCell && !wideGroups;
                    var closes = j == visible.Count - 1;
                    Write(cell, new BlgCellView
                    {
                        Role = "gridcell", Class = Join(Join("blg-cell", RowEdgeClasses(opens, closes), state.GroupClasses), null, "blg-cell-value"),
                        RowNodeId = state.RowNodeId, RowIndex = state.RowIndex, AriaRowIndex = state.RowIndex,
                        AriaColIndex = cachedCellIds[j], Style = style,
                        Text = text,
                    });
                    list.Add(cell);
                }
            }
            else if (wideGroups)
            {
                list.Add(GroupRowCell(Take(previous, next, row, BlgCellKind.GroupRow, null), ref state, zone, height, virtualizedX));
            }
            else
            {
                for (var j = 0; j < zone.Columns.Count; ++j)
                {
                    var cell = Take(previous, next, row, BlgCellKind.GroupCell, zone.Columns[j]);
                    list.Add(GroupCell(cell, ref state, j == 0 && !zone.HasCheckboxCell, j == zone.Columns.Count - 1));
                }
            }
        }

        if (recycleCount > 0) ClearRecyclePools(mountedCols);
        grid?.CountMountedCells(Pinned, list.Count);
        cellsByKey = next;
        scratchCellsByKey = previous;
        scratchCellsByKey.Clear();
        Publish(targetSignal, list);
        Publish(plain ? mixedCells : plainCells, NoCells);
    }

    private static List<GridColumn<TItem>> VisibleColumnsOf(List<GridColumn<TItem>> columns)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (columns[i].Hide) return columns.FindAll(static p => !p.Hide);
        }

        return columns;
    }

    private List<BlgCell<TItem>> InactiveBuffer(bool plain, List<BlgCell<TItem>> current)
    {
        if (plain) return ReferenceEquals(current, plainBufferA) ? plainBufferB : plainBufferA;
        return ReferenceEquals(current, mixedBufferA) ? mixedBufferB : mixedBufferA;
    }

    private void PrepareColumnCaches(List<GridColumn<TItem>> visible)
    {
        var count = visible.Count;
        if (cachedDefaultStyles.Length < count)
        {
            cachedDefaultStyles = new string[count];
            cachedTextStyles = new string?[count];
            cachedCellIds = new string[count];
        }

        for (var i = 0; i < count; i++)
        {
            var col = visible[i];
            cachedDefaultStyles[i] = "justify-content: " + col.AlingContent + "; grid-column-end: span 1; grid-row-end: span 1; ";
            cachedTextStyles[i] = col.CellDataFn == null ? null : col.WrapCellText ? "white-space: normal;" : "overflow: hidden;text-overflow: ellipsis;";
            cachedCellIds[i] = Number(i + 1);
        }
    }

    // Departing plain cells are queued per staying column (and into a shared pool when their column departed) in DOM order so
    // entering rows or columns reuse their DOM nodes and signals without cloning.
    // When no cells overlap (filter, sort, jump) the output list keeps the exact same cell order and avoids a KeyedList diff.
    private int PopulateRecyclePools(List<RowNode<TItem>> nextRows, List<GridColumn<TItem>> visible, int colStart, int colEnd, List<BlgCell<TItem>> currentPlain)
    {
        if (currentPlain.Count == 0) return 0;
        activeRowKeys.Clear();
        for (var i = 0; i < nextRows.Count; i++) activeRowKeys.Add(nextRows[i].RenderKey);
        columnIndexMap.Clear();
        sharedRecyclePool.Clear();
        var colCount = colEnd - colStart;
        if (recyclePools.Length < colCount)
        {
            var previousLength = recyclePools.Length;
            Array.Resize(ref recyclePools, colCount);
            for (var i = previousLength; i < colCount; i++) recyclePools[i] = new Queue<BlgCell<TItem>>();
        }

        for (var i = 0; i < colCount; i++)
        {
            columnIndexMap[visible[colStart + i]] = i;
            recyclePools[i].Clear();
        }

        var staying = 0;
        var departing = 0;
        for (var i = 0; i < currentPlain.Count; i++)
        {
            var cell = currentPlain[i];
            if (activeRowKeys.Contains(cell.RowNode.RenderKey) && cell.Column is { } col && columnIndexMap.ContainsKey(col)) staying++;
            else departing++;
        }

        // Only recycle when no cells stay (full replacement keeps exact DOM order) or staying cells strictly outnumber
        // recycled ones so KeyedList's LIS keeps every staying cell stationary and never blurs a focused cell via insertBefore.
        if (staying > 0 && staying <= departing) return 0;

        var queued = 0;
        for (var i = 0; i < currentPlain.Count; i++)
        {
            var cell = currentPlain[i];
            var sliceIdx = -1;
            var colStays = cell.Column is { } col && columnIndexMap.TryGetValue(col, out sliceIdx);
            if (activeRowKeys.Contains(cell.RowNode.RenderKey) && colStays) continue;
            if (colStays) recyclePools[sliceIdx].Enqueue(cell);
            else sharedRecyclePool.Enqueue(cell);
            queued++;
        }

        return queued;
    }

    private void ClearRecyclePools(int count)
    {
        for (var i = 0; i < count; i++) recyclePools[i].Clear();
        sharedRecyclePool.Clear();
    }

    // A list that keeps the same cells in the same order is not written: the cells' own signals carry their changes.
    private static void Publish(Signal<List<BlgCell<TItem>>> target, List<BlgCell<TItem>> list)
    {
        var current = target.Peek();
        if (current.Count == list.Count)
        {
            var same = true;
            for (var i = 0; i < list.Count && same; i++) same = ReferenceEquals(current[i], list[i]);
            if (same) return;
        }

        target.Value = list;
    }

    private static BlgCell<TItem> Take(Dictionary<BlgCellKey, BlgCell<TItem>> previous, Dictionary<BlgCellKey, BlgCell<TItem>> next,
        RowNode<TItem> row, BlgCellKind kind, GridColumn<TItem>? column)
    {
        var key = new BlgCellKey(row.RenderKey, kind, column);
        if (!previous.TryGetValue(key, out var cell) || next.ContainsKey(key)) cell = new BlgCell<TItem>(kind, column, row);
        next[key] = cell;
        return cell;
    }

    private BlgCell<TItem> TakeDataCell(Dictionary<BlgCellKey, BlgCell<TItem>> previous, Dictionary<BlgCellKey, BlgCell<TItem>> next,
        RowNode<TItem> row, GridColumn<TItem> column, int sliceIdx, bool allowRecycle)
    {
        var key = new BlgCellKey(row.RenderKey, BlgCellKind.Data, column);
        if (!previous.TryGetValue(key, out var cell) || next.ContainsKey(key))
        {
            if (allowRecycle && recyclePools[sliceIdx].Count > 0)
            {
                cell = recyclePools[sliceIdx].Dequeue();
                cell.Recycle(row, column);
            }
            else if (allowRecycle && sharedRecyclePool.Count > 0)
            {
                cell = sharedRecyclePool.Dequeue();
                cell.Recycle(row, column);
            }
            else
            {
                cell = new BlgCell<TItem>(BlgCellKind.Data, column, row);
            }
        }

        next[key] = cell;
        return cell;
    }

    // Dnet.Blazor's cell loop: cells covered by a span from an earlier row or from the left are skipped, the rest are numbered.
    // When horizontally virtualized (no spans), only columns [colStart..colEnd) are emitted with their logical aria-colindex.
    private void AddDataCells(List<BlgCell<TItem>> list, Dictionary<BlgCellKey, BlgCell<TItem>> previous, Dictionary<BlgCellKey, BlgCell<TItem>> next,
        Zone zone, List<GridColumn<TItem>> visible, int colStart, int colEnd, int firstDataTrack, RowNode<TItem> row, ref RowState state,
        bool initialFocusRow, bool hasGroupingCell, bool allowRecycle, BlgDetailToggle rowToggle)
    {
        var cellId = colStart;
        uint spanColumnBy = 0;
        for (var i = colStart; i < colEnd; ++i)
        {
            var column = visible[i];
            var skipped = row.RowSpanSkippedCells != null && row.RowSpanSkippedCells.TryGetValue(column, out var isSkipped) && isSkipped;
            if (!row.First && skipped) continue;
            if (spanColumnBy > 0)
            {
                spanColumnBy--;
                continue;
            }

            var cell = TakeDataCell(previous, next, row, column, i - colStart, allowRecycle);
            if (cell.HasTemplate && cell.HasData && (!ReferenceEquals(cell.RowNode, row) || !ReferenceEquals(cell.DataSource, row.RowData)
                || cell.TemplateVersion != zone.TemplateVersion))
            {
                // A template shows the row it was built for: another node or data object builds the cell again.
                cell = new BlgCell<TItem>(BlgCellKind.Data, column, row);
                next[new BlgCellKey(row.RenderKey, BlgCellKind.Data, column)] = cell;
            }

            if (!cell.HasData || !ReferenceEquals(cell.RowNode, row)) row.SetFocusTarget(FocusTarget(row));
            cell.RowNode = row;
            cell.TemplateVersion = zone.TemplateVersion;
            if (!cell.HasData || !ReferenceEquals(cell.DataSource, row.RowData) || cell.DataVersion != zone.DataVersion) ComputeData(cell, row, column, zone.DataVersion);
            spanColumnBy = cell.ColumnSpan - 1;
            uint spanRowBy = 1;
            if (row.RowSpanTargetCells != null && row.RowSpanTargetCells.TryGetValue(column, out var target)) spanRowBy = Math.Max(spanRowBy, target);
            if (row.First && skipped) spanRowBy = row.FirstSpanRow![column];
            cellId++;
            var opens = i == 0 && !zone.HasCheckboxCell && !hasGroupingCell;
            var closes = i + (long)spanColumnBy + 1 >= visible.Count;
            var columnEnd = (int)Math.Min(cell.ColumnSpan, (uint)(visible.Count - i));
            var stateClasses = column.RowSpanFn != null ? state.SpannedClasses : state.Classes;
            var initialFocus = initialFocusRow && (colStart == 0 ? cellId == 1 : i == colStart);
            var gridColumnStart = i == colStart ? firstDataTrack : 0;
            // The detail panel's button goes in the row's first column.
            var toggle = i == 0 ? rowToggle : BlgDetailToggle.None;
            var stamp = new BlgCellStamp(row.RowNodeId, state.RowId, stateClasses, state.Selected, state.Disabled, cellId, spanRowBy, columnEnd, opens,
                closes, initialFocus, gridColumnStart, cell.DataVersion, cell.DataSource, toggle);
            list.Add(cell);
            if (stamp == cell.Stamp) continue;
            cell.Stamp = stamp;
            var classes = Join("blg-cell blg-cell-value", RowEdgeClasses(opens, closes), stateClasses);
            if (state.Disabled) classes += " blg-row-disabled";
            var cellIdText = cellId == i + 1 ? cachedCellIds[i] : Number(cellId);
            var baseStyle = columnEnd == 1 && spanRowBy == 1
                ? (cell.CellStyle.Length == 0 ? cachedDefaultStyles[i] : cachedDefaultStyles[i] + cell.CellStyle)
                : "justify-content: " + column.AlingContent + "; grid-column-end: span " + Number(columnEnd) + "; grid-row-end: span "
                    + Number(spanRowBy) + "; " + cell.CellStyle;
            var cellStyle = gridColumnStart > 0 ? "grid-column-start: " + Number(gridColumnStart) + "; " + baseStyle : baseStyle;
            Write(cell, new BlgCellView
            {
                Class = classes,
                Role = "gridcell",
                Id = "Row" + state.RowNodeId + "Cell" + cellIdText,
                RowNodeId = state.RowNodeId,
                RowIndex = state.RowIndex,
                RowSpan = spanRowBy == 1 ? "1" : Number(spanRowBy),
                AriaSelected = state.Selected ? "true" : "false",
                AriaDisabled = state.Disabled ? "true" : "false",
                AriaRowIndex = state.RowIndex,
                AriaColIndex = cellIdText,
                TabIndex = initialFocus ? "0" : "-1",
                Style = cellStyle,
                Title = cell.Text,
                Text = cell.Text,
                TextStyle = cachedTextStyles[i],
                ShowsDetailToggle = toggle != BlgDetailToggle.None,
                ToggleLabel = toggle switch
                {
                    BlgDetailToggle.None => null,
                    BlgDetailToggle.Expanded => localizer["Spoiler.ShowLess"],
                    BlgDetailToggle.Space or BlgDetailToggle.Collapsed => localizer["Spoiler.ShowMore"],
                    _ => throw new ArgumentOutOfRangeException(nameof(rowToggle), toggle, "Unknown detail button."),
                },
                Expanded = toggle switch
                {
                    BlgDetailToggle.Expanded => "true",
                    BlgDetailToggle.Collapsed => "false",
                    BlgDetailToggle.None or BlgDetailToggle.Space => null,
                    _ => throw new ArgumentOutOfRangeException(nameof(rowToggle), toggle, "Unknown detail button."),
                },
                IconClass = toggle == BlgDetailToggle.None ? null : toggle == BlgDetailToggle.Expanded ? "blg-icon blg-icon-tree-open" : "blg-icon blg-icon-tree-closed",
                ToggleStyle = toggle == BlgDetailToggle.Space ? "flex: 0 0 auto; margin-right: 8px; visibility: hidden;" : "flex: 0 0 auto; margin-right: 8px;",
                Controls = toggle == BlgDetailToggle.Expanded ? grid?.DetailPanelId(row) : null,
            });
        }
    }

    private void Write(BlgCell<TItem> cell, BlgCellView view)
    {
        if (cell.Show(view)) grid?.CountCellUpdate();
    }

    private void ComputeData(BlgCell<TItem> cell, RowNode<TItem> row, GridColumn<TItem> column, int dataVersion)
    {
        var cellParams = Params(row, column);
        cell.ColumnSpan = column.ColumnSpanFn?.Invoke(cellParams) ?? 1;
        cell.Text = FormatData(column, cellParams);
        cell.CellStyle = column.CellStyleFn != null ? string.Concat(column.CellStyleFn(cellParams)) : "";
        cell.DataSource = row.RowData;
        cell.DataVersion = dataVersion;
        cell.HasData = true;
    }

    private BlgCell<TItem> CheckboxCell(BlgCell<TItem> cell, ref RowState state, string height)
    {
        cell.RowNode = state.Row;
        var mixed = state.Row.IsGroup && grid is not null && grid.IsGroupPartlySelected(state.Row);
        Write(cell, new BlgCellView
        {
            Class = Join("blg-cell blg-cell-value blg-selection-checkbox-wrapper", RowEdgeClasses(true, false), state.Classes),
            Id = "Row" + state.RowNodeId + "Cell0",
            RowNodeId = state.RowNodeId,
            RowIndex = state.RowIndex,
            Style = "flex:0 0 auto; width: 40px; height: " + height + "; grid-column: 1/1",
            ShowsCheckbox = !state.Disabled,
            Selected = state.Selected,
            Mixed = mixed,
            CheckboxStyle = mixed ? MixedCheckboxStyle : null,
            CheckboxLabel = localizer.Format("Grid.SelectRow", state.RowId),
        });
        return cell;
    }

    // The stylesheet draws the checkbox itself and has no rule for the indeterminate state: the box takes the checked face,
    // from the same tokens, with a dash in the mark's colour.
    private const string MixedCheckboxStyle =
        "--_check-face: var(--dnet-grid-checkbox-background-checked, var(--dnet-sys-primary)); --_check-border: var(--_check-face); "
        + "background-color: var(--_check-face); background-image: linear-gradient(var(--_check-mark), var(--_check-mark)); "
        + "background-position: center; background-repeat: no-repeat; background-size: 10px 2px;";

    // `indeterminate` is a property of the input, not an attribute.
    private static Content[] MixedProperty(BlgCell<TItem> cell) =>
        [global::NetWasm.UI.Attr.Property("indeterminate", () => cell.View.Mixed ? "true" : "")];

    // A row that holds a detail panel's space: one empty cell across the zone, under the panel the grid draws over the zones.
    private BlgCell<TItem> DetailSpaceCell(BlgCell<TItem> cell, RowNode<TItem> row, string rowIndex, string height)
    {
        cell.RowNode = row;
        Write(cell, new BlgCellView
        {
            Class = "blg-cell blg-cell-row-start blg-cell-row-end blg-row-detail-space",
            RowNodeId = Number(row.RowNodeId),
            RowIndex = rowIndex,
            Style = "height: " + height + "; grid-column: 1/-1",
        });
        return cell;
    }

    private BlgCell<TItem> GroupingCell(BlgCell<TItem> cell, ref RowState state, bool hasCheckboxCell, string height, bool virtualizedX)
    {
        cell.RowNode = state.Row;
        var style = "height: " + height + "; width: " + Px(GroupGridColumn!.Width) + ";";
        if (virtualizedX) style += hasCheckboxCell ? " grid-column-start: 2;" : " grid-column-start: 1;";
        Write(cell, new BlgCellView
        {
            Class = Join("blg-cell blg-cell-value", RowEdgeClasses(!hasCheckboxCell, false), state.Classes),
            RowNodeId = state.RowNodeId,
            RowIndex = state.RowIndex,
            Style = style,
        });
        return cell;
    }

    private BlgCell<TItem> GroupRowCell(BlgCell<TItem> cell, ref RowState state, Zone zone, string height, bool virtualizedX, bool labelOnly = false)
    {
        var checkboxCounter = zone.HasCheckboxCell ? 1 : 0;
        var row = state.Row;
        cell.RowNode = row;
        var endLine = virtualizedX ? zone.Horizontal.TotalTracks + 1 : zone.Columns.Count + 2 + checkboxCounter;
        Write(cell, new BlgCellView
        {
            // With summaries the group's own cell is the grouping column's only: the summary cells after it close the row.
            Class = Join("blg-cell blg-cell-value", RowEdgeClasses(!zone.HasCheckboxCell, !labelOnly || zone.Columns.Count == 0), state.GroupClasses),
            RowNodeId = state.RowNodeId,
            RowIndex = state.RowIndex,
            Style = "height: " + height + "; grid-column: " + Number(1 + checkboxCounter) + "/" + Number(labelOnly ? 2 + checkboxCounter : endLine),
            ContentStyle = "padding-left: " + GroupPadding(row) + "; width: 100%; display: flex",
            ToggleLabel = ToggleLabel(row),
            Expanded = row.Expanded ? "true" : "false",
            IconClass = "blg-icon " + (row.Expanded ? "blg-icon-tree-open" : "blg-icon-tree-closed"),
            Text = row.GroupValue ?? "",
        });
        return cell;
    }

    private BlgCell<TItem> GroupCell(BlgCell<TItem> cell, ref RowState state, bool start, bool end)
    {
        var row = state.Row;
        cell.RowNode = row;
        Write(cell, new BlgCellView
        {
            Class = Join("blg-cell blg-cell-value", RowEdgeClasses(start, end), state.GroupClasses),
            RowNodeId = state.RowNodeId,
            RowIndex = state.RowIndex,
            ContentStyle = "padding-left: " + GroupPadding(row) + "; width: 100%; display: flex",
            ToggleLabel = ToggleLabel(row),
            Expanded = row.Expanded ? "true" : "false",
        });
        return cell;
    }

    private string ToggleLabel(RowNode<TItem> row) => localizer.Format(row.Expanded ? "Grid.CollapseGroup" : "Grid.ExpandGroup", row.GroupValue);

    // Dnet.Blazor writes 30 * (Level - 1) + "px"; a null level gives "px".
    private static string GroupPadding(RowNode<TItem> row) => row.Level is { } level ? Number(30 * (level - 1)) + "px" : "px";

    private string FormatData(GridColumn<TItem> column, CellParams<TItem> cellParams)
    {
        if (column.CellDataFn == null) return string.Empty;
        var result = column.CellDataFn(cellParams);
        if (result == null) return string.Empty;
        if (result is bool flag && GridOptions.LocalizeBooleans) return localizer[flag ? "Grid.True" : "Grid.False"];
        if (column.CellDataType != CellDataType.Date) return result.ToString() ?? string.Empty;
        if (result is DateTime dt) return localizer.Culture.FormatDate(dt, column.DateFormat);
        if (result is DateOnly d) return localizer.Culture.FormatDate(d.ToDateTime(TimeOnly.MinValue), column.DateFormat);
        return DateTime.TryParse(Convert.ToString(result, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? localizer.Culture.FormatDate(date, column.DateFormat)
            : string.Empty;
    }

    private CellParams<TItem> Params(RowNode<TItem> row, GridColumn<TItem> column) =>
        new() { RowData = row.RowData, GridColumn = column, GridApi = GridApi, RowNode = row };

    private Action FocusTarget(RowNode<TItem> row)
    {
        var owner = grid;
        return () => owner?.FocusRow(row);
    }

    // A row's state, read once per refresh for all of its cells in this zone.
    // Strings and secondary class sets are computed lazily so staying rows whose stamps match allocate nothing.
    private struct RowState
    {
        private readonly string rowClasses;
        private string? rowIndex;
        private string? rowNodeId;
        private string? spannedClasses;
        private string? groupClasses;

        public RowState(RowNode<TItem> row, int rowId, string rowClasses, bool disabled)
        {
            Row = row;
            RowId = rowId;
            this.rowClasses = rowClasses;
            Disabled = disabled;
            Selected = row.IsSelected();
            Classes = StateClasses(row, rowClasses, spanned: false, disabled);
        }

        public RowNode<TItem> Row { get; }

        public int RowId { get; }

        public string RowIndex => rowIndex ??= Number(RowId);

        public string RowNodeId => rowNodeId ??= Number(Row.RowNodeId);

        public bool Disabled { get; }

        public bool Selected { get; }

        /// <summary>The row's classes and state classes of its cells.</summary>
        public string Classes { get; }

        /// <summary>Those of a cell whose column spans rows: the hover, click and selection classes are left out.</summary>
        public string SpannedClasses => spannedClasses ??= StateClasses(Row, rowClasses, spanned: true, Disabled);

        /// <summary>Those of a group's cells, which are never disabled.</summary>
        public string GroupClasses => groupClasses ??= StateClasses(Row, rowClasses, spanned: false, disabled: false);

        private static string StateClasses(RowNode<TItem> node, string rowClasses, bool spanned, bool disabled)
        {
            var hovered = !spanned && node.IsHovered();
            var selected = !spanned && !disabled && node.IsSelected();
            var clicked = !spanned && !disabled && !selected && node.IsClicked();
            if (rowClasses.Length == 0)
            {
                if (!hovered && !selected && !clicked) return "";
                if (hovered && !selected && !clicked) return "blg-hover-class";
                if (!hovered && selected && !clicked) return "blg-row-selected";
                if (!hovered && !selected && clicked) return "blg-row-clicked";
            }
            else if (!hovered && !selected && !clicked)
            {
                return rowClasses.Trim();
            }

            var builder = new StringBuilder();
            Append(builder, rowClasses);
            if (hovered) Append(builder, "blg-hover-class");
            if (clicked) Append(builder, "blg-row-clicked");
            if (selected) Append(builder, "blg-row-selected");
            return builder.ToString();
        }
    }

    private string GetRowCssClasses(RowNode<TItem> row, int rowId, GridOptions<TItem> options)
    {
        var rowClassFunc = options.RowClassFn != null
            ? string.Concat(options.RowClassFn(new CellParams<TItem> { RowData = row.RowData, GridApi = GridApi, RowNode = row }))
            : "";
        if (options.RowClasses.Count == 0 && !options.RowAlternateColorSchema && rowClassFunc.Length == 0) return "";
        // Dnet.Blazor's CssBuilder: the joined row classes, then the alternate-colour classes (with their trailing space) and the row
        // function's classes, each added with a separating space.
        var builder = new StringBuilder(string.Concat(options.RowClasses));
        if (rowId % 2 == 0 && options.RowAlternateColorSchema) AppendRaw(builder, "blg-row-even ");
        if (rowId % 2 != 0 && options.RowAlternateColorSchema) AppendRaw(builder, "blg-row-odd ");
        if (!string.IsNullOrEmpty(rowClassFunc)) AppendRaw(builder, rowClassFunc);
        return builder.ToString().Trim();
    }

    private static string? RowEdgeClasses(bool start, bool end) => (start, end) switch
    {
        (true, true) => "blg-cell-row-start blg-cell-row-end",
        (true, false) => "blg-cell-row-start",
        (false, true) => "blg-cell-row-end",
        _ => null,
    };

    private static string Join(string first, string? second, string third)
    {
        var result = second is null ? first : first + " " + second;
        return third.Length == 0 ? result : result + " " + third;
    }

    private static void Append(StringBuilder builder, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (builder.Length > 0) builder.Append(' ');
        builder.Append(value!.Trim());
    }

    private static void AppendRaw(StringBuilder builder, string value)
    {
        if (builder.Length > 0) builder.Append(' ');
        builder.Append(value);
    }

    private static string Px(int value) => Number(value) + "px";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static bool IsDisabledRow(RowNode<TItem> row, GridOptions<TItem> options) =>
        row.RowData != null && options.DisableRow?.Invoke(row.RowData) == true;

    private bool IsDisabledRow(RowNode<TItem> row) => IsDisabledRow(row, GridOptions);

    // Events. A cell's events reach its handlers through the template's delegated listeners; Dnet.Blazor listens on data cells only.

    private void CellClicked(BlgCell<TItem> cell)
    {
        if (cell.Kind != BlgCellKind.Data) return;
        var row = cell.RowNode;
        if (IsDisabledRow(row)) return;
        Scheduler.Batch(() =>
        {
            CellClicked(new CellClikedEventData { RowNodeId = row.RowNodeId, CellId = cell.Column!.ColumnId });
            RowClickedFromCell(row);
            grid?.CellsChanged();
        });
    }

    // Dnet.Blazor's BlgRow.RowClicked: the click marks the row, or selects it when row clicks select.
    private void RowClickedFromCell(RowNode<TItem> rowNode)
    {
        var options = GridOptions;
        if (!options.SuppressRowClickSelection)
        {
            if (options.SuppressRowDeselection && rowNode.IsClicked() && options.RowSelectionType == RowSelectionType.Single) return;
            var isSelected = !rowNode.IsSelected();
            rowNode.SelectThisNode(isSelected);
            rowNode.ClickThisNode(isSelected);
        }
        else
        {
            if (options.SuppressRowDeselection && rowNode.IsClicked()) return;
            rowNode.ClickThisNode(!rowNode.IsClicked());
        }

        RowClicked(rowNode.IsClicked() ? rowNode.RowNodeId : -1);
    }

    private void CellDoubleClicked(BlgCell<TItem> cell)
    {
        if (cell.Kind != BlgCellKind.Data || IsDisabledRow(cell.RowNode)) return;
        RowDoubleClicked(cell.RowNode.RowNodeId);
    }

    private void CellKeyDown(DomEvent e, BlgCell<TItem> cell)
    {
        if (e.Key is "Enter" or " ") CellClicked(cell);
    }

    private void CheckboxClicked(BlgCell<TItem> cell)
    {
        var row = cell.RowNode;
        if (IsDisabledRow(row)) return;
        Scheduler.Batch(() =>
        {
            row.SelectThisNode(!row.IsSelected());
            CheckboxClicked(row.RowNodeId);
            grid?.CellsChanged();
        });
    }

    private void ChangeExpanded(BlgCell<TItem> cell) => ChangeExpanded(cell.RowNode.RowNodeId);

    private void ToggleDetail(BlgCell<TItem> cell)
    {
        if (grid is null || IsDisabledRow(cell.RowNode)) return;
        _ = grid.ToggleRowDetailAsync(cell.RowNode);
    }

    // The detail button's keys are its own: Enter and Space click it, and do not click its cell as well.
    private static void DetailKeyDown()
    {
    }

    /// <summary>Forwards a group's toggle.</summary>
    public void ChangeExpanded(long id) => OnChangeExpanded?.Invoke(id);

    /// <summary>Forwards a cell click.</summary>
    public void CellClicked(CellClikedEventData cellClikedEventData) =>
        OnCellClicked?.Invoke(new CellClikedEventData { RowNodeId = cellClikedEventData.RowNodeId, CellId = cellClikedEventData.CellId });

    private RowNode<TItem>? Find(long rowNodeId) => RowNodes.Value.FirstOrDefault(p => p.RowNodeId == rowNodeId);

    private void RowClicked(long rowNodeId)
    {
        var rowNode = Find(rowNodeId);
        if (!GridOptions.SuppressRowClickSelection)
        {
            ManageSelections(rowNode);
            if (GridOptions.RowSelectionType == RowSelectionType.Single)
            {
                previousClickedRowNode?.ClickThisNode(false);
                previousSelectedRowNode?.SelectThisNode(false);
            }

            previousClickedRowNode = rowNode;
            previousSelectedRowNode = rowNode;
            OnSelectionChanged?.Invoke(selectedRowNodes.Keys.ToList());
        }
        else
        {
            if (previousClickedRowNode != null && previousClickedRowNode.RowNodeId != rowNode?.RowNodeId) previousClickedRowNode.ClickThisNode(false);
            previousClickedRowNode = rowNode;
        }

        OnRowClicked?.Invoke(rowNodeId);
    }

    private void RowDoubleClicked(long rowNodeId) => OnRowDoubleClicked?.Invoke(rowNodeId);

    private void CheckboxClicked(long rowNodeId)
    {
        var rowNode = Find(rowNodeId);
        ManageSelections(rowNode);
        if (GridOptions.RowSelectionType == RowSelectionType.Single) previousSelectedRowNode?.SelectThisNode(false);
        previousSelectedRowNode = rowNode;
        OnSelectionChanged?.Invoke(selectedRowNodes.Keys.ToList());
    }

    private void ManageSelections(RowNode<TItem>? rowNode)
    {
        if (rowNode == null) return;
        var isMultiSelect = GridOptions.RowSelectionType == RowSelectionType.Multiple;
        if (!isMultiSelect)
        {
            if (previousSelectedRowNode != null) selectedRowNodes.Remove(previousSelectedRowNode.RowNodeId);
            if (!selectedRowNodes.ContainsKey(rowNode.RowNodeId)) selectedRowNodes.Add(rowNode.RowNodeId, rowNode);
            return;
        }

        var tree = GridApi.GetTreeRowNodes();

        void HandleParentNode(long rowNodeId, bool isSelected)
        {
            var parentNode = FindParent(tree, rowNodeId);
            if (parentNode == null || !AreAllChildrenInDesiredState(parentNode, isSelected)) return;
            parentNode.Data!.SelectThisNode(isSelected);
            if (isSelected)
            {
                if (!selectedRowNodes.ContainsKey(parentNode.Data.RowNodeId)) selectedRowNodes.Add(parentNode.Data.RowNodeId, parentNode.Data);
            }
            else
            {
                selectedRowNodes.Remove(parentNode.Data.RowNodeId);
            }
        }

        if (rowNode.IsGroup)
        {
            var found = Find(tree, n => n.Data!.RowNodeId == rowNode.RowNodeId);
            foreach (var item in FlattenTree(found!, rowNode.IsSelected()))
            {
                if (rowNode.IsSelected())
                {
                    if (!selectedRowNodes.ContainsKey(item.RowNodeId)) selectedRowNodes.Add(item.RowNodeId, item);
                }
                else
                {
                    selectedRowNodes.Remove(item.RowNodeId);
                }
            }
        }
        else if (rowNode.IsSelected())
        {
            if (!selectedRowNodes.ContainsKey(rowNode.RowNodeId)) selectedRowNodes.Add(rowNode.RowNodeId, rowNode);
        }
        else
        {
            selectedRowNodes.Remove(rowNode.RowNodeId);
        }

        HandleParentNode(rowNode.RowNodeId, rowNode.IsSelected());
    }

    private static TreeRowNode<TItem>? Find(TreeRowNode<TItem> node, Func<TreeRowNode<TItem>, bool> predicate)
    {
        if (predicate(node)) return node;
        foreach (var child in node.Children!)
        {
            var found = Find(child, predicate);
            if (found != null) return found;
        }

        return null;
    }

    private static List<RowNode<TItem>> FlattenTree(TreeRowNode<TItem> tree, bool isSelected)
    {
        var rowNodeList = new List<RowNode<TItem>>();
        if (tree.Data != null)
        {
            tree.Data.SelectThisNode(isSelected);
            rowNodeList.Add(tree.Data);
        }

        foreach (var child in tree.Children!) rowNodeList.AddRange(FlattenTree(child, isSelected));
        return rowNodeList;
    }

    private static bool AreAllChildrenInDesiredState(TreeRowNode<TItem> parentNode, bool desiredState)
    {
        foreach (var child in parentNode.Children!)
        {
            if (child.Data != null && child.Data.IsSelected() != desiredState) return false;
            if (!AreAllChildrenInDesiredState(child, desiredState)) return false;
        }

        return true;
    }

    private static TreeRowNode<TItem>? FindParent(TreeRowNode<TItem> currentNode, long childRowNodeId)
    {
        foreach (var child in currentNode.Children!)
        {
            if (child.Data != null && child.Data.RowNodeId == childRowNodeId) return currentNode;
            var foundParent = FindParent(child, childRowNodeId);
            if (foundParent != null) return foundParent;
        }

        return null;
    }

    /// <summary>Selects or clears every rendered row (the header checkbox); disabled rows stay unselected.</summary>
    public void SelectallNotify(bool isSelected)
    {
        var tree = GridApi.GetTreeRowNodes();
        if (isSelected)
        {
            foreach (var rowNode in RowNodes.Value)
            {
                if (!rowNode.IsDetail) ManageSelectionsForSelectAll(rowNode, true, tree);
            }
        }
        else
        {
            foreach (var rowNode in RowNodes.Value) rowNode.SelectThisNode(false);
            selectedRowNodes = new Dictionary<long, RowNode<TItem>>();
        }
    }

    private void ManageSelectionsForSelectAll(RowNode<TItem> rowNode, bool isSelected, TreeRowNode<TItem> tree)
    {
        ApplySelectAll(rowNode, isSelected);
        if (!rowNode.IsGroup) return;
        var found = Find(tree, n => n.Data!.RowNodeId == rowNode.RowNodeId);
        if (found == null) return;
        foreach (var item in FlattenTree(found, isSelected)) ApplySelectAll(item, isSelected);
        var parentNode = FindParent(tree, rowNode.RowNodeId);
        if (parentNode == null || !AreAllChildrenInDesiredState(parentNode, isSelected)) return;
        parentNode.Data!.SelectThisNode(isSelected);
        if (isSelected) selectedRowNodes[parentNode.Data.RowNodeId] = parentNode.Data;
        else selectedRowNodes.Remove(parentNode.Data.RowNodeId);
    }

    // Disabled rows stay unselected, as in the grid's own select-all walk behind the header checkbox.
    private void ApplySelectAll(RowNode<TItem> rowNode, bool isSelected)
    {
        var selected = isSelected && !IsDisabledRow(rowNode);
        rowNode.SelectThisNode(selected);
        if (selected) selectedRowNodes[rowNode.RowNodeId] = rowNode;
        else selectedRowNodes.Remove(rowNode.RowNodeId);
    }
}
