# Dnet.NetWasm.Components.Grid.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IAdvancedFiltering<TItem>

```csharp
public interface IAdvancedFiltering<TItem>
```

The grid's advanced filters. Register a closed implementation (`IAdvancedFiltering<Person>`) to replace the default.

- `TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> Tree, List<AdvancedFilterModel> advancedFilterList, List<GridColumn<TItem>> GridColumns, CellParams<TItem> cellParams)`: Sets `AdvShow` on the tree's rows.
- `List<GridColumn<TItem>> InitAdvancedFilterModels(List<GridColumn<TItem>> GridColumns, FilterOperator DefaultAdvancedFilterOperator)`: Gives each filterable column a default filter model.

## IBlGridMessageService<T>

```csharp
public interface IBlGridMessageService<T>
```

Messages between the parts of a grid.

- `void SendMessage(BlGridActionMessage<T> actionMessage)`: Sends a message.
- `event Action<BlGridActionMessage<T>> OnMessage`: Raised for every message.

## IFiltering<TItem>

```csharp
public interface IFiltering<TItem>
```

The grid's simple filters. Register a closed implementation to replace the default.

- `TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<FilterModel> filters, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams)`: Sets `Show` on the tree's rows.

## IGridApi<TItem>

```csharp
public interface IGridApi<TItem>
```

Kept for compatibility (Dnet.Blazor 6.2.1 has no implementation).

- `void Init(List<GridColumn<TItem>> gridColumns)`: Initializes the API.
- `List<GridColumn<TItem>> Reset()`: Resets the columns.

## IGrouping<TItem>

```csharp
public interface IGrouping<TItem>
```

The grid's grouping. Register a closed implementation to replace the default.

- `TreeRowNode<TItem> AddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)`: Groups the tree by `gridColumn`.
- `TreeRowNode<TItem> RemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams)`: Removes `gridColumn` from the tree's grouping.

## ILicensing

```csharp
public interface ILicensing
```

Kept for compatibility (Dnet.Blazor 6.2.1 has no implementation).

- `string Decrypt(string license, string privateKey)`: Decrypts a license.

## ISorting<TItem>

```csharp
public interface ISorting<TItem>
```

The grid's sorting. Register a closed implementation to replace the default.

- `TreeRowNode<TItem> SortBy(TreeRowNode<TItem> Tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)`: Sorts the tree's rows by `gridColumn`.
- `TreeRowNode<TItem> SortGroupingBy(TreeRowNode<TItem> Tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams)`: Sorts the groups of `gridColumn` by their value.
- `void UpdateOrder(List<GridColumn<TItem>> gridColumns, GridColumn<TItem> gridColumn)`: Moves `gridColumn` to its next sort state and clears the others.
