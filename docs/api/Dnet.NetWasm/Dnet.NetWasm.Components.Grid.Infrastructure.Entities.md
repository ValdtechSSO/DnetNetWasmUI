# Dnet.NetWasm.Components.Grid.Infrastructure.Entities

Assembly `Dnet.NetWasm`. [Index](../README.md)

## BaseColDefParams<TItem>

```csharp
public class BaseColDefParams<TItem>
```

What a column function receives: the row, the column, the row's data and the grid API.

- `public BaseColDefParams()`
- `public GridApi<TItem> GridApi { get; set; }`: The grid API.
- `public GridColumn<TItem> GridColumn { get; set; }`: The column.
- `public TItem RowData { get; set; }`: The row's data.
- `public RowNode<TItem> RowNode { get; set; }`: The row.

## CellClikedData<TItem>

```csharp
public class CellClikedData<TItem>
```

The clicked cell, as the grid raises it.

- `public CellClikedData()`
- `public AdvancedFilterModel AdvancedFilterModel { get; set; }`: The column's advanced filter.
- `public int ColumnId { get; set; }`: The column's id.
- `public int ColumnOrder { get; set; }`: The column's order.
- `public string DataField { get; set; }`: The column's data field.
- `public string HeaderName { get; set; }`: The column's header.
- `public RowNode<TItem> RowNode { get; set; }`: The row.

## CellClikedEventData

```csharp
public class CellClikedEventData
```

The cell a body reports as clicked (row and column ids).

- `public CellClikedEventData()`
- `public int CellId { get; set; }`: The column's id.
- `public long RowNodeId { get; set; }`: The row's id.

## CellParams<TItem>

```csharp
public class CellParams<TItem> : BaseColDefParams<TItem>
```

What a cell function receives.

- `public CellParams()`

## ColParams<TItem>

```csharp
public class ColParams<TItem> : BaseColDefParams<TItem>
```

What a column-level function receives.

- `public ColParams()`

## ColumnResizedData<TItem>

```csharp
public class ColumnResizedData<TItem>
```

The user gave a column another width. Not in Dnet.Blazor (ADR-0021).

- `public ColumnResizedData()`
- `public GridColumn<TItem> Column { get; set; }`: The column.
- `public string DataField { get; set; }`: The column's data field.
- `public int Width { get; set; }`: The column's new width in pixels.

## GridColumn<TItem>

```csharp
public class GridColumn<TItem>
```

A column of a `BlgGrid`: its data, header, size, behaviour and templates. Port of Dnet.Blazor's `GridColumn<TItem>`.

