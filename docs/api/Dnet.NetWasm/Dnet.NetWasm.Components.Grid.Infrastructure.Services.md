# Dnet.NetWasm.Components.Grid.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## AdvancedFiltering<TItem>

```csharp
public class AdvancedFiltering<TItem> : IAdvancedFiltering<TItem>
```

The grid's advanced filters: one or two conditions per column, every column must match. Port of Dnet.Blazor's `AdvancedFiltering<TItem>`.

- `public AdvancedFiltering()`
- `public TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<AdvancedFilterModel> advancedFilterList, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams)`: Sets `AdvShow` on the tree's rows.
- `public List<GridColumn<TItem>> InitAdvancedFilterModels(List<GridColumn<TItem>> gridColumns, FilterOperator defaultAdvancedFilterOperator)`: Gives each filterable column a default filter model.

## BlGridMessageService<T>

```csharp
public class BlGridMessageService<T> : IBlGridMessageService<T>
```

The default `IBlGridMessageService`: a plain event.

- `public BlGridMessageService()`
- `public void SendMessage(BlGridActionMessage<T> actionMessage)`: Sends a message.
- `public event Action<BlGridActionMessage<T>> OnMessage`: Raised for every message.

## Filtering<TItem>

```csharp
public class Filtering<TItem> : IFiltering<TItem>
```

The grid's simple filters: every filter must match (contains, case-insensitive; dates by the column's format). Port of Dnet.Blazor's `Filtering<TItem>`.

- `public Filtering()`
- `public TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<FilterModel> filters, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams)`: Sets `Show` on the tree's rows.

## GridApi<TItem>

```csharp
public class GridApi<TItem>
```

The grid's rows and row tree, for the app. Port of Dnet.Blazor's `GridApi<TItem>`.

- `public GridApi()`
- `public IEnumerable<RowNode<TItem>> GetRenderedRowNodes()`: The same rows as `GridApi.GetRowNodes`, as Dnet.Blazor returns.
- `public IEnumerable<RowNode<TItem>> GetRowNodes()`: The rows that pass the filters, groups included.
- `public TreeRowNode<TItem> GetTreeRowNodes()`: The row tree.

## Grouping<TItem>

```csharp
public class Grouping<TItem> : IGrouping<TItem>
```

The grid's grouping: group rows by a column's value, nested in order. Port of Dnet.Blazor's `Grouping<TItem>`.

- `public Grouping()`
- `public TreeRowNode<TItem> AddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)`: Groups the tree by `gridColumn`.
- `public TreeRowNode<TItem> AuxAddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, ref long lastId, CellParams<TItem> cellParams)`: Groups the leaves under `tree` by `gridColumn`.
- `public TreeRowNode<TItem> AuxRemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)`: Removes the level grouped by `gridColumn` under `tree`.
- `public TreeRowNode<TItem> RemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)`: Removes `gridColumn` from the tree's grouping.

## Sorting<TItem>

```csharp
public class Sorting<TItem> : ISorting<TItem>
```

The grid's sorting by the column's data type. Port of Dnet.Blazor's `Sorting<TItem>`.

- `public Sorting()`
- `public TreeRowNode<TItem> SortBy(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)`: Sorts the tree's rows by `gridColumn`.
- `public TreeRowNode<TItem> SortGroupingBy(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)`: Sorts the groups of `gridColumn` by their value.
- `public void UpdateOrder(List<GridColumn<TItem>> gridColumns, GridColumn<TItem> gridColumn)`: Moves `gridColumn` to its next sort state and clears the others.
