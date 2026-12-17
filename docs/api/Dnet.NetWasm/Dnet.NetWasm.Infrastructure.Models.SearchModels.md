# Dnet.NetWasm.Infrastructure.Models.SearchModels

Assembly `Dnet.NetWasm`. [Index](../README.md)

## CellDataType

```csharp
public enum CellDataType
```

Data type of a filtered value.

- `Boolean = 3`: Boolean.
- `Date = 4`: Date.
- `None = 0`: None.
- `Number = 2`: Number.
- `Text = 1`: Text.

## FilterModel

```csharp
public class FilterModel
```

Simple filter (kept for compatibility).

- `public FilterModel()`
- `public string DataDield { get; set; }`: Field (the misspelling is Dnet.Blazor's).
- `public string Filter { get; set; }`: Filter text.
- `public CellDataType Type { get; set; }`: Data type.

## PaginationModel

```csharp
public class PaginationModel
```

Page request or state.

- `public PaginationModel()`
- `public int CurrentPage { get; set; }`: Current page (1-based; 0 when there are no items).
- `public int ItemsCount { get; set; }`: Total items.
- `public int PageSize { get; set; }`: Items per page.

## SearchModel

```csharp
public class SearchModel
```

Search request: page, filters, sort and grouped columns.

- `public SearchModel()`
- `public List<AdvancedFilterModel> AdvancedFilterModels { get; set; }`: Filters.
- `public List<string> GroupByColumns { get; set; }`: The data fields of the columns the grid is grouped by, in the order of the groups. Not in Dnet.Blazor (ADR-0023): a server learns the groups there from `OnGroupingChanged` alone, one change at a time.
- `public PaginationModel PaginationModel { get; set; }`: Page.
- `public SortModel SortModel { get; set; }`: Sort.

## SortModel

```csharp
public class SortModel
```

Sort request.

- `public SortModel()`
- `public string ColumnName { get; set; }`: Column.
- `public SortOrder Order { get; set; }`: Direction.

## SortOrder

```csharp
public enum SortOrder
```

Sort direction.

- `Ascending = 1`: Ascending.
- `Descending = 2`: Descending.
- `None = 3`: Not sorted.