- `public GridColumn()`: A new column.
- `public GridColumn(GridColumn<TItem> gridColumn)`: A copy of `gridColumn`, as Dnet.Blazor copies it (not every property).
- `public AdvancedFilterModel AdvancedFilterModel { get; set; }`: The advanced filter.
- `public GridAggregate Aggregate { get; set; }`: The aggregate shown for this column in the totals row and in group rows. It reads the rows' values with `GridColumn.CellDataFn` and counts the rows that pass the filters. Not in Dnet.Blazor (ADR-0020).
- `public Func<IReadOnlyList<TItem>, object> AggregateFn { get; set; }`: A custom aggregate over the rows' data; it takes precedence over `GridColumn.Aggregate`.
- `public Func<object, IReadOnlyList<TItem>, string> AggregateFormatFn { get; set; }`: Formats the aggregated value from the value and the aggregated rows; the grid's format by default.
- `public string AggregateLabel { get; set; }`: A short text shown before the aggregated value, such as `Σ`; none by default.
- `public string AlingContent { get; set; }`: The cells' `justify-content` (see `AlingContent`).
- `public Func<TItem, bool?> BooleanDataFn { get; set; }`: The row's value as a boolean: see `GridColumn.IntegerDataFn`. Not in Dnet.Blazor (ADR-0031).
- `public int CanGrow { get; set; }`: 1 when the column takes free space (`minmax(width, 1fr)`).
- `public int CanShrink { get; set; }`: The flex shrink of the grouping column.
- `public Func<CellParams<TItem>, string> CellClassFn { get; set; }`: Extra classes per cell.
- `public Func<CellParams<TItem>, object> CellDataFn { get; set; }`: The cell's value.
- `public CellDataType CellDataType { get; set; }`: The data type, which selects sorting, filtering and formatting.
- `public Func<CellParams<TItem>, string> CellStyleFn { get; set; }`: Extra inline style per cell.
- `public Func<CellParams<TItem>, Component> CellTemplate { get; set; }`: Builds the cell's component (Dnet.Blazor creates a component `Type` with a `CellParams` parameter).
- `public Func<CellParams<TItem>, Content> CellTemplateFn { get; set; }`: The cell's content (Dnet.Blazor's `RenderFragment`), used when `GridColumn.CellTemplate` is null.
- `public Func<CellParams<TItem>, bool> CheckboxSelectionFn { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public int ColumnId { get; set; }`: The column's id.
- `public int ColumnOrder { get; set; }`: The column's position.
- `public Func<CellParams<TItem>, uint> ColumnSpanFn { get; set; }`: How many columns a cell spans.
- `public string DataField { get; set; }`: The column's key, used by filtering, sorting and grouping.
- `public Func<TItem, DateTime?> DateDataFn { get; set; }`: The row's value as a date: see `GridColumn.IntegerDataFn`. The column sorts by the date itself, to the tick and in every culture. Not in Dnet.Blazor (ADR-0031).
- `public string DateFormat { get; set; }`: The format of dates.
- `public Func<TItem, double?> DecimalDataFn { get; set; }`: The row's value as a `Double`, for a column of decimal numbers: see `GridColumn.IntegerDataFn`. The column sorts by the number itself; a value that is not a number sorts as a row without a value. Not in Dnet.Blazor (ADR-0031).
- `public bool Editable { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public bool EnableAdvancedFilter { get; set; }`: Shows the advanced filter button.
- `public bool EnableSimpleFilter { get; set; }`: Shows a filter field in the filter row.
- `public string Filter { get; set; }`: The simple filter's text.
- `public Func<TItem, decimal?> GroupSum { get; set; }`: Optional decimal contribution to this column's client-side group total. Sums include all descendant rows regardless of expansion or filtering. A null contribution counts as zero.
- `public bool HeaderCheckboxSelectionFilteredOnly { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public List<string> HeaderClass { get; set; }`: Header classes.
- `public string HeaderName { get; set; }`: The header's text.
- `public int? Height { get; set; }`: The height.
- `public bool Hide { get; set; }`: Hides the column.
- `public Func<TItem, long?> IntegerDataFn { get; set; }`: The row's value as an integer, for a column of whole numbers. With it the column sorts, groups and aggregates by this number, read without the `object` that `GridColumn.CellDataFn` makes for each row; `GridColumn.CellDataFn` stays what the cells show and the filters read. A row without a value returns null. Set one typed function per column; it may be called more than once for a row. Not in Dnet.Blazor (ADR-0031).
- `public bool IsDecimalCellDataType { get; set; }`: Numbers sort as decimals instead of integers.
- `public int? MaxWidth { get; set; }`: The widest the user can make the column, in place of `GridOptions.ColumnMaxWidth`.
- `public int? MinWidth { get; set; }`: The narrowest the user can make the column, in place of `GridOptions.ColumnMinWidth`.
- `public Pinned Pinned { get; set; }`: Where the column is pinned.
- `public bool Resizable { get; set; }`: The user can resize the column, whatever its zone. As in Dnet.Blazor, a centre column that grows (`GridColumn.CanGrow`) can always be resized; this adds the pinned columns and those that do not grow (ADR-0021).
- `public bool RowGroup { get; set; }`: The grid groups by this column.
- `public int RowGroupIndex { get; set; }`: The column's place among the grouped columns, or -1.
- `public Func<CellParams<TItem>, uint> RowSpanFn { get; set; }`: How many rows a cell spans.
- `public bool ShowGroupingButtons { get; set; }`: Shows the header's group button.
- `public SortOrder SortStatus { get; set; }`: The current sort.
- `public bool Sortable { get; set; }`: The header sorts the column.
- `public Func<SummaryCellParams<TItem>, Content> SummaryCellTemplateFn { get; set; }`: The content of this column's summary cells (totals row and group rows), in place of the label and the value.
- `public int Width { get; set; }`: The width in pixels.
- `public bool WrapCellText { get; set; }`: The cells' text wraps.
- `public bool WrapHeaderText { get; set; }`: The header's text wraps.
- `public bool IsSortAscending()`: The column sorts ascending.
- `public bool IsSortDescending()`: The column sorts descending.
- `public bool IsSortNone()`: The column is not sorted.

## GridOptions<TItem>

```csharp
public class GridOptions<TItem>
```

The options of a `BlgGrid`. Port of Dnet.Blazor's `GridOptions<TItem>`.

