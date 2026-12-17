# ADR-0021: Grid column resizing and keyboard navigation, beyond Dnet.Blazor

- **Status:** accepted (2026-12-17).

## Context

`BlgGrid` ports Dnet.Blazor's column resizing and keyboard navigation as they are:
- a centre column that grows has a `role="separator"` handle; the grid follows the mouse from the centre header's `mousemove`
  and stops when the pointer leaves the grid. A finger and the keyboard do nothing, the pinned columns have no handle, and the
  only bound is `GridOptions.ColumnMinWidth` (200), which also means a narrower column cannot be resized at all. A column that
  grows and is drawn wider than its `Width` does not react until the drag passes its drawn width, and never gets narrower;
- the arrow keys, Home/End and PageUp/PageDown move the focus among the mounted cells of the centre zone only.

DnetAngular's grid resizes any column with pointer events and the arrow keys, within the column's `minWidth`/`maxWidth`, raises
`columnResized`, and its keys cross the pinned zones and the group rows and scroll to the cell they move to.
`GridColumn.Resizable`, `MinWidth`, `MaxWidth` and `GridOptions.EnableColResize`, `ColumnMaxWidth` exist in Dnet.Blazor's model and
are not used there.

## Decision

1. **The markup stays Dnet.Blazor's unless asked.** The handle is the same separator, on the same columns, with the same inline
   style plus `touch-action: none`. It gains `aria-valuemin`, `aria-valuemax` (when there is a maximum) and
   `data-blg-column`. The stylesheet and the text catalog are untouched (`Grid.ResizeColumn` already labels the handle).
2. **Which columns.** A centre column that grows, as in Dnet.Blazor; also a column with `Resizable`, and every column with
   `GridOptions.EnableColResize`, the pinned ones too. A right-pinned column has its handle on its left edge
   (`data-blg-resize="start"`): the zone is held by its right edge, so that is the edge that moves.
3. **The behaviour element drives the resize** (`dnet-blgrid.js`), in place of the grid's `mouseup` and the centre header's
   `mousemove`:
   - on `pointerdown` it captures the handle's pointer (mouse, pen or touch), so the drag goes on outside the header and the
     grid, and reports the column's drawn width; pointer moves become one width per frame; the release ends the drag;
   - Left and Right on a focused handle move it 10 pixels, 50 with Shift;
   - on a coarse pointer the handle is 16 pixels wide, from the element's own style sheet (the one that holds `will-change`).
   The grid only applies widths: `resize-start`, `resize`, `resize-end` and `resize-by` messages (`BlgGrid.Resize.cs`).
   `BlgHeader.OnMouseDown` is still raised when a handle is pressed; the grid no longer listens to it, and
   `BlgGrid.MouseLeave()` stays and ends nothing.
4. **A resized column keeps its width.** The drag starts from the width the column is drawn with, and from then on the column
   is a fixed track instead of `minmax(width, 1fr)`: it follows the pointer in both directions. The other columns that grow
   take the free space; when none is left to grow, the space stays empty after the last column. The width is written to
   `GridColumn.Width`, as Dnet.Blazor does. Another column list starts from its declared widths again.
5. **Bounds.** `GridColumn.MinWidth`, else `GridOptions.ColumnMinWidth`, and never above the column's declared width, so a column
   declared at 120 can grow and come back to 120; never under 24 pixels. `GridColumn.MaxWidth`, else `GridOptions.ColumnMaxWidth`.
6. **`BlgGrid.OnColumnResized`** is raised once per user change: when the pointer is released after a drag that changed the
   width, and for each arrow key that did. Never for widths the app sets.
7. **Keyboard navigation** (`dnet-blgrid.js`). A row's stops are, zone by zone (left, centre, right), its data cells, its
   selection checkbox and, on a group row, the group's button.
   - Left and Right move along them, across the zones. On a group's button they collapse and expand the group first.
   - Up, Down, PageUp and PageDown keep the column; a group row remembers it, so moving on returns to it. A page is the rows the
     viewport shows, less one. A cell whose row span covers the target takes the focus.
   - Home and End go to the row's first and last stop; with Ctrl, in the first and the last row of the grid.
   - A row that is not mounted (virtualization) is scrolled to, and focused when the grid has mounted it. The same for a centre
     column outside the mounted window of columns: the grid tells the element how many there are (`data-columns`).
   - The keys of a text field, a select or an editable element inside a cell template are left to it. Space on a cell no longer
     scrolls the rows as well as clicking the cell.
   - The roving `tabindex="0"` moves between data cells of any zone; a checkbox or a button that takes the focus leaves it where
     it was.
   No markup changes: the cells already carry `data-blg-row-index`, `aria-colindex` and `tabindex`.

## Consequences

- Column resizing needs `dnet.mjs`, as the rest of the grid's browser behaviour does (ADR-0013). Without it the handles do nothing,
  where the mouse still worked before.
- A column the user resized stops growing with the grid. Dnet.Blazor only raises the column's minimum.
- `aria-colindex` counts the cells of each zone from 1, as in Dnet.Blazor: the keys rely on the zone and the index together.
- With column spans a cell's index is its position among the row's cells, so Up and Down can land one column off in the rows
  that have spans, as before.
- `dnet-blgrid.js` grows; the behaviour element does not report `mouseleave` any more.
- If Dnet.Blazor changes its resizing or its keys, its behaviour replaces this one where they differ, and this ADR is revised.
