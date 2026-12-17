using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// The header cells of one zone of a <see cref="BlgGrid{TItem}"/>: the select-all checkbox, the grouping cell, a cell per column
/// with sort, advanced filter, group and resize controls, and the filter row. Port of Dnet.Blazor's <c>BlgHeader&lt;TItem&gt;</c>.
/// </summary>
/// <remarks>
/// <para>The component's root is the zone's header grid, so its cells are that grid's children as in Dnet.Blazor.</para>
/// <para>Dnet.Blazor measures the centre header's width after each render; the grid's behaviour element measures it (ADR-0013),
/// so <see cref="OnHeaderWithChange"/> is raised by the grid. <c>aria-sort</c> keeps Dnet.Blazor's values.</para>
/// <para>A filter field edits <see cref="GridColumn{TItem}.Filter"/>, as Dnet.Blazor's <c>@bind-Value</c> does.</para>
/// </remarks>
public sealed partial class BlgHeader<TItem>
{
    private readonly Signal<int> headerVersion = new(0);
    private readonly Dictionary<GridColumn<TItem>, Field<string>> filterFields = new();
    private BlgGrid<TItem>? grid;
    private DnetLocalizer localizer = null!;
    private bool isExpanded;

    /// <summary>The zone's columns.</summary>
    public Prop<List<GridColumn<TItem>>> GridColumns { get; set; } = new(new List<GridColumn<TItem>>());

    /// <summary>The grouping column.</summary>
    public GridColumn<TItem> GroupGridColumn { get; set; } = new();

    /// <summary>The grouped columns' data fields.</summary>
    public List<string> GroupByColumns { get; set; } = new();

    /// <summary>The grid is grouped.</summary>
    public Prop<bool> HasGrouping { get; set; } = false;

    /// <summary>The groups are expanded.</summary>
    public Prop<bool> IsExpanded { get; set; } = false;

    /// <summary>The select-all checkbox is in this zone.</summary>
    public Prop<bool> CheckboxSelectionPinned { get; set; } = false;

    /// <summary>The zone.</summary>
    public Pinned Pinned { get; set; }

    /// <summary>The grid's options.</summary>
    public GridOptions<TItem> GridOptions
    {
        get => OptionsSource.Value;
        set => OptionsSource = new(value);
    }

    internal Prop<GridOptions<TItem>> OptionsSource { get; set; } = new(new GridOptions<TItem>());

    /// <summary>Raised when a simple filter changes.</summary>
    public Action? OnFilter { get; set; }

    /// <summary>Raised when an advanced filter is applied or reset.</summary>
    public Action? OnAdvancedFilter { get; set; }

    /// <summary>Raised with a column's data field when its sort is used.</summary>
    public Action<string>? OnSort { get; set; }

    /// <summary>Raised with a column's data field when it is grouped.</summary>
    public Action<string>? OnAddGroup { get; set; }

    /// <summary>Raised with a column's data field when it is ungrouped.</summary>
    public Action<string>? OnDeleteGroup { get; set; }

    /// <summary>Raised with the select-all checkbox's new state.</summary>
    public Action<bool>? OnChangeSelectAllNodes { get; set; }

    /// <summary>
    /// Raised with a column's data field and the pointer's x when a resize handle is pressed (mouse, pen or touch). The grid
    /// does not listen to it: its behaviour element follows the handle (ADR-0021).
    /// </summary>
    public Action<Tuple<string, int>>? OnMouseDown { get; set; }

    /// <summary>Raised with the centre header's complete width (raised by the grid in the port).</summary>
    public Action<int>? OnHeaderWithChange { get; set; }

    /// <summary>Identifies this grid's centre header when measuring its complete width.</summary>
    public string HeaderContainerId { get; set; } = "blgHeaderConatiner";

    /// <summary>Raised with the groups' new expanded state.</summary>
    public Action<bool>? OnExpandCollapse { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public string? SortIconClassValue { get; set; }

    /// <summary>The select-all checkbox's state.</summary>
    public bool AllNodesSelected { get; set; }

    /// <summary>Re-renders the header (Dnet.Blazor's <c>ActiveRender</c>).</summary>
    public void ActiveRender() => headerVersion.Value = headerVersion.Peek() + 1;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        grid = Use(BlgGrid<TItem>.Current);
        AllNodesSelected = false;
        // Dnet.Blazor's OnParametersSet: the grouping header follows the grid's expanded state.
        new Effect(() =>
        {
            var expanded = IsExpanded.Value;
            if (HasGrouping.Value && GridColumns.Value.Count > 0 && Pinned == Pinned.None && GridOptions.EnableGrouping)
            {
                isExpanded = expanded;
                ActiveRender();
            }
        });
        // A filter cleared by the grid (DeselectAllFiltered) shows in its field.
        new Effect(() =>
        {
            Track();
            foreach (var pair in filterFields)
            {
                var value = pair.Key.Filter ?? "";
                if (pair.Value.Peek() != value) pair.Value.Value = value;
            }
        });
    }

