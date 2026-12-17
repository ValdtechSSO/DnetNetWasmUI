# Dnet.NetWasm.Components.Grid

Assembly `Dnet.NetWasm`. [Index](../README.md)

## BlgAdvancedFilterPanel

```csharp
public sealed class BlgAdvancedFilterPanel : Component
```

The advanced filter of a column: an operator and a value, and optionally a second condition joined with And/Or. Filter is enabled while the filter is complete. Port of Dnet.Blazor's `BlgAdvancedFilterPanel`.

- `public BlgAdvancedFilterPanel()`
- `public string DateFormat { get; set; }`: The format used to display date values.
- `public AdvancedFilterModel FilterData { get; set; }`: The column's filter, edited in place.
- `public OverlayReference Reference { get; set; }`: The overlay that shows the panel (Dnet.Blazor's cascading `OverlayReferenceId`).

## BlgAdvancedFilterToggle

```csharp
public sealed class BlgAdvancedFilterToggle : Component
```

A column header's advanced filter button: it opens a `BlgAdvancedFilterPanel` beside it and applies or resets the column's filter when the panel closes. Port of Dnet.Blazor's `BlgAdvancedFilterToggle`.

- `public BlgAdvancedFilterToggle()`
- `public string DateFormat { get; set; }`: The format used to display date values.
- `public FilterOperator DefaultAdvancedFilterOperator { get; set; }`: The operator a reset gives back to a text column.
- `public AdvancedFilterModel FilterData { get; set; }`: The column's filter, edited in place.
- `public Prop<bool> IsFiltered { get; set; }`: The column is filtered (the button shows the filtered image).
- `public Action<bool> OnFilter { get; set; }`: Raised with true when the filter is applied, false when it is reset.

## BlgBody<TItem>

```csharp
public sealed class BlgBody<TItem> : Component
```

One zone of a `BlgGrid` (pinned left, centre, pinned right): the zone's CSS grid and its cells, and the selection they make (single, multiple, or a group with its children). Port of Dnet.Blazor's `BlgBody<TItem>` and `BlgRow<TItem>`.

- `public BlgBody()`
- `public Prop<bool> CheckboxSelectionPinned { get; set; }`: The selection checkbox is in this zone.
- `public BlGridMessageEmitter ComponentName { get; set; }`: The zone.
- `public GridApi<TItem> GridApi { get; set; }`: The grid's API.
- `public Prop<List<GridColumn<TItem>>> GridColumns { get; set; }`: The zone's columns.
- `public GridOptions<TItem> GridOptions { get; set; }`: The grid's options.
- `public GridColumn<TItem> GroupGridColumn { get; set; }`: The grouping column.
- `public Prop<bool> HasGrouping { get; set; }`: The grid is grouped.
- `public Action<CellClikedEventData> OnCellClicked { get; set; }`: Raised with the clicked cell.
- `public Action<long> OnChangeExpanded { get; set; }`: Raised with a group's id when its toggle is used.
- `public Action<long> OnMouseOver { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not raise it).
- `public Action<long> OnRowClicked { get; set; }`: Raised with the clicked row's id.
- `public Action<long> OnRowDoubleClicked { get; set; }`: Raised with the double-clicked row's id.
- `public Action<List<long>> OnSelectionChanged { get; set; }`: Raised with the selected rows' ids after a selection change.
- `public Pinned Pinned { get; set; }`: The zone.
- `public int RowId { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Prop<int> RowIndexOffset { get; set; }`: Rows before the first rendered one (virtualization), added to each row's position.
- `public Prop<List<RowNode<TItem>>> RowNodes { get; set; }`: The rows to render.
- `public void ActiveRender()`: Re-renders the cells (Dnet.Blazor's `ActiveRender`); the port's cells follow the grid without it.
- `public void CellClicked(CellClikedEventData cellClikedEventData)`: Forwards a cell click.
- `public void ChangeExpanded(long id)`: Forwards a group's toggle.
- `public void SelectallNotify(bool isSelected)`: Selects or clears every rendered row (the header checkbox); disabled rows stay unselected.

## BlgGrid<TItem>

```csharp
public sealed class BlgGrid<TItem> : Component
```

A data grid with pinned columns, sorting, simple and advanced filters, grouping, single and multiple selection, cell templates and spans, pagination, virtualization and maximization. Port of Dnet.Blazor's `BlgGrid<TItem>`.

- `public BlgGrid()`
- `public bool DefaultMaximized { get; set; }`: The maximized state the grid starts with when it has no `BlgGrid.Maximized` signal.
- `public Prop<List<GridColumn<TItem>>> GridColumns { get; set; }`: The columns. Another list re-applies them.
- `public Prop<IEnumerable<TItem>> GridData { get; set; }`: The rows' data. Another collection rebuilds the rows.
- `public Prop<GridOptions<TItem>> GridOptions { get; set; }`: The options. Another instance re-applies the columns.
- `public Prop<GridColumn<TItem>> GroupGridColumn { get; set; }`: The grouping column (its width and flex).
- `public bool HasGrouping { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public bool IsMaximized { get; }`: Whether the grid fills the window (`GridOptions.EnableMaximize`).
- `public bool ItemsCount { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Prop<bool> Loading { get; set; }`: The app is loading the grid's data: the grid shows the loading status (`GridOptions.LoadingTemplate`, or the loading text) over its rows, marks itself busy and disables the paginator. Not in Dnet.Blazor (ADR-0020).
- `public Signal<bool> Maximized { get; set; }`: The maximized state, two-way: the grid writes it when the user maximizes or restores it (the button, Escape), and follows it when the app writes it. It shows with `GridOptions.EnableMaximize`. Not in Dnet.Blazor (ADR-0023).
- `public Action<bool> MaximizedChanged { get; set; }`: Raised with the new state once per change the user makes (the button, Escape); never for the app's own.
- `public Action<SearchModel> OnAdvancedFilterChanged { get; set; }`: Raised with the search model after the advanced filters run.
- `public Action<CellClikedData<TItem>> OnCellClicked { get; set; }`: Raised with the clicked cell.
- `public Action<ColumnResizedData<TItem>> OnColumnResized { get; set; }`: Raised once when the user has given a column another width: when the pointer that dragged its handle is released, and for each arrow key on the handle. Not in Dnet.Blazor (ADR-0021).
- `public Action<SearchModel> OnFilterChanged { get; set; }`: Raised with the search model after the simple filters run.
- `public Action<GroupModel> OnGroupingChanged { get; set; }`: Raised when a column is grouped or ungrouped (server-side grouping).
- `public Action<SearchModel> OnPaginationChanged { get; set; }`: Raised with the search model when the page changes (server-side pagination).
- `public Action<RowNode<TItem>> OnRowClicked { get; set; }`: Raised with the clicked row.
- `public Action<RowDetailToggledData<TItem>> OnRowDetailToggled { get; set; }`: Raised when the user or the app expands or collapses a row's detail panel. The rows that `GridOptions.DetailExpandSingle` or `BlgGrid.CollapseAllRowDetailsAsync` collapse are not reported.
- `public Action<RowNode<TItem>> OnRowDoubleClicked { get; set; }`: Raised with the double-clicked row.
- `public Action<List<RowNode<TItem>>> OnSelectionChanged { get; set; }`: Raised with the selected rows when the selection changes.
- `public Action<SearchModel> OnSortingChanged { get; set; }`: Raised with the search model when the sort changes (server-side sorting).
- `public Prop<int> OverscanCount { get; set; }` *(obsolete)*: Compatibility alias for `GridOptions.OverscanCount`; -1 uses the options.
- `public Prop<int> PaginatorHeight { get; set; }`: The paginator's height in pixels.
- `public Prop<IReadOnlyDictionary<string, object>> Totals { get; set; }`: Totals computed by the app, by column `GridColumn.DataField`: the totals row shows them in place of the column's own aggregate. For server-side pagination and filtering, where the grid only has one page. Not in Dnet.Blazor (ADR-0020).
- `public bool CanExpandRowDetail(RowNode<TItem> rowNode)`: Whether the row can show a detail panel: the grid has a detail template and the row is a data row that `GridOptions.CanExpandRow` accepts.
- `public Task CollapseAll()`: Collapses every group.
- `public Task CollapseAllRowDetailsAsync()`: Collapses every detail panel.
- `public Task CollapseRowDetailAsync(RowNode<TItem> rowNode)`: Collapses the row's detail panel.
- `public List<AdvancedFilterModel> ConverToAdvancedFilter(List<FilterModel> filterModels)`: Converts simple filters to advanced filters, as the grid does for server-side filtering.
- `public Task DeselectAll()`: Clears the selection.
- `public Task DeselectAllFiltered()`: Clears every simple and advanced filter and rebuilds the rows.
- `public Task ExpandAll()`: Expands every group.
- `public Task ExpandCollapse(bool expanded)`: Expands or collapses every group.
- `public Task ExpandRowDetailAsync(RowNode<TItem> rowNode)`: Expands the row's detail panel; with `GridOptions.DetailExpandSingle`, collapses the others.
- `public GridDiagnostics GetDiagnostics()`: Lightweight counters for tests or a diagnostic host.
- `public SearchModel GetSearchModel()`: The grid's current search model: the page, the filters, the sort and the grouped columns (`SearchModel.GroupByColumns`), as the server-side events receive it (ADR-0023).
- `public List<RowNode<TItem>> GetSelectedNodes()`: The selected rows currently visible in the grid.
- `public List<RowNode<TItem>> GetSelectedNodes(bool visibleOnly)`: The selected rows; with `visibleOnly` false, also those filtered out or collapsed.
- `public Task GoToPageAsync(int page)`: Shows a page of the grid, as the paginator does. Not in Dnet.Blazor (ADR-0020).
- `public bool IsRowDetailExpanded(RowNode<TItem> rowNode)`: Whether the row's detail panel is expanded.
- `public void MouseLeave()`: Kept for compatibility. Dnet.Blazor ends a column resize when the pointer leaves the grid; here the resize handle keeps the pointer until it is released (BlgGrid.Resize.cs), so there is nothing to end.
- `public Task RefreshColumnsAsync()`: Re-applies the column definitions after an in-place change.
- `public Task RefreshDataAsync()`: Rebuilds the row tree after an in-place change of `BlgGrid.GridData`; prefer a new collection.
- `public Task RefreshLayoutAsync()`: Applies a changed layout, including pinned state and row height.
- `public void RestoreFromMaximized()`: Brings a maximized grid back from code; `BlgGrid.MaximizedChanged` is not raised.
- `public Task SelectAll()`: Selects every row except the ones `GridOptions.DisableRow` disables, as the header checkbox does.
- `public Task SetColumnDefsAsync(List<GridColumn<TItem>> columns)`: Replaces the columns.
- `public void SetMaximized(bool value)`: Maximizes the grid or brings it back from code; `BlgGrid.MaximizedChanged` is not raised (ADR-0023).
- `public Task SetPageSizeAsync(int pageSize)`: Changes the rows per page and goes back to the first page, as the paginator's page-size buttons do (`GridOptions.PaginationPageSizeOptions`). The size stays until the grid is given other options. With server-side pagination the grid raises `BlgGrid.OnPaginationChanged`. Not in Dnet.Blazor (ADR-0020).
- `public Task SetRowDataAsync(List<TItem> data, int? totalItems = null, int? currentPage = null)`: Replaces the rows' data (server-side operations), with the total and the current page for server-side pagination.
- `public Task ToggleRowDetailAsync(RowNode<TItem> rowNode)`: Expands the row's detail panel, or collapses it when it is expanded.
- `public Task UpdateRowsByKeyAsync(IReadOnlyList<TItem> replacements)`: Replaces existing rows by their unique, non-null RowKeySelector keys. Pass new row values. A List data source is updated in place. Other enumerable sources are materialized for the update. An unknown or repeated key rejects the complete batch.

## BlgHeader<TItem>

```csharp
public sealed class BlgHeader<TItem> : Component
```

The header cells of one zone of a `BlgGrid`: the select-all checkbox, the grouping cell, a cell per column with sort, advanced filter, group and resize controls, and the filter row. Port of Dnet.Blazor's `BlgHeader<TItem>`.

- `public BlgHeader()`
- `public bool AllNodesSelected { get; set; }`: The select-all checkbox's state.
- `public Prop<bool> CheckboxSelectionPinned { get; set; }`: The select-all checkbox is in this zone.
- `public Prop<List<GridColumn<TItem>>> GridColumns { get; set; }`: The zone's columns.
- `public GridOptions<TItem> GridOptions { get; set; }`: The grid's options.
- `public List<string> GroupByColumns { get; set; }`: The grouped columns' data fields.
- `public GridColumn<TItem> GroupGridColumn { get; set; }`: The grouping column.
- `public Prop<bool> HasGrouping { get; set; }`: The grid is grouped.
- `public string HeaderContainerId { get; set; }`: Identifies this grid's centre header when measuring its complete width.
- `public Prop<bool> IsExpanded { get; set; }`: The groups are expanded.
- `public Action<string> OnAddGroup { get; set; }`: Raised with a column's data field when it is grouped.
- `public Action OnAdvancedFilter { get; set; }`: Raised when an advanced filter is applied or reset.
- `public Action<bool> OnChangeSelectAllNodes { get; set; }`: Raised with the select-all checkbox's new state.
- `public Action<string> OnDeleteGroup { get; set; }`: Raised with a column's data field when it is ungrouped.
- `public Action<bool> OnExpandCollapse { get; set; }`: Raised with the groups' new expanded state.
- `public Action OnFilter { get; set; }`: Raised when a simple filter changes.
- `public Action<int> OnHeaderWithChange { get; set; }`: Raised with the centre header's complete width (raised by the grid in the port).
- `public Action<Tuple<string, int>> OnMouseDown { get; set; }`: Raised with a column's data field and the pointer's x when a resize handle is pressed (mouse, pen or touch). The grid does not listen to it: its behaviour element follows the handle (ADR-0021).
- `public Action<string> OnSort { get; set; }`: Raised with a column's data field when its sort is used.
- `public Pinned Pinned { get; set; }`: The zone.
- `public string SortIconClassValue { get; set; }`: Kept for compatibility.
- `public void ActiveRender()`: Re-renders the header (Dnet.Blazor's `ActiveRender`).
