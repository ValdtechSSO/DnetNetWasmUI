# ADR-0023: Grid two-way maximized state and the grouped columns in the search model

- **Status:** accepted (2026-12-17).

## Context

- `GridOptions.EnableMaximize` gives the grid a button that makes it fill the window, and Escape brings it back. The state is the
  grid's own: an app can read `IsMaximized` and call `RestoreFromMaximized()`, and cannot maximize the grid, follow the state or
  keep it.
- `SearchModel`, which the server-side events receive, has the page, the filters and the sort. The grouped columns reach the
  app only through `OnGroupingChanged`, one added or removed column at a time, so a server that builds a query from the model
  has to keep the list itself.

DnetAngular's grid has a two-way `maximized` and a `groupBy` in its search model.

## Decision

1. **`BlgGrid.Maximized`, `DefaultMaximized`, `MaximizedChanged`**, the port's two-way pattern (a `Signal<bool>?`, the value
   without one, and an action).
   - The user's changes (the button, Escape from the behaviour element) write the signal and raise `MaximizedChanged` once.
   - The app's writes to the signal, `SetMaximized(bool)` and `RestoreFromMaximized()` are followed and raise nothing.
   - `IsMaximized` reads the same state. The classes and the button are Dnet.Blazor's and show with `EnableMaximize`, as before;
     without it the state is kept and nothing shows.
2. **`SearchModel.GroupByColumns`**: the data fields of the grouped columns, in the order of the groups.
   - The grid keeps it current: on the columns' default groups, on each column grouped or ungrouped, and when the model is
     created again. With server-side grouping it is already updated when `OnGroupingChanged` is raised.
   - Each change gives the model a list of its own, so a handler that kept the model's list is not changed under it.
   - `BlgGrid.GetSearchModel()` returns the grid's current model, for an app that needs it outside an event.
   - `GroupModel` and `OnGroupingChanged` are unchanged.

## Consequences

- `SearchModel` has one more member than Dnet.Blazor's; serialized to a server that does not know it, it is an extra property.
- `RestoreFromMaximized()` was what Escape called; Escape now goes through the user's path, which raises `MaximizedChanged`.
- If Dnet.Blazor gains either, its names replace these.