    // The header's texts follow the grid, the header and the language (the app may rename headers when it changes).
    private void Track()
    {
        _ = headerVersion.Value;
        _ = grid?.Version;
        _ = localizer.Culture;
    }

    // The zone's header grid, which Dnet.Blazor's BlgGrid.razor writes around the header cells.

    private string? ContainerId() => Pinned == Pinned.None ? HeaderContainerId : null;

    private string ContainerClass() => Pinned switch
    {
        Pinned.Left => "blg-pinned-left-header",
        Pinned.None => "blg-header-container",
        Pinned.Right => "blg-pinned-right-header",
        _ => throw new ArgumentOutOfRangeException(nameof(Pinned), Pinned, "Unknown zone."),
    };

    private string ContainerRole() => Pinned == Pinned.None ? "rowgroup" : "presentation";

    private string? ContainerStyle() => grid?.HeaderStyle(Pinned);

    private string HeaderCellClass() => "blg-header-cell " + (Pinned == Pinned.None ? "blg-header-cell-notpinned" : "");

    private bool HasColumns() => GridColumns.Value.Count > 0;

    private bool ShowsCheckboxCell() => GridOptions.CheckboxSelectionColumn && CheckboxSelectionPinned.Value;

    private bool ShowsGroupCell() => HasGrouping.Value && HasColumns() && Pinned == Pinned.None && GridOptions.EnableGrouping;

    private bool ShowsGroupFilterCell() => HasGrouping.Value && HasColumns() && Pinned == Pinned.None;

    private bool ShowsDebugCell() => GridOptions.IsDebugMode && HasColumns();

    private bool ShowsFilterRow() => !GridOptions.SuppressFilterRow;

    private string Height() => GridOptions.HeaderHeight.ToString(CultureInfo.InvariantCulture) + "px";

    private string CheckboxHeaderStyle() => "flex: 1 0 40px; height: " + Height() + "; border: none";

    private string GroupHeaderStyle()
    {
        Track();
        return "flex: " + Number(GroupGridColumn.CanGrow) + " " + Number(GroupGridColumn.CanShrink) + " auto; height: " + Height() + ";";
    }

    private string GroupFilterStyle()
    {
        Track();
        return "flex: " + Number(GroupGridColumn.CanGrow) + " " + Number(GroupGridColumn.CanShrink) + " auto; width: " + Number(GroupGridColumn.Width) + "px;";
    }

    private string ExpandLabel()
    {
        Track();
        return localizer[isExpanded ? "Grid.CollapseAll" : "Grid.ExpandAll"];
    }

    private string ExpandIconClass()
    {
        Track();
        return "blg-icon " + (isExpanded ? "blg-icon-collapse" : "blg-icon-expand");
    }

    private static readonly List<GridColumn<TItem>> NoColumns = new();

    private List<GridColumn<TItem>> VisibleColumns()
    {
        Track();
        return GridColumns.Value.FindAll(p => !p.Hide);
    }

    private List<GridColumn<TItem>> FilterColumns() => ShowsFilterRow() ? VisibleColumns() : NoColumns;

    private string HeaderName(GridColumn<TItem> header)
    {
        Track();
        return header.HeaderName ?? "";
    }

    private string AriaSort(GridColumn<TItem> header)
    {
        Track();
        return header.SortStatus switch
        {
            SortOrder.Ascending => "ascending",
            SortOrder.Descending => "descending",
            _ => "none",
        };
    }

    private string SortIconClass(GridColumn<TItem> header)
    {
        Track();
        var icon = header.IsSortAscending() ? "blg-icon-asc" : header.IsSortDescending() ? "blg-icon-desc" : "blg-icon-sort";
        return "blg-icon " + icon;
    }

    private static string CellTextStyle(GridColumn<TItem> header) =>
        header.WrapHeaderText ? "white-space: normal; line-height: 15px;" : "overflow: hidden;text-overflow: ellipsis;";

    private string SortByLabel(GridColumn<TItem> header) => localizer.Format("Grid.SortBy", HeaderName(header));

    private string ChangeSortLabel(GridColumn<TItem> header) => localizer.Format("Grid.ChangeSort", HeaderName(header));

    private string UngroupLabel(GridColumn<TItem> header) => localizer.Format("Grid.Ungroup", HeaderName(header));

