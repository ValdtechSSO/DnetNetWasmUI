using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// The cells of one row in one zone of a <see cref="BlgGrid{TItem}"/> (pinned left, centre, pinned right): the selection
/// checkbox, the grouping cell, the data cells with their spans and templates, or a group row. Port of Dnet.Blazor's
/// <c>BlgRow&lt;TItem&gt;</c>.
/// </summary>
/// <remarks>
/// <para>The cells keep Dnet.Blazor's classes, ids, data attributes and ARIA. Class and style values are written on one line, where
/// the Razor markup keeps its line breaks; the class lists and declarations are the same. <c>aria-selected</c>, <c>aria-disabled</c>
/// and <c>aria-expanded</c> carry <c>true</c>/<c>false</c> where Dnet.Blazor renders empty boolean attributes (ADR-0007).</para>
/// <para>The row's classes (<see cref="GridOptions{TItem}.RowClasses"/>, <see cref="GridOptions{TItem}.RowClassFn"/>, alternate
/// colours) follow the current options and row position.</para>
/// </remarks>
public sealed partial class BlgRow<TItem>
{
    private readonly Signal<int> rowVersion = new(0);
    private readonly Dictionary<GridColumn<TItem>, CellInfo> cells = new();
    private readonly List<GridColumn<TItem>> visibleCells = new();
    private BlgGrid<TItem>? grid;
    private DnetLocalizer localizer = null!;
    private Computed<string> rowCssClasses = null!;
    private (int Grid, int Row, int RowId, object? Columns, bool First, bool Checkbox, bool Grouping, string Culture)? stamp;

    /// <summary>Raised with the clicked cell's row and column ids.</summary>
    public Action<CellClikedEventData>? OnCellClicked { get; set; }

    /// <summary>Raised with the row's id when the row is clicked into the marked state, or -1 when the mark is removed.</summary>
    public Action<long>? OnRowClicked { get; set; }

    /// <summary>Raised with the row's id on a double click.</summary>
    public Action<long>? OnRowDoubleClicked { get; set; }

    /// <summary>Raised with a group's id when its toggle is used.</summary>
    public Action<long>? OnChangeExpanded { get; set; }

    /// <summary>Raised with the row's id when its checkbox is used.</summary>
    public Action<long>? OnCheckboxClicked { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not raise it).</summary>
    public Action<long>? OnMouseOver { get; set; }

    /// <summary>The row.</summary>
    public RowNode<TItem>? RowNode { get; set; }

    /// <summary>The row's position (1-based, for <c>aria-rowindex</c> and <c>data-blg-row-index</c>).</summary>
    public Prop<int> RowId { get; set; } = 0;

    /// <summary>The zone's columns.</summary>
    public Prop<List<GridColumn<TItem>>?> GridColumns { get; set; } = new((List<GridColumn<TItem>>?)null);

    /// <summary>The grouping column.</summary>
    public GridColumn<TItem>? GroupGridColumn { get; set; }

    /// <summary>The grid's options.</summary>
    public GridOptions<TItem>? GridOptions
    {
        get => OptionsSource.Value;
        set => OptionsSource = new(value);
    }

    internal Prop<GridOptions<TItem>?> OptionsSource { get; set; } = new((GridOptions<TItem>?)null);

    /// <summary>The grid's API.</summary>
    public GridApi<TItem>? GridApi { get; set; }

    /// <summary>The grid is grouped.</summary>
    public Prop<bool> HasGrouping { get; set; } = false;

    /// <summary>The zone.</summary>
    public Pinned Pinned { get; set; }

    /// <summary>The selection checkbox is in this zone.</summary>
    public Prop<bool> CheckboxSelectionPinned { get; set; } = false;

    /// <summary>The row's first data cell takes the focus (<c>tabindex="0"</c>).</summary>
    public Prop<bool> IsInitialFocusCell { get; set; } = false;

    /// <summary>The zone that renders the row.</summary>
    public BlGridMessageEmitter ComponentName { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        grid = Use(BlgGrid<TItem>.Current);
        rowCssClasses = new Computed<string>(GetRowCssClasses);
    }

    // Reads every value a cell's rendering depends on, so the bindings follow the grid and the row.
    private void Track()
    {
        _ = rowVersion.Value;
        _ = grid?.Version;
    }

    private bool HasCheckboxCell() => GridOptions!.CheckboxSelectionColumn && CheckboxSelectionPinned.Value;

