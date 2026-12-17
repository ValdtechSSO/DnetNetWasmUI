# ADR-0020: Grid aggregates, totals row, row detail, loading state and page sizes, beyond Dnet.Blazor

- **Status:** accepted (2026-12-17).

## Context

`BlgGrid` is a port of Dnet.Blazor's grid: same markup, classes and ARIA, with the stylesheet and the control text catalog vendored
byte for byte (ADR-0002, ADR-0003). DnetAngular's grid has things Dnet.Blazor's does not:
- column aggregates (`sum`, `avg`, `min`, `max`, `count` or a function), shown in a fixed totals row and in group rows;
- a detail panel under a row, expanded from the row;
- a loading state, and page sizes to choose from in the paginator.

The port already has one addition of its own, `GridColumn.GroupSum`, which reuses existing classes. These two are larger: they add
markup that Dnet.Blazor does not render, they need styles and texts, and the grid's virtualization assumes rows of one height.

## Decision

1. **The additions are opt-in and change nothing when off.** Without an aggregate, `Totals`, a `DetailTemplate`, `Loading` or
   page-size options, the grid and the paginator render exactly Dnet.Blazor's markup. `BlazorParityTests` and the DOM comparison with the running sample are unaffected.
2. **No change to the vendored stylesheet or text catalog.**
   - The new elements take existing classes where the layout must be the same, and carry their own class with no rule
     (`blg-totals`, `blg-totals-cell`, `blg-aggregate-label`, `blg-row-detail`, `blg-row-detail-space`, `blg-row-detail-toggle`,
     `blg-grid-loading`, `dnet-paginator-page-size-option`)
     so an app or a theme can style them. What they need beyond that is inline, from the grid's tokens.
   - The detail button's label is `Spoiler.ShowMore` / `Spoiler.ShowLess` and the loading status is `Common.Loading`, which
     exist in both languages. The totals row and the page-size buttons have no text of their own: `GridOptions.TotalsLabel`,
     `GridColumn.AggregateLabel` and `GridOptions.PaginationPageSizeLabel` are the app's.
   - Keys and rules of their own belong in Dnet.Blazor first. Until it has these features, they are not added there.
3. **Aggregates** (`GridColumn.Aggregate`, `AggregateFn`, `AggregateLabel`, `AggregateFormatFn`, `SummaryCellTemplateFn`).
   - Values are read with `CellDataFn`. Rows that pass the simple and the advanced filters count, on any page and inside collapsed
     groups. `GroupSum` keeps its meaning (every row of the group, updated incrementally) and wins in a group row's cell.
   - Summaries are computed when a cell first shows them and kept until the data, the filters, the groups or the columns change.
     A grid without aggregates pays one flag check per group row.
   - Group rows show them in the cells `GroupSum` already uses (`GridOptions.ShowGroupAggregates`). Server-side grouping has none.
4. **The totals row** (`GridOptions.ShowTotalsRow`, `TotalsScope`, `TotalsLabel`, `TotalsRowHeight`; `BlgGrid.Totals` for totals the
   server computed).
   - It sits between the rows' viewport and the horizontal scrollbar, in three zones with the header's column templates.
   - It takes the header's classes (`blg-header`, `blg-pinned-left-header`, `blg-header-viewport`, `blg-header-container`,
     `blg-pinned-right-header`, `blg-header-cell`): the header's rules give it the same clipping, scrollbar gutter and small-screen
     layout, which inline styles cannot express (media queries). Selectors on those classes now find the totals row too when
     it is shown; the header comes first in the document.
   - The behaviour script moves the header and the body with the horizontal scrollbar by writing their transform. The totals
     row's centre zone follows a signal instead, set from the same report, so the script does not look for a third container
     on every scroll.
5. **Row detail** (`GridOptions.DetailTemplate`, `DetailRowHeight`, `DetailRowHeightFn`, `DetailExpandSingle`, `CanExpandRow`,
   `SuppressDetailToggle`; `BlgGrid.ExpandRowDetailAsync`, `CollapseRowDetailAsync`, `ToggleRowDetailAsync`,
   `CollapseAllRowDetailsAsync`, `IsRowDetailExpanded`, `CanExpandRowDetail`, `OnRowDetailToggled`).
   - **Whole rows.** Every row has the same height: the virtual window, its spacers and the bounded scroll surface (ADR-0017)
     count rows. An expanded row gets rows of its own after it, as many as the panel's height takes (rounded up), and the panel is
     one element drawn over them across the three zones. Row heights of their own would need another virtualization.
   - Those rows are added to the page's rows after pagination. They are not data: the paginator, the selection, the totals and
     `GridApi.GetRowNodes()` do not see them. `RowNode.IsDetail` and `RowNode.DetailOf` identify them where they do appear
     (the rendered rows). Each zone renders one empty cell for them, with no grid role.
   - The button is in the row's first cell, in the first zone with columns, with the group toggle's classes. A column of its own
     would change every zone's column template, the header and the horizontal window for all grids.
   - Expanded rows are remembered by `RowKeySelector` key, so they survive new data; without one, by the data object.
   - Keyboard: the arrow keys move past the rows that hold a panel's space (`dnet-blgrid.js`).
6. **Loading** (`BlgGrid.Loading`, `GridOptions.LoadingTemplate`). While it is set the grid shows a status over its rows, with
   Dnet.Blazor's `blg-grid-status` class, in place of the error and empty ones; the centre grid has `aria-busy="true"` and the
   paginator is disabled. The rows stay. Dnet.Blazor has `LoadingTemplate` and does not render it; here it is that status's content.
7. **Page sizes** (`DnetPaginator.PageSizeOptions`, `PageSizeLabel`, `OnPageSizeChanged`; `GridOptions.PaginationPageSizeOptions`,
   `PaginationPageSizeLabel`; `BlgGrid.SetPageSizeAsync`, `GoToPageAsync`).
   - The buttons are in the page input's zone, with the stylesheet's `dnet-paginator-page-size` class, which it has and
     Dnet.Blazor's markup never uses. A zone of their own would take the cell where some themes put the range.
   - A chosen size replaces `PaginationPageSize` until the grid gets other options, and survives new data. With server-side
     pagination the grid raises `OnPaginationChanged` with the first page and the new size.

## Consequences

- The port's public API is a superset of Dnet.Blazor's in `GridColumn`, `GridOptions`, `RowNode` and `BlgGrid`. An app that moves
  back to Dnet.Blazor loses these members.
- A detail panel's height is a multiple of `RowHeight`.
- With an expanded panel, the incremental update of changed rows (`SetRowDataAsync`, `UpdateRowsByKeyAsync`) takes the full path.
- With aggregates, in-place data changes compute the shown summaries again. `GroupSum` remains the incremental one.
- If Dnet.Blazor gains these features, its markup, classes and keys replace the ones here, and this ADR is superseded.