- `public GridOptions()`
- `public string AriaLabel { get; set; }`: Accessible name exposed by the semantic centre grid.
- `public Func<TItem, bool> CanExpandRow { get; set; }`: The rows that can be expanded; every data row by default.
- `public bool CheckboxSelectionColumn { get; set; }`: Shows a selection checkbox column.
- `public int? ColumnMaxWidth { get; set; }`: The widest a column can be resized to, unless it has a `GridColumn.MaxWidth` (ADR-0021).
- `public int? ColumnMinWidth { get; set; }`: The narrowest a column can be resized to, unless it has a `GridColumn.MinWidth`. A column declared narrower than this can go back to its declared width.
- `public int? ColumnWidth { get; set; }`: The width of a column declared without one (ADR-0022). Dnet.Blazor 6.2.1 does not use it.
- `public FilterOperator DefaultAdvancedFilterOperator { get; set; }`: The first operator of a text column's advanced filter.
- `public bool DetailExpandSingle { get; set; }`: Expanding a row's detail collapses the others.
- `public int DetailRowHeight { get; set; }`: The detail panel's height in pixels. The panel takes whole rows, so the height is rounded up to a multiple of `GridOptions.RowHeight`.
- `public Func<TItem, int> DetailRowHeightFn { get; set; }`: The detail panel's height for a row, in place of `GridOptions.DetailRowHeight`.
- `public Slot<RowNode<TItem>> DetailTemplate { get; set; }`: The content of a row's detail panel, shown under the row when it is expanded. Setting it enables row details. Not in Dnet.Blazor (ADR-0020).
- `public Func<TItem, bool> DisableRow { get; set; }`: Rows for which this returns true cannot be selected or clicked.
- `public Slot EmptyTemplate { get; set; }`: Shown when the grid has no data.
- `public bool EnableAdvancedFilter { get; set; }`: The header shows advanced filters.
- `public bool EnableColResize { get; set; }`: The user can resize every column, the pinned ones and those that do not grow too (ADR-0021). Dnet.Blazor 6.2.1 does not use it: without it only the centre columns that grow, and the columns marked `GridColumn.Resizable`, have a resize handle.
- `public bool EnableFilter { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public bool EnableGrouping { get; set; }`: The header can group by columns.
- `public bool EnableMaximize { get; set; }`: Shows a button in the grid's top-right corner that makes the grid fill the window, and brings it back on a second press or with Escape. Off by default. An ancestor with a `transform`, `filter`, `backdrop-filter` or `contain` confines the maximized grid to that ancestor.
- `public bool EnableServerSideAdvancedFilter { get; set; }`: Advanced filters are done by the app (`OnAdvancedFilterChanged`).
- `public bool EnableServerSideFilter { get; set; }`: Simple filters are done by the app (as advanced filters, `OnAdvancedFilterChanged`).
- `public bool EnableServerSideGrouping { get; set; }`: Grouping is done by the app (`OnGroupingChanged`).
- `public bool EnableServerSidePagination { get; set; }`: Pagination is done by the app (`OnPaginationChanged`).
- `public bool EnableServerSideSorting { get; set; }`: Sorting is done by the app (`OnSortingChanged`).
- `public bool EnableSorting { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Slot<Exception> ErrorTemplate { get; set; }`: Shown when an items request fails.
- `public int FilterDebounceMilliseconds { get; set; }`: The pause after typing in a column's filter field before the filter runs, in milliseconds; zero filters at once (ADR-0022).
- `public string GridClass { get; set; }`: An extra class for the grid's container.
- `public bool GroupDefaultExpanded { get; set; }`: Groups start expanded.
- `public int HeaderHeight { get; set; }`: The header's height.
- `public int HeaderRowHeight { get; set; }`: The header row's height.
- `public bool IsDebugMode { get; set; }`: Shows each row's id and skips the default operations.
- `public Slot LoadingTemplate { get; set; }`: Shown while the grid's `Loading` is set, in place of the loading text (ADR-0020). Dnet.Blazor 6.2.1 has the option and does not render it.
- `public bool LocalizeBooleans { get; set; }`: Boolean values show the control texts `Grid.True` and `Grid.False` in the cells, and a boolean column's filter field takes those words (ADR-0022). Without it the cells show `True` and `False`, as in Dnet.Blazor.
- `public Slot NoResultsTemplate { get; set; }`: Shown when filters leave no row.
- `public bool NullValueSortedToEnd { get; set; }`: Rows without a value in the sorted column come last in ascending order too (ADR-0022). Without it they come first when ascending and last when descending, which is what Dnet.Blazor 6.2.1 does: it declares this option as true and does not use it, so the default here is false.
- `public int NumberOfRows { get; set; }`: The total number of rows with server-side pagination.
- `public int OverscanCount { get; set; }`: Number of extra items to render before and after the viewport to reduce blank areas when scrolling fast. The default follows Blazor's Virtualize component starting with .NET 11.
- `public bool Pagination { get; set; }`: Shows one page at a time.
- `public int PaginationPageSize { get; set; }`: Rows per page.
- `public string PaginationPageSizeLabel { get; set; }`: The accessible name of the group of page-size buttons.
- `public List<int> PaginationPageSizeOptions { get; set; }`: Page sizes the paginator offers as buttons, such as 10, 25, 50 and 100; none by default. Not in Dnet.Blazor (ADR-0020).
- `public int PaginationStartPage { get; set; }`: The first page shown.
- `public int? ResponsiveContentColumnMaxWidth { get; set; }`: Enables content-based widths on responsive viewports and caps each unpinned column at the specified number of pixels. The grid keeps its normal flexible layout at wider viewport sizes.
- `public bool RowAlternateColorSchema { get; set; }`: Alternate rows carry `blg-row-even`/`blg-row-odd`.
- `public Func<CellParams<TItem>, List<string>> RowClassFn { get; set; }`: Classes per row.
- `public List<string> RowClasses { get; set; }`: Classes for every row's cells.
- `public int RowHeight { get; set; }`: The rows' height.
- `public Func<TItem, object> RowKeySelector { get; set; }`: Provides a unique stable identity for a data row. Configure this when data is refreshed, sorted remotely, or selection must survive a rebuild. Null or duplicated values fall back to the internal row ID.
- `public bool RowMultiSelectWithClick { get; set; }`: Clicks add rows to the selection.
- `public RowSelectionType RowSelectionType { get; set; }`: Single or multiple selection.
- `public List<string> RowStyle { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Func<CellParams<TItem>, List<string>> RowStyleFn { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public int ScrollWidth { get; set; }`: The scrollbar's size, used for the body's height without a paginator.
- `public bool ShowExpandCollapseButtons { get; set; }`: The grouping header shows the expand and collapse button.
- `public bool ShowGroupAggregates { get; set; }`: Group rows show the aggregates of their rows under each column. On by default.
- `public bool? ShowTotalsRow { get; set; }`: Shows the totals row, fixed below the rows. Null (the default) shows it when a visible column has an `GridColumn.Aggregate` or an `GridColumn.AggregateFn`, or the grid is given `Totals`. Not in Dnet.Blazor (ADR-0020).
- `public bool SuppressDetailToggle { get; set; }`: Hides the expand button the grid puts in each row's first cell; the app then toggles the panels with the grid's `ToggleRowDetailAsync`.
- `public bool SuppressFilterRow { get; set; }`: Hides the filter row.
- `public bool SuppressPaginationPanel { get; set; }`: Hides the paginator.
- `public bool SuppressRowClickSelection { get; set; }`: A click marks the row instead of selecting it.
- `public bool SuppressRowDeselection { get; set; }`: A second click does not deselect.
- `public string TotalsLabel { get; set; }`: A text for the totals row, shown in its first column without an aggregate; none by default.
- `public int? TotalsRowHeight { get; set; }`: The totals row's height in pixels; `GridOptions.RowHeight` by default.
- `public GridTotalsScope TotalsScope { get; set; }`: The rows the totals row aggregates.
- `public bool UseVirtualization { get; set; }`: Only the rows in view are rendered.