    private bool HasGroupingCell() => !RowNode!.IsGroup && HasGrouping.Value && (GridColumns.Value?.Count ?? 0) > 0 && Pinned == Pinned.None;

    private bool IsWideGroup() => RowNode!.IsGroup && HasGrouping.Value && (GridColumns.Value?.Count ?? 0) > 0 && Pinned == Pinned.None;

    private string RowNodeIdText() => RowNode!.RowNodeId.ToString(CultureInfo.InvariantCulture);

    private string RowIndexText() => RowId.Value.ToString(CultureInfo.InvariantCulture);

    private string CellElementId(int cellId) => "Row" + RowNodeIdText() + "Cell" + cellId.ToString(CultureInfo.InvariantCulture);

    private bool IsSelected()
    {
        Track();
        return RowNode!.IsSelected();
    }

    private string SelectRowLabel() => localizer.Format("Grid.SelectRow", RowId.Value);

    private string? AriaSelected() => IsSelected() ? "true" : "false";

    private string AriaDisabled() => GetDisableRow() ? "true" : "false";

    private string AriaExpanded()
    {
        Track();
        return RowNode!.Expanded ? "true" : "false";
    }

    // The row's own state classes, after the zone's edge classes.
    private string StateClasses(bool spanned, bool group)
    {
        Track();
        var node = RowNode!;
        var disabled = !group && GetDisableRow();
        var builder = new StringBuilder();
        Append(builder, rowCssClasses.Value);
        if (node.IsHovered() && !spanned) Append(builder, "blg-hover-class");
        if (node.IsClicked() && !spanned && !node.IsSelected() && !disabled) Append(builder, "blg-row-clicked");
        if (node.IsSelected() && !spanned && !disabled) Append(builder, "blg-row-selected");
        return builder.ToString();
    }

    private string CheckboxCellClass() => Classes("blg-cell blg-cell-value blg-selection-checkbox-wrapper", RowEdgeClasses(true, false), StateClasses(false, false));

    private string CheckboxCellStyle() => "flex:0 0 auto; width: 40px; height: " + Px(GridOptions!.RowHeight) + "; grid-column: 1/1";

    private string GroupingCellClass() => Classes("blg-cell blg-cell-value", RowEdgeClasses(!HasCheckboxCell(), false), StateClasses(false, false));

    private string GroupingCellStyle()
    {
        Track();
        return "height: " + Px(GridOptions!.RowHeight) + "; width: " + Px(GroupGridColumn!.Width) + ";";
    }

    private List<GridColumn<TItem>> DataCells()
    {
        EnsureLayout();
        return RowNode!.IsGroup ? new List<GridColumn<TItem>>() : new List<GridColumn<TItem>>(visibleCells);
    }

    private string DataCellClass(GridColumn<TItem> cell)
    {
        var info = Info(cell);
        var spanned = cell.RowSpanFn != null;
        var classes = Classes("blg-cell blg-cell-value", RowEdgeClasses(info.Opens, info.Closes), StateClasses(spanned, false));
        return GetDisableRow() ? Classes(classes, "blg-row-disabled") : classes;
    }

    private string DataCellId(GridColumn<TItem> cell) => CellElementId(Info(cell).CellId);

    private string CellIdText(GridColumn<TItem> cell) => Info(cell).CellId.ToString(CultureInfo.InvariantCulture);

    private string SpanRowText(GridColumn<TItem> cell) => Info(cell).SpanRow.ToString(CultureInfo.InvariantCulture);

    private string TabIndex(GridColumn<TItem> cell) => IsInitialFocusCell.Value && Info(cell).CellId == 1 ? "0" : "-1";

    private string DataCellStyle(GridColumn<TItem> cell)
    {
        var info = Info(cell);
        return "justify-content: " + cell.AlingContent + "; grid-column-end: span " + info.GridColumnEnd.ToString(CultureInfo.InvariantCulture)
            + "; grid-row-end: span " + info.SpanRow.ToString(CultureInfo.InvariantCulture) + "; " + info.Style;
    }

    private string CellData(GridColumn<TItem> cell) => Info(cell).Data;

    private static string TextStyle(GridColumn<TItem> cell) => cell.WrapCellText ? "white-space: normal;" : "overflow: hidden;text-overflow: ellipsis;";

