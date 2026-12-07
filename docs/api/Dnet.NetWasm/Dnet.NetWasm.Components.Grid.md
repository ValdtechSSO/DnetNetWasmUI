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

The rows of one zone of a `BlgGrid` and the selection they make: single, multiple, or a group with its children. Port of Dnet.Blazor's `BlgBody<TItem>`.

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
- `public void ActiveRender()`: Re-renders the rows (Dnet.Blazor's `ActiveRender`); the port's rows follow the grid without it.
- `public void CellClicked(CellClikedEventData cellClikedEventData)`: Forwards a cell click.
- `public void ChangeExpanded(long id)`: Forwards a group's toggle.
- `public void SelectallNotify(bool isSelected)`: Selects or clears every rendered row (the header checkbox); disabled rows stay unselected.

## BlgGrid<TItem>

```csharp
public sealed class BlgGrid<TItem> : Component
```

A data grid with pinned columns, sorting, simple and advanced filters, grouping, single and multiple selection, cell templates and spans, pagination, virtualization and maximization. Port of Dnet.Blazor's `BlgGrid<TItem>`.

- `public BlgGrid()`
- `public Prop<List<GridColumn<TItem>>> GridColumns { get; set; }`: The columns. Another list re-applies them.
- `public Prop<IEnumerable<TItem>> GridData { get; set; }`: The rows' data. Another collection rebuilds the rows.
- `public Prop<GridOptions<TItem>> GridOptions { get; set; }`: The options. Another instance re-applies the columns.
- `public Prop<GridColumn<TItem>> GroupGridColumn { get; set; }`: The grouping column (its width and flex).
- `public bool HasGrouping { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public bool IsMaximized { get; }`: Whether the grid fills the window (`GridOptions.EnableMaximize`).
- `public bool ItemsCount { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public Action<SearchModel> OnAdvancedFilterChanged { get; set; }`: Raised with the search model after the advanced filters run.
- `public Action<CellClikedData<TItem>> OnCellClicked { get; set; }`: Raised with the clicked cell.
- `public Action<SearchModel> OnFilterChanged { get; set; }`: Raised with the search model after the simple filters run.
- `public Action<GroupModel> OnGroupingChanged { get; set; }`: Raised when a column is grouped or ungrouped (server-side grouping).
- `public Action<SearchModel> OnPaginationChanged { get; set; }`: Raised with the search model when the page changes (server-side pagination).
- `public Action<RowNode<TItem>> OnRowClicked { get; set; }`: Raised with the clicked row.
- `public Action<RowNode<TItem>> OnRowDoubleClicked { get; set; }`: Raised with the double-clicked row.
- `public Action<List<RowNode<TItem>>> OnSelectionChanged { get; set; }`: Raised with the selected rows when the selection changes.
- `public Action<SearchModel> OnSortingChanged { get; set; }`: Raised with the search model when the sort changes (server-side sorting).
- `public Prop<int> OverscanCount { get; set; }` *(obsolete)*: Compatibility alias for `GridOptions.OverscanCount`; -1 uses the options.
- `public Prop<int> PaginatorHeight { get; set; }`: The paginator's height in pixels.
- `public Task CollapseAll()`: Collapses every group.
- `public List<AdvancedFilterModel> ConverToAdvancedFilter(List<FilterModel> filterModels)`: Converts simple filters to advanced filters, as the grid does for server-side filtering.
- `public Task DeselectAll()`: Clears the selection.
- `public Task DeselectAllFiltered()`: Clears every simple and advanced filter and rebuilds the rows.
- `public Task ExpandAll()`: Expands every group.
- `public Task ExpandCollapse(bool expanded)`: Expands or collapses every group.
- `public GridDiagnostics GetDiagnostics()`: Lightweight counters for tests or a diagnostic host.
- `public List<RowNode<TItem>> GetSelectedNodes()`: The selected rows currently visible in the grid.
- `public List<RowNode<TItem>> GetSelectedNodes(bool visibleOnly)`: The selected rows; with `visibleOnly` false, also those filtered out or collapsed.
- `public void MouseLeave()`: Ends a column resize when the pointer leaves the grid (raised by the grid's script).
- `public Task RefreshColumnsAsync()`: Re-applies the column definitions after an in-place change.
- `public Task RefreshDataAsync()`: Rebuilds the row tree after an in-place change of `BlgGrid.GridData`; prefer a new collection.
- `public Task RefreshLayoutAsync()`: Applies a changed layout, including pinned state and row height.
- `public void RestoreFromMaximized()`: Brings a maximized grid back; called by the grid's script when Escape is pressed.
- `public Task SelectAll()`: Selects every row except the ones `GridOptions.DisableRow` disables, as the header checkbox does.
- `public Task SetColumnDefsAsync(List<GridColumn<TItem>> columns)`: Replaces the columns.
- `public Task SetRowDataAsync(List<TItem> data, int? totalItems = null, int? currentPage = null)`: Replaces the rows' data (server-side operations), with the total and the current page for server-side pagination.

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
- `public Action<Tuple<string, int>> OnMouseDown { get; set; }`: Raised with a column's data field and the pointer's x when a resize starts.
- `public Action<string> OnSort { get; set; }`: Raised with a column's data field when its sort is used.
- `public Pinned Pinned { get; set; }`: The zone.
- `public string SortIconClassValue { get; set; }`: Kept for compatibility.
- `public void ActiveRender()`: Re-renders the header (Dnet.Blazor's `ActiveRender`).

## BlgRow<TItem>

```csharp
public sealed class BlgRow<TItem> : Component
```

The cells of one row in one zone of a `BlgGrid` (pinned left, centre, pinned right): the selection checkbox, the grouping cell, the data cells with their spans and templates, or a group row. Port of Dnet.Blazor's `BlgRow<TItem>`.

- `public BlgRow()`
- `public Prop<bool> CheckboxSelectionPinned { get; set; }`: The selection checkbox is in this zone.
- `public BlGridMessageEmitter ComponentName { get; set; }`: The zone that renders the row.
- `public GridApi<TItem> GridApi { get; set; }`: The grid's API.
- `public Prop<List<GridColumn<TItem>>> GridColumns { get; set; }`: The zone's columns.
- `public GridOptions<TItem> GridOptions { get; set; }`: The grid's options.
- `public GridColumn<TItem> GroupGridColumn { get; set; }`: The grouping column.
- `public Prop<bool> HasGrouping { get; set; }`: The grid is grouped.
- `public Prop<bool> IsInitialFocusCell { get; set; }`: The row's first data cell takes the focus (`tabindex="0"`).
- `public Action<CellClikedEventData> OnCellClicked { get; set; }`: Raised with the clicked cell's row and column ids.
- `public Action<long> OnChangeExpanded { get; set; }`: Raised with a group's id when its toggle is used.
- `public Action<long> OnCheckboxClicked { get; set; }`: Raised with the row's id when its checkbox is used.
- `public Action<long> OnMouseOver { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not raise it).
- `public Action<long> OnRowClicked { get; set; }`: Raised with the row's id when the row is clicked into the marked state, or -1 when the mark is removed.
- `public Action<long> OnRowDoubleClicked { get; set; }`: Raised with the row's id on a double click.
- `public Pinned Pinned { get; set; }`: The zone.
- `public Prop<int> RowId { get; set; }`: The row's position (1-based, for `aria-rowindex` and `data-blg-row-index`).
- `public RowNode<TItem> RowNode { get; set; }`: The row.