## RowDetailToggledData<TItem>

```csharp
public class RowDetailToggledData<TItem>
```

A row's detail panel was expanded or collapsed. Not in Dnet.Blazor (ADR-0020).

- `public RowDetailToggledData()`
- `public bool Expanded { get; set; }`: The panel is now expanded.
- `public RowNode<TItem> RowNode { get; set; }`: The row.

## RowNode<TItem>

```csharp
public class RowNode<TItem>
```

A row of the grid: a data row or a group, with its selection, click and hover state. Port of Dnet.Blazor's `RowNode<TItem>`.

- `public RowNode()`
- `public bool AdvShow { get; set; }`: Passes the advanced filters.
- `public List<TItem> AggregatedData { get; set; }`: Kept for compatibility.
- `public int? AllChildrenCount { get; set; }`: Kept for compatibility.
- `public int? ChildIndex { get; set; }`: Kept for compatibility.
- `public List<RowNode<TItem>> ChildrenAfterFilter { get; set; }`: Kept for compatibility.
- `public List<RowNode<TItem>> ChildrenAfterGroup { get; set; }`: Kept for compatibility.
- `public List<RowNode<TItem>> ChildrenAfterSort { get; set; }`: Kept for compatibility.
- `public RowNode<TItem> DetailOf { get; }`: The row whose expanded detail panel this row holds space for (ADR-0020); null for data rows and groups. A panel takes one such row for each row height it covers.
- `public bool Expanded { get; set; }`: A group shows its children.
- `public bool First { get; set; }`: The first row of the rendered window.
- `public bool FirstChild { get; set; }`: Kept for compatibility.
- `public Dictionary<GridColumn<TItem>, uint> FirstSpanRow { get; set; }`: For the first row of a window, the remaining span of cells that start in an earlier row.
- `public Dictionary<GridColumn<TItem>, object> FirstSpanRowData { get; set; }`: Kept for compatibility.
- `public List<TItem> GroupData { get; set; }`: Kept for compatibility.
- `public string GroupValue { get; set; }`: A group's value.
- `public bool HasFocusElement { get; }`: Whether the row is currently rendered and has a focusable grid cell.
- `public bool IsDetail { get; }`: The row holds space for a detail panel: it has no data and cannot be selected.
- `public bool IsGroup { get; set; }`: A group row.
- `public string KeyRowGroupColumn { get; set; }`: Kept for compatibility.
- `public bool LastChild { get; set; }`: Kept for compatibility.
- `public bool LeafGroup { get; set; }`: Kept for compatibility.
- `public int? Level { get; set; }`: The depth in the tree.
- `public RowNode<TItem> Parent { get; set; }`: Kept for compatibility.
- `public TItem RowData { get; set; }`: The row's data.
- `public object RowDataValue { get; set; }`: Kept for compatibility.
- `public GridColumn<TItem> RowGridColumn { get; set; }`: Kept for compatibility.
- `public List<GridColumn<TItem>> RowGroupColumn { get; set; }`: Kept for compatibility.
- `public int? RowGroupIndex { get; set; }`: Kept for compatibility.
- `public int RowHeight { get; set; }`: Kept for compatibility.
- `public long RowNodeId { get; set; }`: The row's id.
- `public Dictionary<GridColumn<TItem>, bool> RowSpanSkippedCells { get; set; }`: Cells covered by a cell of an earlier row.
- `public Dictionary<GridColumn<TItem>, uint> RowSpanTargetCells { get; set; }`: Cells that span later rows, with their span.
- `public bool Selectable { get; set; }`: The row can be selected and clicked.
- `public bool Show { get; set; }`: Passes the simple filters.
- `public object StableKey { get; set; }`: Stable consumer-facing identity for data rows, preserved across rebuilds when a unique `GridOptions.RowKeySelector` is supplied.
- `public int? UiLevel { get; set; }`: Kept for compatibility.
- `public bool ClickThisNode(bool newValue)`: Marks or unmarks the row; false when it is not selectable or already in that state.
- `public ValueTask FocusAsync()`: Moves focus to the row's rendered grid cell. Callers must provide a fallback when the row may no longer be rendered, such as after virtual scrolling, filtering, or deletion.
- `public bool HoverThisNode(bool newValue)`: Sets the hover state; false when it is already in that state.
- `public bool IsClicked()`: The row is marked by a click.
- `public bool IsHovered()`: The row is hovered.
- `public bool IsSelected()`: The row is selected.
- `public bool SelectThisNode(bool newValue)`: Selects or deselects the row; false when it is not selectable or already in that state.