    // Dnet.Blazor's cell content: the template function (when there is no component template), the component template, the
    // value in a span, or an empty span.
    private Slot CellContent(GridColumn<TItem> cell) => new(() =>
    {
        if (cell.CellTemplateFn != null && cell.CellTemplate == null) return cell.CellTemplateFn(Params(cell));
        if (cell.CellTemplate != null) return cell.CellTemplate(Params(cell));
        if (cell.CellDataFn != null) return Span(Style(TextStyle(cell)), Text(() => CellData(cell)));
        return Span();
    });

    // Dnet.Blazor's @ref on every data cell keeps the last one as the row's focus element.
    private Content[] FocusCapture() => new[] { DnetAttributes.OnElement(element => RowNode!.SetFocusElement(element)) };

    private List<GridColumn<TItem>> GroupCells()
    {
        Track();
        var columns = GridColumns.Value;
        if (!RowNode!.IsGroup || IsWideGroup() || columns is null) return new List<GridColumn<TItem>>();
        return new List<GridColumn<TItem>>(columns);
    }

    private string GroupRowClass(bool start, bool end) => Classes("blg-cell blg-cell-value", RowEdgeClasses(start && !HasCheckboxCell(), end), StateClasses(false, true));

    private string GroupCellClass(GridColumn<TItem> cell)
    {
        var columns = GridColumns.Value!;
        var index = columns.IndexOf(cell);
        return GroupRowClass(index == 0, index == columns.Count - 1);
    }

    private string WideGroupStyle()
    {
        var checkboxCounter = GridOptions!.CheckboxSelectionColumn && CheckboxSelectionPinned.Value ? 1 : 0;
        var columns = GridColumns.Value!.Count;
        return "height: " + Px(GridOptions.RowHeight) + "; grid-column: " + (1 + checkboxCounter).ToString(CultureInfo.InvariantCulture) + "/"
            + (columns + 2 + checkboxCounter).ToString(CultureInfo.InvariantCulture);
    }

    // Dnet.Blazor writes 30 * (Level - 1) + "px"; a null level gives "px".
    private string GroupPadding() => RowNode!.Level is { } level ? (30 * (level - 1)).ToString(CultureInfo.InvariantCulture) + "px" : "px";

    private string GroupContentStyle() => "padding-left: " + GroupPadding() + "; width: 100%; display: flex";

    private string GroupPaddingStyle() => "padding-left: " + GroupPadding() + "; width: 100%; display: flex";

    private string GroupIconClass()
    {
        Track();
        return "blg-icon " + (RowNode!.Expanded ? "blg-icon-tree-open" : "blg-icon-tree-closed");
    }

    private string GroupToggleLabel()
    {
        Track();
        return localizer.Format(RowNode!.Expanded ? "Grid.CollapseGroup" : "Grid.ExpandGroup", RowNode.GroupValue);
    }

    private CellInfo Info(GridColumn<TItem> cell)
    {
        EnsureLayout();
        return cells.TryGetValue(cell, out var info) ? info : CellInfo.Empty;
    }

    // Dnet.Blazor's cell loop: rows spanned from above and columns spanned from the left are skipped, the rest are numbered.
    private void EnsureLayout()
    {
        Track();
        var columns = GridColumns.Value;
        var current = (rowVersion.Peek(), grid?.Version ?? 0, RowId.Value, (object?)columns, RowNode!.First, HasCheckboxCell(), HasGroupingCell(), localizer.Culture.Name);
        if (stamp == current) return;
        stamp = current;
        cells.Clear();
        visibleCells.Clear();
        if (columns is null || RowNode.IsGroup) return;
        var node = RowNode;
        var hasCheckboxCell = current.Item6;
        var hasGroupingCell = current.Item7;
        var gridColumns = columns.FindAll(p => !p.Hide);
        var cellId = 0;
        uint spanColumnBy = 0;
        for (var i = 0; i < gridColumns.Count; ++i)
        {
            var cell = gridColumns[i];
            if (!node.First && node.RowSpanSkippedCells != null && node.RowSpanSkippedCells.TryGetValue(cell, out var skipped) && skipped) continue;
            if (spanColumnBy > 0)
            {
                spanColumnBy--;
                continue;
            }

            var cellParams = Params(cell);
            var columnSpan = cell.ColumnSpanFn?.Invoke(cellParams) ?? 1;
            spanColumnBy = columnSpan - 1;
            uint spanRowBy = 1;
            if (node.RowSpanTargetCells != null && node.RowSpanTargetCells.TryGetValue(cell, out var target)) spanRowBy = Math.Max(spanRowBy, target);
            if (node.First && node.RowSpanSkippedCells != null && node.RowSpanSkippedCells.TryGetValue(cell, out var firstSkipped) && firstSkipped)
                spanRowBy = node.FirstSpanRow![cell];
            cellId++;
            cells[cell] = new CellInfo
            {
                CellId = cellId,
                SpanRow = spanRowBy,
                GridColumnEnd = (int)Math.Min(columnSpan, (uint)(gridColumns.Count - i)),
                Opens = i == 0 && !hasCheckboxCell && !hasGroupingCell,
                Closes = i + (long)spanColumnBy + 1 >= gridColumns.Count,
                Data = FormatData(cell, cellParams),
                Style = cell.CellStyleFn != null ? string.Concat(cell.CellStyleFn(cellParams)) : "",
            };
            visibleCells.Add(cell);
        }
    }

