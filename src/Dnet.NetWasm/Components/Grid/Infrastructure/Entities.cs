using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.Grid.Infrastructure.Entities
{
    /// <summary>What a column function receives: the row, the column, the row's data and the grid API.</summary>
    public class BaseColDefParams<TItem>
    {
        /// <summary>The row.</summary>
        public RowNode<TItem>? RowNode { get; set; }

        /// <summary>The column.</summary>
        public GridColumn<TItem>? GridColumn { get; set; }

        /// <summary>The row's data.</summary>
        public TItem? RowData { get; set; }

        /// <summary>The grid API.</summary>
        public GridApi<TItem>? GridApi { get; set; }
    }

    /// <summary>What a cell function receives.</summary>
    public class CellParams<TItem> : BaseColDefParams<TItem>
    {
    }

    /// <summary>What a column-level function receives.</summary>
    public class ColParams<TItem> : BaseColDefParams<TItem>
    {
    }

    /// <summary>What a row-level function receives.</summary>
    public class RowParams<TItem> : BaseColDefParams<TItem>
    {
    }

    /// <summary>
    /// What a summary cell shows: a column's aggregate in the totals row or in a group row. Not in Dnet.Blazor (ADR-0020).
    /// </summary>
    public class SummaryCellParams<TItem>
    {
        /// <summary>The column.</summary>
        public GridColumn<TItem> GridColumn { get; set; } = null!;

        /// <summary>The aggregated value, or the value given in <c>BlgGrid.Totals</c>; null when no row has a value.</summary>
        public object? Value { get; set; }

        /// <summary>The value as the grid shows it.</summary>
        public string Text { get; set; } = "";

        /// <summary>The column's <see cref="GridColumn{TItem}.AggregateLabel"/>, or an empty string.</summary>
        public string Label { get; set; } = "";

        /// <summary>The aggregated rows' data: a group's rows, or the rows of the totals row's scope.</summary>
        public IReadOnlyList<TItem> Rows { get; set; } = Array.Empty<TItem>();

        /// <summary>True in a group row, false in the totals row.</summary>
        public bool IsGroup { get; set; }
    }

    /// <summary>A row's detail panel was expanded or collapsed. Not in Dnet.Blazor (ADR-0020).</summary>
    public class RowDetailToggledData<TItem>
    {
        /// <summary>The row.</summary>
        public RowNode<TItem> RowNode { get; set; } = null!;

        /// <summary>The panel is now expanded.</summary>
        public bool Expanded { get; set; }
    }

    /// <summary>The user gave a column another width. Not in Dnet.Blazor (ADR-0021).</summary>
    public class ColumnResizedData<TItem>
    {
        /// <summary>The column.</summary>
        public GridColumn<TItem> Column { get; set; } = null!;

        /// <summary>The column's data field.</summary>
        public string DataField { get; set; } = null!;

        /// <summary>The column's new width in pixels.</summary>
        public int Width { get; set; }
    }

    /// <summary>The cell a body reports as clicked (row and column ids).</summary>
    public class CellClikedEventData
    {
        /// <summary>The row's id.</summary>
        public long RowNodeId { get; set; }

        /// <summary>The column's id.</summary>
        public int CellId { get; set; }
    }

    /// <summary>The clicked cell, as the grid raises it.</summary>
    public class CellClikedData<TItem>
    {
        /// <summary>The row.</summary>
        public RowNode<TItem>? RowNode { get; set; }

        /// <summary>The column's id.</summary>
        public int ColumnId { get; set; }

        /// <summary>The column's order.</summary>
        public int ColumnOrder { get; set; }

        /// <summary>The column's header.</summary>
        public string? HeaderName { get; set; }

        /// <summary>The column's data field.</summary>
        public string? DataField { get; set; }

        /// <summary>The column's advanced filter.</summary>
        public AdvancedFilterModel AdvancedFilterModel { get; set; } = new();
    }

    /// <summary>A column of a <c>BlgGrid</c>: its data, header, size, behaviour and templates. Port of Dnet.Blazor's <c>GridColumn&lt;TItem&gt;</c>.</summary>
    /// <remarks>
    /// <see cref="CellTemplateFn"/> returns the cell's content where Dnet.Blazor returns a <c>RenderFragment</c>.
    /// <see cref="CellTemplate"/> builds a component from the cell's <see cref="CellParams{TItem}"/>, where Dnet.Blazor creates the
    /// component <c>Type</c> it is given and sets its <c>CellParams</c> parameter.
    /// </remarks>
    public class GridColumn<TItem>
    {
        /// <summary>Optional decimal contribution to this column's client-side group total. Sums include all
        /// descendant rows regardless of expansion or filtering. A null contribution counts as zero.</summary>
        public Func<TItem, decimal?>? GroupSum { get; set; }

        /// <summary>
        /// The aggregate shown for this column in the totals row and in group rows. It reads the rows' values with
        /// <see cref="CellDataFn"/> and counts the rows that pass the filters. Not in Dnet.Blazor (ADR-0020).
        /// </summary>
        public GridAggregate Aggregate { get; set; } = GridAggregate.None;

        /// <summary>A custom aggregate over the rows' data; it takes precedence over <see cref="Aggregate"/>.</summary>
        public Func<IReadOnlyList<TItem>, object?>? AggregateFn { get; set; }

        /// <summary>A short text shown before the aggregated value, such as <c>Σ</c>; none by default.</summary>
        public string? AggregateLabel { get; set; }

        /// <summary>Formats the aggregated value from the value and the aggregated rows; the grid's format by default.</summary>
        public Func<object?, IReadOnlyList<TItem>, string>? AggregateFormatFn { get; set; }

        /// <summary>The content of this column's summary cells (totals row and group rows), in place of the label and the value.</summary>
        public Func<SummaryCellParams<TItem>, Content>? SummaryCellTemplateFn { get; set; }

        /// <summary>The column's id.</summary>
        public int ColumnId { get; set; }

        /// <summary>The column's position.</summary>
        public int ColumnOrder { get; set; }

        /// <summary>The data type, which selects sorting, filtering and formatting.</summary>
        public CellDataType CellDataType { get; set; }

        /// <summary>Numbers sort as decimals instead of integers.</summary>
        public bool IsDecimalCellDataType { get; set; } = false;

        /// <summary>The header's text.</summary>
        public string HeaderName { get; set; } = null!;

        /// <summary>The header's text wraps.</summary>
        public bool WrapHeaderText { get; set; }

        /// <summary>Header classes.</summary>
        public List<string> HeaderClass { get; set; } = null!;

        /// <summary>The column's key, used by filtering, sorting and grouping.</summary>
        public string DataField { get; set; } = null!;

        /// <summary>Hides the column.</summary>
        public bool Hide { get; set; }

        /// <summary>The width in pixels.</summary>
        public int Width { get; set; }

        /// <summary>The narrowest the user can make the column, in place of <see cref="GridOptions{TItem}.ColumnMinWidth"/>.</summary>
        public int? MinWidth { get; set; }

        /// <summary>The widest the user can make the column, in place of <see cref="GridOptions{TItem}.ColumnMaxWidth"/>.</summary>
        public int? MaxWidth { get; set; }

        /// <summary>The height.</summary>
        public int? Height { get; set; }

        /// <summary>The cells' <c>justify-content</c> (see <see cref="Enums.AlingContent"/>).</summary>
        public string AlingContent { get; set; } = "flex-start";

        /// <summary>Extra classes per cell.</summary>
        public Func<CellParams<TItem>, string>? CellClassFn { get; set; }

        /// <summary>Extra inline style per cell.</summary>
        public Func<CellParams<TItem>, string>? CellStyleFn { get; set; }

        /// <summary>
        /// The user can resize the column, whatever its zone. As in Dnet.Blazor, a centre column that grows (<see cref="CanGrow"/>)
        /// can always be resized; this adds the pinned columns and those that do not grow (ADR-0021).
        /// </summary>
        public bool Resizable { get; set; }

        // The user gave the column its width: it keeps it instead of growing (ADR-0021).
        internal bool UserSized { get; set; }

        // The width the column had before the user's first resize.
        internal int? DeclaredWidth { get; set; }

        /// <summary>1 when the column takes free space (<c>minmax(width, 1fr)</c>).</summary>
        public int CanGrow { get; set; } = 1;

        /// <summary>The flex shrink of the grouping column.</summary>
        public int CanShrink { get; set; } = 0;

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public bool Editable { get; set; }

        /// <summary>The grid groups by this column.</summary>
        public bool RowGroup { get; set; }

        /// <summary>Shows the header's group button.</summary>
        public bool ShowGroupingButtons { get; set; }

        /// <summary>The column's place among the grouped columns, or -1.</summary>
        public int RowGroupIndex { get; set; } = -1;

        /// <summary>Shows a filter field in the filter row.</summary>
        public bool EnableSimpleFilter { get; set; }

        /// <summary>Shows the advanced filter button.</summary>
        public bool EnableAdvancedFilter { get; set; } = false;

        /// <summary>The simple filter's text.</summary>
        public string Filter { get; set; } = "";

        /// <summary>The format of dates.</summary>
        public string DateFormat { get; set; } = "yyyy-MM-dd";

        /// <summary>The advanced filter.</summary>
        public AdvancedFilterModel AdvancedFilterModel { get; set; } = new();

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public Func<CellParams<TItem>, bool>? CheckboxSelectionFn { get; set; }

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public bool HeaderCheckboxSelectionFilteredOnly { get; set; }

        /// <summary>The header sorts the column.</summary>
        public bool Sortable { get; set; }

        /// <summary>The cells' text wraps.</summary>
        public bool WrapCellText { get; set; } = false;

        /// <summary>The current sort.</summary>
        public SortOrder SortStatus { get; set; } = SortOrder.None;

        /// <summary>Where the column is pinned.</summary>
        public Pinned Pinned { get; set; } = Pinned.None;

        /// <summary>The cell's value.</summary>
        public Func<CellParams<TItem>, object>? CellDataFn { get; set; }

        /// <summary>
        /// The row's value as an integer, for a column of whole numbers. With it the column sorts, groups and aggregates by this
        /// number, read without the <c>object</c> that <see cref="CellDataFn"/> makes for each row; <see cref="CellDataFn"/> stays
        /// what the cells show and the filters read. A row without a value returns null. Set one typed function per column; it
        /// may be called more than once for a row. Not in Dnet.Blazor (ADR-0031).
        /// </summary>
        public Func<TItem, long?>? IntegerDataFn { get; set; }

        /// <summary>
        /// The row's value as a <see cref="double"/>, for a column of decimal numbers: see <see cref="IntegerDataFn"/>. The
        /// column sorts by the number itself; a value that is not a number sorts as a row without a value. Not in Dnet.Blazor
        /// (ADR-0031).
        /// </summary>
        public Func<TItem, double?>? DecimalDataFn { get; set; }

        /// <summary>
        /// The row's value as a date: see <see cref="IntegerDataFn"/>. The column sorts by the date itself, to the tick and in
        /// every culture. Not in Dnet.Blazor (ADR-0031).
        /// </summary>
        public Func<TItem, DateTime?>? DateDataFn { get; set; }

        /// <summary>The row's value as a boolean: see <see cref="IntegerDataFn"/>. Not in Dnet.Blazor (ADR-0031).</summary>
        public Func<TItem, bool?>? BooleanDataFn { get; set; }

        /// <summary>The column has a typed function, which decides how it sorts, groups and aggregates.</summary>
        internal bool HasTypedData => IntegerDataFn is not null || DecimalDataFn is not null || DateDataFn is not null || BooleanDataFn is not null;

        /// <summary>The typed function gives a <see cref="double"/> key: the others give a <see cref="long"/>.</summary>
        internal bool SortsByTypedDouble => IntegerDataFn is null && DecimalDataFn is not null;

        /// <summary>
        /// A row's sort key from <see cref="IntegerDataFn"/>, <see cref="DateDataFn"/> or <see cref="BooleanDataFn"/>: the
        /// number, the date's ticks, or 1 for true. A row without a value has the smallest key.
        /// </summary>
        internal long TypedLongKey(TItem? row)
        {
            if (IntegerDataFn is { } integers) return (row is null ? null : integers(row)) ?? long.MinValue;
            if (DateDataFn is { } dates) return ((row is null ? null : dates(row)) ?? DateTime.MinValue).Ticks;
            return row is not null && BooleanDataFn!(row) == true ? 1L : 0L;
        }

        /// <summary>A row's sort key from <see cref="DecimalDataFn"/>: no value and no number are below every number.</summary>
        internal double TypedDoubleKey(TItem? row)
        {
            var value = row is null ? null : DecimalDataFn!(row);
            return value is { } number && !double.IsNaN(number) ? number : double.NegativeInfinity;
        }

        /// <summary>The typed function gives the row a value (for a decimal column, a number).</summary>
        internal bool TypedHasValue(TItem? row)
        {
            if (row is null) return false;
            if (IntegerDataFn is { } integers) return integers(row).HasValue;
            if (DecimalDataFn is { } decimals) return decimals(row) is { } number && !double.IsNaN(number);
            if (DateDataFn is { } dates) return dates(row).HasValue;
            return BooleanDataFn!(row).HasValue;
        }

        /// <summary>The text of the group a row belongs to: its typed value's, or <see cref="CellDataFn"/>'s; null without one.</summary>
        internal string? GroupKey(CellParams<TItem> cellParams)
        {
            if (!HasTypedData) return CellDataFn!(cellParams)?.ToString();
            var row = cellParams.RowData;
            if (row is null) return null;
            if (IntegerDataFn is { } integers) return integers(row)?.ToString();
            if (DecimalDataFn is { } decimals) return decimals(row)?.ToString();
            if (DateDataFn is { } dates) return dates(row)?.ToString();
            return BooleanDataFn!(row)?.ToString();
        }

        /// <summary>How many columns a cell spans.</summary>
        public Func<CellParams<TItem>, uint>? ColumnSpanFn { get; set; }

        /// <summary>How many rows a cell spans.</summary>
        public Func<CellParams<TItem>, uint>? RowSpanFn { get; set; }

        /// <summary>The cell's content (Dnet.Blazor's <c>RenderFragment</c>), used when <see cref="CellTemplate"/> is null.</summary>
        public Func<CellParams<TItem>, Content>? CellTemplateFn { get; set; }

        /// <summary>Builds the cell's component (Dnet.Blazor creates a component <c>Type</c> with a <c>CellParams</c> parameter).</summary>
        public Func<CellParams<TItem>, Component>? CellTemplate { get; set; }

        /// <summary>The column sorts ascending.</summary>
        public bool IsSortAscending() => SortStatus == SortOrder.Ascending;

        /// <summary>The column sorts descending.</summary>
        public bool IsSortDescending() => SortStatus == SortOrder.Descending;

        /// <summary>The column is not sorted.</summary>
        public bool IsSortNone() => SortStatus == SortOrder.None;

        /// <summary>A new column.</summary>
        public GridColumn()
        {
        }

        /// <summary>A copy of <paramref name="gridColumn"/>, as Dnet.Blazor copies it (not every property).</summary>
        public GridColumn(GridColumn<TItem> gridColumn)
        {
            if (gridColumn is null) throw new ArgumentNullException(nameof(gridColumn));
            CanGrow = gridColumn.CanGrow;
            CellDataFn = gridColumn.CellDataFn;
            IntegerDataFn = gridColumn.IntegerDataFn;
            DecimalDataFn = gridColumn.DecimalDataFn;
            DateDataFn = gridColumn.DateDataFn;
            BooleanDataFn = gridColumn.BooleanDataFn;
            GroupSum = gridColumn.GroupSum;
            Aggregate = gridColumn.Aggregate;
            AggregateFn = gridColumn.AggregateFn;
            AggregateLabel = gridColumn.AggregateLabel;
            AggregateFormatFn = gridColumn.AggregateFormatFn;
            SummaryCellTemplateFn = gridColumn.SummaryCellTemplateFn;
            ColumnId = gridColumn.ColumnId;
            CellTemplate = gridColumn.CellTemplate;
            CheckboxSelectionFn = gridColumn.CheckboxSelectionFn;
            DataField = gridColumn.DataField;
            Editable = gridColumn.Editable;
            Filter = gridColumn.Filter;
            AdvancedFilterModel = new AdvancedFilterModel
            {
                AdditionalOperator = gridColumn.AdvancedFilterModel.AdditionalOperator,
                AdditionalValue = gridColumn.AdvancedFilterModel.AdditionalValue,
                Column = gridColumn.AdvancedFilterModel.Column,
                Condition = gridColumn.AdvancedFilterModel.Condition,
                Operator = gridColumn.AdvancedFilterModel.Operator,
                Type = gridColumn.AdvancedFilterModel.Type,
                Value = gridColumn.AdvancedFilterModel.Value,
            };
            CellDataType = gridColumn.CellDataType;
            HeaderCheckboxSelectionFilteredOnly = gridColumn.HeaderCheckboxSelectionFilteredOnly;
            HeaderClass = gridColumn.HeaderClass;
            HeaderName = gridColumn.HeaderName;
            Height = gridColumn.Height;
            Hide = gridColumn.Hide;
            MaxWidth = gridColumn.MaxWidth;
            MinWidth = gridColumn.MinWidth;
            Resizable = gridColumn.Resizable;
            RowGroup = gridColumn.RowGroup;
            RowGroupIndex = gridColumn.RowGroupIndex;
            Sortable = gridColumn.Sortable;
            SortStatus = gridColumn.SortStatus;
            Width = gridColumn.Width;
        }
    }

    /// <summary>The options of a <c>BlgGrid</c>. Port of Dnet.Blazor's <c>GridOptions&lt;TItem&gt;</c>.</summary>
    /// <remarks>The templates are <see cref="Slot"/>s where Dnet.Blazor takes <c>RenderFragment</c>s.</remarks>
    public class GridOptions<TItem>
    {
        private string? ariaLabel;

        /// <summary>Shows each row's id and skips the default operations.</summary>
        public bool IsDebugMode { get; set; }

        /// <summary>The header's height.</summary>
        public int HeaderHeight { get; set; } = 40;

        /// <summary>The header row's height.</summary>
        public int HeaderRowHeight { get; set; } = 40;

        /// <summary>The rows' height.</summary>
        public int RowHeight { get; set; } = 56;

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public List<string> RowStyle { get; set; } = new();

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public Func<CellParams<TItem>, List<string>>? RowStyleFn { get; set; }

        /// <summary>Classes for every row's cells.</summary>
        public List<string> RowClasses { get; set; } = new();

        /// <summary>Classes per row.</summary>
        public Func<CellParams<TItem>, List<string>>? RowClassFn { get; set; }

        /// <summary>An extra class for the grid's container.</summary>
        public string? GridClass { get; set; }

        /// <summary>The header can group by columns.</summary>
        public bool EnableGrouping { get; set; }

        /// <summary>The header shows advanced filters.</summary>
        public bool EnableAdvancedFilter { get; set; }

        /// <summary>The first operator of a text column's advanced filter.</summary>
        public FilterOperator DefaultAdvancedFilterOperator { get; set; } = FilterOperator.Contains;

        /// <summary>
        /// The user can resize every column, the pinned ones and those that do not grow too (ADR-0021). Dnet.Blazor 6.2.1 does not
        /// use it: without it only the centre columns that grow, and the columns marked <see cref="GridColumn{TItem}.Resizable"/>,
        /// have a resize handle.
        /// </summary>
        public bool EnableColResize { get; set; } = false;

        /// <summary>Grouping is done by the app (<c>OnGroupingChanged</c>).</summary>
        public bool EnableServerSideGrouping { get; set; } = false;

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public bool EnableSorting { get; set; } = false;

        /// <summary>Sorting is done by the app (<c>OnSortingChanged</c>).</summary>
        public bool EnableServerSideSorting { get; set; } = false;

        /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
        public bool EnableFilter { get; set; } = false;

        /// <summary>Simple filters are done by the app (as advanced filters, <c>OnAdvancedFilterChanged</c>).</summary>
        public bool EnableServerSideFilter { get; set; } = false;

        /// <summary>Advanced filters are done by the app (<c>OnAdvancedFilterChanged</c>).</summary>
        public bool EnableServerSideAdvancedFilter { get; set; } = false;

        /// <summary>Pagination is done by the app (<c>OnPaginationChanged</c>).</summary>
        public bool EnableServerSidePagination { get; set; } = false;

        /// <summary>Shows one page at a time.</summary>
        public bool Pagination { get; set; } = true;

        /// <summary>Hides the paginator.</summary>
        public bool SuppressPaginationPanel { get; set; }

        /// <summary>Rows per page.</summary>
        public int PaginationPageSize { get; set; } = 25;

        /// <summary>
        /// Page sizes the paginator offers as buttons, such as 10, 25, 50 and 100; none by default. Not in Dnet.Blazor (ADR-0020).
        /// </summary>
        public List<int>? PaginationPageSizeOptions { get; set; }

        /// <summary>The accessible name of the group of page-size buttons.</summary>
        public string? PaginationPageSizeLabel { get; set; }

        /// <summary>The first page shown.</summary>
        public int PaginationStartPage { get; set; } = 1;

        /// <summary>The total number of rows with server-side pagination.</summary>
        public int NumberOfRows { get; set; }

        /// <summary>The width of a column declared without one (ADR-0022). Dnet.Blazor 6.2.1 does not use it.</summary>
        public int? ColumnWidth { get; set; } = 200;

        /// <summary>
        /// The narrowest a column can be resized to, unless it has a <see cref="GridColumn{TItem}.MinWidth"/>. A column declared
        /// narrower than this can go back to its declared width.
        /// </summary>
        public int? ColumnMinWidth { get; set; } = 200;

        /// <summary>The widest a column can be resized to, unless it has a <see cref="GridColumn{TItem}.MaxWidth"/> (ADR-0021).</summary>
        public int? ColumnMaxWidth { get; set; }

        /// <summary>
        /// Enables content-based widths on responsive viewports and caps each unpinned column at the specified number of pixels.
        /// The grid keeps its normal flexible layout at wider viewport sizes.
        /// </summary>
        public int? ResponsiveContentColumnMaxWidth { get; set; }

        /// <summary>Single or multiple selection.</summary>
        public RowSelectionType RowSelectionType { get; set; } = RowSelectionType.Single;

        /// <summary>A click marks the row instead of selecting it.</summary>
        public bool SuppressRowClickSelection { get; set; } = true;

        /// <summary>Clicks add rows to the selection.</summary>
        public bool RowMultiSelectWithClick { get; set; } = false;

        /// <summary>A second click does not deselect.</summary>
        public bool SuppressRowDeselection { get; set; } = false;

        /// <summary>Groups start expanded.</summary>
        public bool GroupDefaultExpanded { get; set; } = true;

        /// <summary>Hides the filter row.</summary>
        public bool SuppressFilterRow { get; set; } = true;

        /// <summary>Shows a selection checkbox column.</summary>
        public bool CheckboxSelectionColumn { get; set; }

        internal bool CheckboxSelectionPinned { get; set; }

        /// <summary>
        /// Rows without a value in the sorted column come last in ascending order too (ADR-0022). Without it they come first when
        /// ascending and last when descending, which is what Dnet.Blazor 6.2.1 does: it declares this option as true and does not
        /// use it, so the default here is false.
        /// </summary>
        public bool NullValueSortedToEnd { get; set; }

        /// <summary>
        /// Boolean values show the control texts <c>Grid.True</c> and <c>Grid.False</c> in the cells, and a boolean column's filter
        /// field takes those words (ADR-0022). Without it the cells show <c>True</c> and <c>False</c>, as in Dnet.Blazor.
        /// </summary>
        public bool LocalizeBooleans { get; set; }

        /// <summary>The scrollbar's size, used for the body's height without a paginator.</summary>
        public int ScrollWidth { get; set; } = 6;

        /// <summary>Alternate rows carry <c>blg-row-even</c>/<c>blg-row-odd</c>.</summary>
        public bool RowAlternateColorSchema { get; set; } = false;

        /// <summary>Only the rows in view are rendered.</summary>
        public bool UseVirtualization { get; set; } = true;

        /// <summary>Accessible name exposed by the semantic centre grid.</summary>
        public string AriaLabel { get => ariaLabel ?? DnetLocalizer.SpanishFallback["Grid.Label"]; set => ariaLabel = value; }

        internal string? AriaLabelOverride => ariaLabel;

        /// <summary>
        /// The pause after typing in a column's filter field before the filter runs, in milliseconds; zero filters at once
        /// (ADR-0022).
        /// </summary>
        public int FilterDebounceMilliseconds { get; set; } = 250;

        /// <summary>
        /// Shown while the grid's <c>Loading</c> is set, in place of the loading text (ADR-0020). Dnet.Blazor 6.2.1 has the option
        /// and does not render it.
        /// </summary>
        public Slot? LoadingTemplate { get; set; }

        /// <summary>Shown when the grid has no data.</summary>
        public Slot? EmptyTemplate { get; set; }

        /// <summary>Shown when filters leave no row.</summary>
        public Slot? NoResultsTemplate { get; set; }

        /// <summary>Shown when an items request fails.</summary>
        public Slot<Exception>? ErrorTemplate { get; set; }

        /// <summary>
        /// Number of extra items to render before and after the viewport to reduce blank areas when scrolling fast. The default
        /// follows Blazor's Virtualize component starting with .NET 11.
        /// </summary>
        public int OverscanCount { get; set; } = 15;

        /// <summary>
        /// Provides a unique stable identity for a data row. Configure this when data is refreshed, sorted remotely, or selection
        /// must survive a rebuild. Null or duplicated values fall back to the internal row ID.
        /// </summary>
        public Func<TItem, object?>? RowKeySelector { get; set; }

        /// <summary>Rows for which this returns true cannot be selected or clicked.</summary>
        public Func<TItem, bool>? DisableRow { get; set; }

        /// <summary>The grouping header shows the expand and collapse button.</summary>
        public bool ShowExpandCollapseButtons { get; set; } = true;

        /// <summary>
        /// Shows a button in the grid's top-right corner that makes the grid fill the window, and brings it back on a second press
        /// or with Escape. Off by default. An ancestor with a <c>transform</c>, <c>filter</c>, <c>backdrop-filter</c> or
        /// <c>contain</c> confines the maximized grid to that ancestor.
        /// </summary>
        public bool EnableMaximize { get; set; }

        /// <summary>
        /// Shows the totals row, fixed below the rows. Null (the default) shows it when a visible column has an
        /// <see cref="GridColumn{TItem}.Aggregate"/> or an <see cref="GridColumn{TItem}.AggregateFn"/>, or the grid is given
        /// <c>Totals</c>. Not in Dnet.Blazor (ADR-0020).
        /// </summary>
        public bool? ShowTotalsRow { get; set; }

        /// <summary>Group rows show the aggregates of their rows under each column. On by default.</summary>
        public bool ShowGroupAggregates { get; set; } = true;

        /// <summary>The rows the totals row aggregates.</summary>
        public GridTotalsScope TotalsScope { get; set; } = GridTotalsScope.Filtered;

        /// <summary>A text for the totals row, shown in its first column without an aggregate; none by default.</summary>
        public string? TotalsLabel { get; set; }

        /// <summary>The totals row's height in pixels; <see cref="RowHeight"/> by default.</summary>
        public int? TotalsRowHeight { get; set; }

        /// <summary>
        /// The content of a row's detail panel, shown under the row when it is expanded. Setting it enables row details.
        /// Not in Dnet.Blazor (ADR-0020).
        /// </summary>
        public Slot<RowNode<TItem>>? DetailTemplate { get; set; }

        /// <summary>
        /// The detail panel's height in pixels. The panel takes whole rows, so the height is rounded up to a multiple of
        /// <see cref="RowHeight"/>.
        /// </summary>
        public int DetailRowHeight { get; set; } = 140;

        /// <summary>The detail panel's height for a row, in place of <see cref="DetailRowHeight"/>.</summary>
        public Func<TItem, int>? DetailRowHeightFn { get; set; }

        /// <summary>Expanding a row's detail collapses the others.</summary>
        public bool DetailExpandSingle { get; set; }

        /// <summary>The rows that can be expanded; every data row by default.</summary>
        public Func<TItem, bool>? CanExpandRow { get; set; }

        /// <summary>
        /// Hides the expand button the grid puts in each row's first cell; the app then toggles the panels with the grid's
        /// <c>ToggleRowDetailAsync</c>.
        /// </summary>
        public bool SuppressDetailToggle { get; set; }
    }

    /// <summary>A row of the grid: a data row or a group, with its selection, click and hover state. Port of Dnet.Blazor's <c>RowNode&lt;TItem&gt;</c>.</summary>
    public class RowNode<TItem>
    {
        private Action? focus;
        private bool selected;
        private bool clicked;
        private bool hovered;
        private RowNodeDetails? details;

        // The state only groups, spans and the app set lives in one object, made when one of its values is first set: most rows are
        // leaves without it, and a node without it is a third of the size. A million rows' nodes are built on every update and
        // sort reset, and the collector walks them.
        private sealed class RowNodeDetails
        {
            public string? GroupValue;
            public object? RowDataValue;
            public List<TItem>? GroupData;
            public List<TItem>? AggregatedData;
            public RowNode<TItem>? Parent;
            public int? Level;
            public int? UiLevel;
            public int? RowGroupIndex;
            public bool LeafGroup;
            public bool FirstChild;
            public bool LastChild;
            public int? ChildIndex;
            public List<GridColumn<TItem>>? RowGroupColumn;
            public GridColumn<TItem>? RowGridColumn;
            public string? KeyRowGroupColumn;
            public List<RowNode<TItem>>? ChildrenAfterGroup;
            public List<RowNode<TItem>>? ChildrenAfterFilter;
            public List<RowNode<TItem>>? ChildrenAfterSort;
            public Dictionary<GridColumn<TItem>, bool>? RowSpanSkippedCells;
            public Dictionary<GridColumn<TItem>, uint>? RowSpanTargetCells;
            public int? AllChildrenCount;
            public int RowHeight;
            public Dictionary<GridColumn<TItem>, uint>? FirstSpanRow;
            public Dictionary<GridColumn<TItem>, object>? FirstSpanRowData;
            public RowNode<TItem>? DetailOf;
            public int DetailSlot;
            public int DetailSlots;
        }

        private RowNodeDetails Details => details ??= new RowNodeDetails();

        /// <summary>The row's id.</summary>
        public long RowNodeId { get; set; }

        /// <summary>
        /// Stable consumer-facing identity for data rows, preserved across rebuilds when a unique
        /// <see cref="GridOptions{TItem}.RowKeySelector"/> is supplied.
        /// </summary>
        public object? StableKey { get; set; }

        private object? renderKey;

        // The key the grid's cells are identified by: a data row's stable key, or its id for a row without one (the cells of the
        // row at the same id are kept across rebuilds), else the node itself. Made when a cell first needs it, so the rows that
        // are never mounted allocate none.
        internal object RenderKey
        {
            get => renderKey ??= !BuiltByGrid || IsGroup ? new object()
                : StableKey is not null ? new StableRowRenderKey(StableKey) : new InternalRowRenderKey(RowNodeId);
            set => renderKey = value;
        }

        // A data row the grid built from its data.
        internal bool BuiltByGrid { get; set; }

        // Temporary mark used while merging a small batch of changed rows into an already-sorted tree.
        internal bool IsSortDirty { get; set; }

        // Position in the flat source data list when built; strictly increasing in unsorted views.
        internal int SourceIndex { get; set; }

        /// <summary>Passes the simple filters.</summary>
        public bool Show { get; set; }

        /// <summary>Passes the advanced filters.</summary>
        public bool AdvShow { get; set; }

        /// <summary>A group's value.</summary>
        public string? GroupValue
        {
            get => details?.GroupValue;
            set { if (value is not null || details is not null) Details.GroupValue = value; }
        }

        /// <summary>The row's data.</summary>
        public TItem? RowData { get; set; }

        /// <summary>Kept for compatibility.</summary>
        public object? RowDataValue
        {
            get => details?.RowDataValue;
            set { if (value is not null || details is not null) Details.RowDataValue = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public List<TItem>? GroupData
        {
            get => details?.GroupData;
            set { if (value is not null || details is not null) Details.GroupData = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public List<TItem>? AggregatedData
        {
            get => details?.AggregatedData;
            set { if (value is not null || details is not null) Details.AggregatedData = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public RowNode<TItem>? Parent
        {
            get => details?.Parent;
            set { if (value is not null || details is not null) Details.Parent = value; }
        }

        /// <summary>The depth in the tree.</summary>
        public int? Level
        {
            get => details?.Level;
            set { if (value is not null || details is not null) Details.Level = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public int? UiLevel
        {
            get => details?.UiLevel;
            set { if (value is not null || details is not null) Details.UiLevel = value; }
        }

        /// <summary>A group row.</summary>
        public bool IsGroup { get; set; }

        /// <summary>Kept for compatibility.</summary>
        public int? RowGroupIndex
        {
            get => details?.RowGroupIndex;
            set { if (value is not null || details is not null) Details.RowGroupIndex = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public bool LeafGroup
        {
            get => details is not null && details.LeafGroup;
            set { if (value || details is not null) Details.LeafGroup = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public bool FirstChild
        {
            get => details is not null && details.FirstChild;
            set { if (value || details is not null) Details.FirstChild = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public bool LastChild
        {
            get => details is not null && details.LastChild;
            set { if (value || details is not null) Details.LastChild = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public int? ChildIndex
        {
            get => details?.ChildIndex;
            set { if (value is not null || details is not null) Details.ChildIndex = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public List<GridColumn<TItem>>? RowGroupColumn
        {
            get => details?.RowGroupColumn;
            set { if (value is not null || details is not null) Details.RowGroupColumn = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public GridColumn<TItem>? RowGridColumn
        {
            get => details?.RowGridColumn;
            set { if (value is not null || details is not null) Details.RowGridColumn = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public string? KeyRowGroupColumn
        {
            get => details?.KeyRowGroupColumn;
            set { if (value is not null || details is not null) Details.KeyRowGroupColumn = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public List<RowNode<TItem>>? ChildrenAfterGroup
        {
            get => details?.ChildrenAfterGroup;
            set { if (value is not null || details is not null) Details.ChildrenAfterGroup = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public List<RowNode<TItem>>? ChildrenAfterFilter
        {
            get => details?.ChildrenAfterFilter;
            set { if (value is not null || details is not null) Details.ChildrenAfterFilter = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public List<RowNode<TItem>>? ChildrenAfterSort
        {
            get => details?.ChildrenAfterSort;
            set { if (value is not null || details is not null) Details.ChildrenAfterSort = value; }
        }

        /// <summary>Cells covered by a cell of an earlier row.</summary>
        public Dictionary<GridColumn<TItem>, bool>? RowSpanSkippedCells
        {
            get => details?.RowSpanSkippedCells;
            set { if (value is not null || details is not null) Details.RowSpanSkippedCells = value; }
        }

        /// <summary>Cells that span later rows, with their span.</summary>
        public Dictionary<GridColumn<TItem>, uint>? RowSpanTargetCells
        {
            get => details?.RowSpanTargetCells;
            set { if (value is not null || details is not null) Details.RowSpanTargetCells = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public int? AllChildrenCount
        {
            get => details?.AllChildrenCount;
            set { if (value is not null || details is not null) Details.AllChildrenCount = value; }
        }

        /// <summary>A group shows its children.</summary>
        public bool Expanded { get; set; }

        /// <summary>Kept for compatibility.</summary>
        public int RowHeight
        {
            get => details?.RowHeight ?? 0;
            set { if (value != 0 || details is not null) Details.RowHeight = value; }
        }

        /// <summary>The row can be selected and clicked.</summary>
        public bool Selectable { get; set; } = true;

        /// <summary>The first row of the rendered window.</summary>
        public bool First { get; set; }

        /// <summary>For the first row of a window, the remaining span of cells that start in an earlier row.</summary>
        public Dictionary<GridColumn<TItem>, uint>? FirstSpanRow
        {
            get => details?.FirstSpanRow;
            set { if (value is not null || details is not null) Details.FirstSpanRow = value; }
        }

        /// <summary>Kept for compatibility.</summary>
        public Dictionary<GridColumn<TItem>, object>? FirstSpanRowData
        {
            get => details?.FirstSpanRowData;
            set { if (value is not null || details is not null) Details.FirstSpanRowData = value; }
        }

        /// <summary>
        /// The row whose expanded detail panel this row holds space for (ADR-0020); null for data rows and groups. A panel takes
        /// one such row for each row height it covers.
        /// </summary>
        public RowNode<TItem>? DetailOf
        {
            get => details?.DetailOf;
            internal set { if (value is not null || details is not null) Details.DetailOf = value; }
        }

        /// <summary>The row holds space for a detail panel: it has no data and cannot be selected.</summary>
        public bool IsDetail => details?.DetailOf is not null;

        // The position of this row among the rows its panel takes, and how many there are.
        internal int DetailSlot
        {
            get => details?.DetailSlot ?? 0;
            set { if (value != 0 || details is not null) Details.DetailSlot = value; }
        }

        internal int DetailSlots
        {
            get => details?.DetailSlots ?? 0;
            set { if (value != 0 || details is not null) Details.DetailSlots = value; }
        }

        /// <summary>Whether the row is currently rendered and has a focusable grid cell.</summary>
        public bool HasFocusElement { get; private set; }

        /// <summary>
        /// Moves focus to the row's rendered grid cell. Callers must provide a fallback when the row may no longer be rendered, such
        /// as after virtual scrolling, filtering, or deletion.
        /// </summary>
        public ValueTask FocusAsync()
        {
            focus?.Invoke();
            return default;
        }

        // A refreshed data set with the same stable key keeps this node: it is reset as the new node the grid would build, with
        // its id and data, so the cells mounted for it stay.
        internal void ResetForReuse(long rowNodeId, TItem data)
        {
            RowNodeId = rowNodeId;
            RowData = data;
            Show = true;
            AdvShow = true;
            Expanded = true;
            Selectable = true;
            IsGroup = false;
            First = false;
            selected = false;
            clicked = false;
            hovered = false;
            details = null;
        }

        // The grid's cells have no row element: the zone that renders a data cell of this row hands over how to focus its last
        // rendered data cell, the element Dnet.Blazor's @ref keeps.
        internal void SetFocusTarget(Action target)
        {
            focus = target;
            HasFocusElement = true;
        }

        /// <summary>The row is selected.</summary>
        public bool IsSelected() => selected;

        /// <summary>Selects or deselects the row; false when it is not selectable or already in that state.</summary>
        public bool SelectThisNode(bool newValue)
        {
            if (!Selectable || selected == newValue) return false;
            selected = newValue;
            return true;
        }

        /// <summary>The row is marked by a click.</summary>
        public bool IsClicked() => clicked;

        /// <summary>Marks or unmarks the row; false when it is not selectable or already in that state.</summary>
        public bool ClickThisNode(bool newValue)
        {
            if (!Selectable || clicked == newValue) return false;
            clicked = newValue;
            return true;
        }

        /// <summary>The row is hovered.</summary>
        public bool IsHovered() => hovered;

        /// <summary>Sets the hover state; false when it is already in that state.</summary>
        public bool HoverThisNode(bool newValue)
        {
            if (hovered == newValue) return false;
            hovered = newValue;
            return true;
        }
    }

    internal readonly record struct InternalRowRenderKey(long Value);

    internal readonly record struct StableRowRenderKey(object Value);

    /// <summary>A node of the grid's row tree: a row, its children, and for a group the column and value it groups by.</summary>
    public class TreeRowNode<TItem>
    {
        /// <summary>The row.</summary>
        public RowNode<TItem>? Data { get; set; }

        /// <summary>The child nodes.</summary>
        public List<TreeRowNode<TItem>>? Children { get; set; }

        /// <summary>The column a group groups by.</summary>
        public string? ColumnName { get; set; }

        /// <summary>A group's value.</summary>
        public string? Value { get; set; }
    }
}
