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