    private string FormatData(GridColumn<TItem> cell, CellParams<TItem> cellParams)
    {
        if (cell.CellDataFn == null) return string.Empty;
        var result = cell.CellDataFn(cellParams);
        if (result == null) return string.Empty;
        if (cell.CellDataType != CellDataType.Date) return result.ToString() ?? string.Empty;
        return DateTime.TryParse(Convert.ToString(result, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? localizer.Culture.FormatDate(date, cell.DateFormat)
            : string.Empty;
    }

    private CellParams<TItem> Params(GridColumn<TItem> cell) => new() { RowData = RowNode!.RowData, GridColumn = cell, GridApi = GridApi, RowNode = RowNode };

    private string GetRowCssClasses()
    {
        var options = GridOptions!;
        var cellParams = new CellParams<TItem> { RowData = RowNode!.RowData, GridApi = GridApi, RowNode = RowNode };
        var rowClassFunc = options.RowClassFn != null ? string.Concat(options.RowClassFn(cellParams)) : "";
        var rowId = RowId.Value;
        // Dnet.Blazor's CssBuilder: the joined row classes, then the alternate-colour classes (with their trailing space) and
        // the row function's classes, each added with a separating space.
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

    private static string Classes(params string?[] parts)
    {
        var builder = new StringBuilder();
        foreach (var part in parts) Append(builder, part);
        return builder.ToString();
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

    private static string Px(int value) => value.ToString(CultureInfo.InvariantCulture) + "px";

    private bool GetDisableRow() => GridOptions?.DisableRow != null && RowNode!.RowData != null && GridOptions.DisableRow(RowNode.RowData);

    private void Changed() => rowVersion.Value = rowVersion.Peek() + 1;

    private void ChangeExpanded() => OnChangeExpanded?.Invoke(RowNode!.RowNodeId);

    private void CellClicked(GridColumn<TItem> cell)
    {
        if (GetDisableRow()) return;
        OnCellClicked?.Invoke(new CellClikedEventData { RowNodeId = RowNode!.RowNodeId, CellId = cell.ColumnId });
        RowClicked();
    }

    private void RowClicked()
    {
        var rowNode = RowNode!;
        var options = GridOptions!;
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

        Changed();
        OnRowClicked?.Invoke(rowNode.IsClicked() ? rowNode.RowNodeId : -1);
    }

    private void RowDoubleClicked()
    {
        if (GetDisableRow()) return;
        OnRowDoubleClicked?.Invoke(RowNode!.RowNodeId);
    }

    private void CellKeyDown(DomEvent e, GridColumn<TItem> cell)
    {
        if (e.Key is "Enter" or " ") CellClicked(cell);
    }

    private void CheckboxClicked()
    {
        if (GetDisableRow()) return;
        RowNode!.SelectThisNode(!RowNode.IsSelected());
        Changed();
        OnCheckboxClicked?.Invoke(RowNode.RowNodeId);
    }

    private sealed class CellInfo
    {
        public static readonly CellInfo Empty = new();

        public int CellId { get; set; }

        public uint SpanRow { get; set; } = 1;

        public int GridColumnEnd { get; set; } = 1;

        public bool Opens { get; set; }

        public bool Closes { get; set; }

        public string Data { get; set; } = "";

        public string Style { get; set; } = "";
    }
}