    private string GroupByLabel(GridColumn<TItem> header) => localizer.Format("Grid.GroupBy", HeaderName(header));

    private string ResizeLabel(GridColumn<TItem> header) => localizer.Format("Grid.ResizeColumn", HeaderName(header));

    private string FilterLabel(GridColumn<TItem> header) => localizer.Format("Grid.FilterColumn", HeaderName(header));

    // Dnet.Blazor shows the handle on the centre columns that grow; the options and the column can ask for it elsewhere (ADR-0021).
    private bool IsResizable(GridColumn<TItem> header)
    {
        Track();
        return BlgGrid<TItem>.IsColumnResizable(header, GridOptions);
    }

    private string MinWidthText(GridColumn<TItem> header)
    {
        Track();
        return Number(BlgGrid<TItem>.ResizeBounds(header, GridOptions).Min);
    }

    private string? MaxWidthText(GridColumn<TItem> header)
    {
        Track();
        return BlgGrid<TItem>.ResizeBounds(header, GridOptions).Max is { } max ? Number(max) : null;
    }

    // The right zone is held by its right edge: its columns are resized from their left one.
    private string? ResizeEdge() => Pinned == Pinned.Right ? "start" : null;

    private string WidthText(GridColumn<TItem> header)
    {
        Track();
        return Number(header.Width);
    }

    // Dnet.Blazor's inline style, plus touch-action so a finger on the handle resizes instead of scrolling the page.
    private string SeparatorStyle() =>
        "cursor:col-resize; position:absolute; height:" + Height() + "; user-select:none; width:7px; background-color:transparent; color: transparent; "
        + (Pinned == Pinned.Right ? "left: 0px; margin-left: -4px" : "right: 0px; margin-right: -4px") + "; touch-action: none";

    private bool ShowsAdvancedFilter(GridColumn<TItem> header) =>
        header.CellDataType != CellDataType.None && GridOptions.EnableAdvancedFilter && header.EnableAdvancedFilter;

    private bool IsFiltered(GridColumn<TItem> header)
    {
        Track();
        return !string.IsNullOrEmpty(header.AdvancedFilterModel.Value);
    }

    private bool ShowsGroupButton(GridColumn<TItem> header) => GridOptions.EnableGrouping && header.ShowGroupingButtons;

    private bool IsGrouped(GridColumn<TItem> header)
    {
        Track();
        return GroupByColumns.Contains(header.DataField);
    }

    // 1: a text field (text, number, boolean); 2: a date picker; 0: no filter.
    private static int FilterKind(GridColumn<TItem> header)
    {
        if (header.CellDataType == CellDataType.None || !header.EnableSimpleFilter) return 0;
        return header.CellDataType == CellDataType.Date ? 2 : 1;
    }

    // Dnet.Blazor wraps each filter field in an EditForm over the column, so the input carries valid/modified classes; a field
    // gives the port's inputs the same classes.
    private Field<string> FilterField(GridColumn<TItem> header)
    {
        if (!filterFields.TryGetValue(header, out var field))
        {
            field = new Field<string>(header.Filter ?? "");
            filterFields[header] = field;
        }

        return field;
    }

    // Dnet.Blazor's EditForm swallows the submit of a filter field (Enter).
    private static void NoSubmit()
    {
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private void AdvancedFilter(bool filter)
    {
        OnAdvancedFilter?.Invoke();
        ActiveRender();
    }

    private void StopTyping()
    {
        OnFilter?.Invoke();
        ActiveRender();
    }

    private void Sort(GridColumn<TItem> header)
    {
        OnSort?.Invoke(header.DataField);
        ActiveRender();
    }

    private void AddGroup(string dataField)
    {
        OnAddGroup?.Invoke(dataField);
        ActiveRender();
    }

    private void DeleteGroup(string dataField)
    {
        OnDeleteGroup?.Invoke(dataField);
        ActiveRender();
    }

    private void ChangeSelectAllNodes()
    {
        AllNodesSelected = !AllNodesSelected;
        OnChangeSelectAllNodes?.Invoke(AllNodesSelected);
    }

    private void MouseDown(GridColumn<TItem> header, double clientX) =>
        OnMouseDown?.Invoke(new Tuple<string, int>(header.DataField, (int)clientX));

    private void Expand()
    {
        isExpanded = !isExpanded;
        ActiveRender();
        OnExpandCollapse?.Invoke(isExpanded);
    }

    // The picker has already written the column's filter (Dnet.Blazor's @bind-Value); Dnet.Blazor's formatted day is passed to
    // an OnFilter that takes no argument.
    private void DaySelected(CalendarDay daySelected, GridColumn<TItem> header)
    {
        OnFilter?.Invoke();
        ActiveRender();
    }
}
