# ADR-0018: Grid cells without rows, one signal per mounted cell

- **Status:** accepted (2026-12-08). Replaces point 3 of [ADR-0013](ADR-0013-grid.md) and the version-signal part of its point 4.

## Context

Dnet.Blazor's grid has no row element. A zone's CSS grid (`grid-template-rows: repeat(n, height)`) holds its cells directly, one
row's cells after the other, as in a spreadsheet. Rows exist only as a position: `data-blg-row-index`, `aria-rowindex` and the
place a cell takes in the grid. `BlgBody`, `BlgRow` and `BlgHeader` are Razor components that add no element.

A NetWasm.UI component has exactly one root element, and so does each `@foreach` body and `@if` branch. ADR-0013 therefore put each
header's, body's and row's cells in a `<div style="display: contents" data-dnet-host="…">`. The layout was the same, but the DOM
had a row element, and rendering was organised by row:
- a `BlgRow` component per row, keyed by its row;
- one grid-wide version signal that every binding of every row read, so any change (a click, horizontal scrolling) evaluated
  every mounted cell's bindings again.

The template compiler turns a `@foreach` whose body is a single element with attribute, text and event bindings into
`TemplateRuntime.Rows`: cloned template instances with one binding function per item, delegated template listeners and no closure,
effect or listener object per attribute. `@attributes` and `@render` in the body move its content to a per-item setup function.
`@onclick:preventDefault` is static and applies to every clone.

## Decision

1. **The zone's grid is the component's root.** `BlgBody` renders `blg-pinned-left-cols-container`, `blg-center-cols-container` or
   `blg-pinned-right-cols-container` with Dnet.Blazor's role, ARIA and style. `BlgHeader` renders `blg-pinned-left-header`,
   `blg-header-container` or `blg-pinned-right-header`. Cells are the grids' children, in Dnet.Blazor's order. `BlgRow` is removed:
   its cell logic is part of `BlgBody`.
2. **One flat keyed list of cells per zone.** A cell is identified by its row's render key, its kind (checkbox, grouping, data, group
   row, group cell) and its column. A zone keeps the cell objects of its mounted rows, so a cell that stays keeps its element.
3. **One signal per mounted cell.** The cell's attributes and texts are one value-compared view record. A refresh computes the mounted
   cells' views and writes only those that differ, so only those cells' binding functions run and only changed values reach the
   DOM. No signal exists per row, and cells that are not mounted have no signal: a million rows cost nothing until they are shown.
   Each data cell keeps a stamp of its inputs (row, position, state, spans, data version). A cell with the same stamp builds no view.
4. **Two lists, one used at a time.**
   - Plain zones use the compiler's fast form: no checkbox, grouping or template, only data cells.
   - The other list holds the checkbox, grouping and group cells and cell templates, with their content in the per-cell setup.
   Both lists sit in the zone's grid. Only one has cells, so the DOM order is Dnet.Blazor's.
5. **Signals by concern.**
   - `version`: the grid's own markup.
   - `cellVersion`: the cells.
   - `cellDataVersion`: data values computed again.
   - `cellTemplateVersion`: templates built again.
   - `horizontalOffset`: the `--_blg-horizontal-offset` property.
   Horizontal scrolling, column resizing, header measurement and maximize do not refresh cells.
6. **Data values and templates.**
   - A data cell computes its value, column span and style again when its row's data object changes. It also does so after
     `SetRowDataAsync`, `RefreshDataAsync`, a new parameter set, or new column definitions or layout.
   - A template is built again when its row's node or data object changes, or after `RefreshDataAsync`.
   - `SetRowDataAsync` keeps the nodes of rows whose stable key (`RowKeySelector`) remains, reset as new ones. Their mounted cells
     stay, and only the changed values are written.
7. **Behaviour element.**
   - The data cells' click listeners are shared by every cell of the list, the checkbox's cell too. They cannot cancel the default
     action, or the checkbox would never toggle. `dnet-blgrid.js` cancels it for clicks inside `[role=gridcell]`, which is Dnet.Blazor's
     `@onclick:preventDefault` on data cells.
   - `RowNode.FocusAsync` asks the element to focus the row's last rendered data cell, the one Dnet.Blazor's `@ref` keeps.
8. **Model.** Without a column that spans rows, the grid allocates no span dictionaries per row. Sorting reads integral and
   decimal values directly instead of formatting and parsing them.

## Consequences

- The DOM under the zones is Dnet.Blazor's. It has no `data-dnet-host` elements; the lists' insertion markers are comments.
- Public API:
  - `BlgRow<TItem>` no longer exists.
  - `BlgBody<TItem>` renders the zone's grid.
  - `GridDiagnostics` adds `MountedCellCount` and `CellUpdateCount`.
- A click writes the cells of the rows whose state changes. Replacing 3 of 100 mounted rows' names writes 3 cells. Sliding a virtual
  window by two rows writes the six new cells and the cell that takes the initial focus (`GridTests`).
- `dnet.mjs` remains required. Without it, clicks in data cells keep their default action and `FocusAsync` does nothing.
