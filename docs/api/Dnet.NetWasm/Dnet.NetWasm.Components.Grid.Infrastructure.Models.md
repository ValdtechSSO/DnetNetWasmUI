# Dnet.NetWasm.Components.Grid.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## BlGridActionMessage<T>

```csharp
public class BlGridActionMessage<T>
```

A message between the parts of a grid.

- `public BlGridActionMessage()`
- `public T Data { get; set; }`: Its data.
- `public BlGridMessageEmitter Emitter { get; set; }`: Who sent it.
- `public long RowNodeId { get; set; }`: The row it concerns.
- `public int Type { get; set; }`: Its type.

## ClientRectValues

```csharp
public class ClientRectValues
```

An element's rectangle. Kept for compatibility with Dnet.Blazor's interop models.

- `public ClientRectValues()`
- `public double Bottom { get; set; }`: The bottom edge.
- `public double Height { get; set; }`: The height.
- `public double Left { get; set; }`: The left edge.
- `public double Right { get; set; }`: The right edge.
- `public double Top { get; set; }`: The top edge.
- `public double Width { get; set; }`: The width.
- `public double X { get; set; }`: The left edge.
- `public double Y { get; set; }`: The top edge.

## GridDiagnostics

```csharp
public sealed class GridDiagnostics
```

Snapshot of the Grid work performed by the virtual data pipeline. It is intended for tests and opt-in diagnostics, not for per-row logging.

- `public GridDiagnostics()`
- `public long CellUpdateCount { get; init; }`: Cells whose attributes or texts changed since the grid was built. A cell whose values stay the same is not written, so this counts the cells that reached the DOM.
- `public int ItemsBefore { get; init; }`: Rows before the rendered window.
- `public int MountedCellCount { get; init; }`: Cells mounted in the zones (there is no row element: every cell is an item of its zone's grid).
- `public int OverscanCount { get; init; }`: The overscan in use.
- `public int RenderedItemCount { get; init; }`: Rows rendered.
- `public int TotalItemCount { get; init; }`: The number of rows.
- `public long VirtualRefreshDurationMilliseconds { get; init; }`: Time spent waiting for responses.
- `public long VirtualRequestsCancelled { get; init; }`: Items requests cancelled by a newer one.
- `public long VirtualRequestsStarted { get; init; }`: Items requests started.
- `public long VirtualResponsesApplied { get; init; }`: Responses applied.
- `public long VirtualResponsesDiscarded { get; init; }`: Responses discarded because a newer request was made.
- `public int VisibleItemCapacity { get; init; }`: The window's capacity.

## GroupModel

```csharp
public class GroupModel
```

A grouping change.

- `public GroupModel()`
- `public string ColumnName { get; set; }`: The column.
- `public GroupOperation Operation { get; set; }`: Added or removed.