## RowParams<TItem>

```csharp
public class RowParams<TItem> : BaseColDefParams<TItem>
```

What a row-level function receives.

- `public RowParams()`

## SummaryCellParams<TItem>

```csharp
public class SummaryCellParams<TItem>
```

What a summary cell shows: a column's aggregate in the totals row or in a group row. Not in Dnet.Blazor (ADR-0020).

- `public SummaryCellParams()`
- `public GridColumn<TItem> GridColumn { get; set; }`: The column.
- `public bool IsGroup { get; set; }`: True in a group row, false in the totals row.
- `public string Label { get; set; }`: The column's `GridColumn.AggregateLabel`, or an empty string.
- `public IReadOnlyList<TItem> Rows { get; set; }`: The aggregated rows' data: a group's rows, or the rows of the totals row's scope.
- `public string Text { get; set; }`: The value as the grid shows it.
- `public object Value { get; set; }`: The aggregated value, or the value given in `BlgGrid.Totals`; null when no row has a value.

## TreeRowNode<TItem>

```csharp
public class TreeRowNode<TItem>
```

A node of the grid's row tree: a row, its children, and for a group the column and value it groups by.

- `public TreeRowNode()`
- `public List<TreeRowNode<TItem>> Children { get; set; }`: The child nodes.
- `public string ColumnName { get; set; }`: The column a group groups by.
- `public RowNode<TItem> Data { get; set; }`: The row.
- `public string Value { get; set; }`: A group's value.
