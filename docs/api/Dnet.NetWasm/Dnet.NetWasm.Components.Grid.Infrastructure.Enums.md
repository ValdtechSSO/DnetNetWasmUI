# Dnet.NetWasm.Components.Grid.Infrastructure.Enums

Assembly `Dnet.NetWasm`. [Index](../README.md)

## AlingContent

```csharp
public static class AlingContent
```

The values of `GridColumn.AlingContent` (CSS `justify-content`).

- `public static string Center`: Centred.
- `public static string End`: At the end.
- `public static string Start`: At the start.

## BlGridMessageEmitter

```csharp
public enum BlGridMessageEmitter
```

The part of the grid that sent a message.

- `BlgBodyCenter = 1`: The centre body.
- `BlgBodyLeft = 2`: The body pinned to the left.
- `BlgBodyRight = 3`: The body pinned to the right.
- `BlgGrid = 4`: The grid.

## GridAggregate

```csharp
public enum GridAggregate
```

A column's built-in aggregate, shown in the totals row and in group rows. Not in Dnet.Blazor (ADR-0020).

- `Average = 2`: The mean of the numeric values.
- `Count = 5`: How many rows have a value.
- `Max = 4`: The largest number, or the latest date of a date column.
- `Min = 3`: The smallest number, or the earliest date of a date column.
- `None = 0`: No aggregate.
- `Sum = 1`: The sum of the numeric values.

## GridTotalsScope

```csharp
public enum GridTotalsScope
```

The rows the totals row aggregates. Not in Dnet.Blazor (ADR-0020).

- `Filtered = 0`: Every row that passes the filters, on any page and inside collapsed groups.
- `Page = 1`: The data rows of the current page.

## GroupOperation

```csharp
public enum GroupOperation
```

A grouping change.

- `Add = 0`: A column was added to the grouping.
- `Delete = 1`: A column was removed from the grouping.

## Pinned

```csharp
public enum Pinned
```

Where a column is pinned.

- `Left = 1`: Pinned to the left.
- `None = 0`: Not pinned: the column scrolls with the centre.
- `Right = 2`: Pinned to the right.

## RowSelectionType

```csharp
public enum RowSelectionType
```

How many rows can be selected.

- `Multiple = 2`: Several rows.
- `Single = 1`: One row.
