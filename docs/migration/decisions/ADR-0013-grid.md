# ADR-0013: BlgGrid on NetWasm.UI

- **Status:** accepted (2026-12-07). Point 3 and the version signal of point 4 are replaced by
  [ADR-0018](ADR-0018-grid-flat-cells.md): the cells are the zones' grid children with no row element, and each mounted cell has
  its own signal.

## Context

`BlgGrid<TItem>` is Dnet.Blazor's largest family: about 4,500 lines of Razor and C# plus a 412-line browser script
(`blg-interop.js`). Its parts render in particular ways:

- The header, body and row components render their cells directly into the zones' CSS grids: one `BlgRow` per row, with no
  row element.
- The grid re-renders whole zones through `ActiveRender` and `StateHasChanged`.
- It reaches the browser through `IJSRuntime` for these jobs:
  - row hover;
  - keyboard navigation between cells;
  - Escape on a maximized grid;
  - touch and wheel horizontal scrolling;
  - reading the horizontal scroll offset;
  - measuring the centre header's `scrollWidth`;
  - Blazor's virtualization observers (`IntersectionObserver` on two spacers).
- Cell templates are `RenderFragment`s, or a component `Type` that the grid instantiates by reflection.
- The services are registered as open generics.

NetWasm.UI 0.19 has no scroll position or measurement API beyond `GetRect`/`OnResize` (B-13). The component library cannot
declare `[JSImport]` (B-09, ADR-0006). Its date filters use `DnetDatePicker`, which is net10.0 only (ADR-0011).

## Decision

1. **Model and algorithms unchanged.** Dnet.Blazor uses no reflection there, so they are ported as they are and build for
   both targets: columns, options, rows, the row tree, simple and advanced filters, sorting, grouping, the layout snapshot and
   the items-provider types.
2. **Components, net10.0 only.** `BlgGrid`, `BlgHeader`, `BlgBody`, `BlgRow`, `BlgAdvancedFilterToggle` and
   `BlgAdvancedFilterPanel` are excluded from netstandard2.1, like the pickers they use.
3. **`display: contents` hosts** (replaced by ADR-0018). A component has one root, so a header's, body's and row's cells sit in a
   `<div style="display: contents" data-dnet-host="…">`. They stay grid items of the zone, and every stylesheet selector still
   matches: the grid's only structural selectors are `:first-child`/`:last-child` among header cells, all inside one host.
4. **One version signal.** Dnet.Blazor's `ActiveRender` and `StateHasChanged` become one signal in the grid.
   - The template's bindings, and the header's and rows' bindings, read it, so they re-evaluate after any operation.
   - Only the values that changed are written to the DOM.
   - Rows are keyed by Dnet.Blazor's `RenderKey`. A row whose key stays and whose node is the same keeps its DOM; a new node for
     the same key is built again.
5. **`<dnet-blgrid-behaviors>` (`Components/Grid/dnet-blgrid.js`, imported by `dnet.mjs`).** One hidden element inside the grid's
   container does what `blg-interop.js` does:
   - the hover class on every cell of the hovered row, spans included;
   - keyboard navigation;
   - touch and wheel horizontal scrolling;
   - the virtualization observers on the spacers. These are the first and last children of `.blg-viewport`, and are watched
     for replacement.

   It reports to the grid with a bubbling `change` event whose target `value` is the message, the ADR-0012 pattern:
   `scroll|x`, `header-width|w`, `before|…`, `after|…`, `restore`, `mouseleave`. The grid's handler stops propagation. The
   element writes only what `blg-interop.js` writes: the hover class and the grid cells' `tabindex`.
6. **Templates.**
   - `GridColumn.CellTemplateFn` returns `Content`.
   - `GridColumn.CellTemplate` is a factory, `Func<CellParams<TItem>, Component>`. It replaces the component `Type` that
     Dnet.Blazor creates by reflection.
   - The options' templates are `Slot`s.
7. **Events and services.**
   - Events are actions. Server-side handlers run after the grid's own update and call `SetRowDataAsync`, as in Dnet.Blazor.
   - The grid uses `ISorting<TItem>`, `IFiltering<TItem>`, `IGrouping<TItem>`, `IAdvancedFiltering<TItem>` and `IPaginator` when the
     app registers closed implementations, and the defaults otherwise.
8. **ARIA.** Boolean ARIA (`aria-selected`, `aria-disabled`, `aria-expanded`, `aria-multiselectable`) carries `true`/`false`
   (ADR-0007). Class and style values are written on one line where the Razor markup keeps its line breaks.

## Consequences

- One extra element per header, body and row (the hosts), and one behaviour element per grid. ADR-0018 removes the hosts. The cells, their classes,
  ids, data attributes and ARIA are Dnet.Blazor's.
- **`dnet.mjs` is required** for hover, keyboard navigation, horizontal scrolling, header measurement, Escape and the
  virtualization window. Without it the grid shows its first window of rows and the paginator works.
- netstandard2.1 consumers get the model and algorithms but not the components.
- A refreshed data set with the same `RowKeySelector` keys builds new row nodes, so their rows are built again where Blazor
  keeps the components. Selection survives through the keys, as in Dnet.Blazor.
