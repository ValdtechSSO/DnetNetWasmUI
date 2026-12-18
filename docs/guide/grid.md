# Grid

`BlgGrid<TItem>` is Dnet.Blazor's data grid: pinned columns, sorting, simple and advanced filters, grouping, row selection, cell
templates and spans, pagination, virtualization and maximization. Columns read cells with accessors (`CellDataFn`) instead of
reflection. The grid is in the `net10.0` build and needs `dnet.mjs` on the page (hover, keyboard, horizontal scroll, header
measurement and virtualization, ADR-0013).

<!-- snippet: grid -->
```csharp
public sealed class Person
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public string Company { get; set; } = "";
}

protected override Node Build()
{
    var people = new List<Person>
    {
        new() { Name = "Ada Byron", Age = 36, Company = "Analytical" },
        new() { Name = "Grace Hopper", Age = 85, Company = "Navy" },
        new() { Name = "Alan Turing", Age = 41, Company = "Bletchley" },
    };

    // Accessors instead of reflection: each column reads its cell with CellDataFn.
    var columns = new List<GridColumn<Person>>
    {
        new() { ColumnId = 1, ColumnOrder = 1, HeaderName = "Name", DataField = "Name", Width = 200, CanGrow = 1, CellDataFn = p => p.RowData!.Name, CellDataType = CellDataType.Text, EnableAdvancedFilter = true },
        new() { ColumnId = 2, ColumnOrder = 2, HeaderName = "Age", DataField = "Age", Width = 100, CellDataFn = p => p.RowData!.Age, CellDataType = CellDataType.Number, AlingContent = AlingContent.Center },
        new() { ColumnId = 3, ColumnOrder = 3, HeaderName = "Company", DataField = "Company", Width = 200, CanGrow = 1, CellDataFn = p => p.RowData!.Company },
    };

    var options = new GridOptions<Person>
    {
        HeaderHeight = 56,
        RowHeight = 48,
        CheckboxSelectionColumn = true,
        RowSelectionType = RowSelectionType.Multiple,
        EnableAdvancedFilter = true,
    };

    return Div(Style("height: 420px"), new BlgGrid<Person>
    {
        GridData = people,
        GridColumns = columns,
        GridOptions = options,
    });
}
```
<!-- /snippet -->

- Give the grid a height (its container), or `GridOptions` heights for its parts.
- `CellDataType` (`Text`, `Number`, `Date`, `Boolean`) decides how a column sorts and filters; a column without one only shows the
  sort icon, as in Dnet.Blazor.
- Cell templates: `GridColumn.CellTemplateFn` returns content for a `CellParams<TItem>`, `CellTemplate` a component.
- Events are `Action`s on the grid: `OnSelectionChanged`, `OnRowClicked`, `OnRowDoubleClicked`, `OnCellClicked`, and, for
  server-side data, `OnFilterChanged`, `OnSortingChanged`, `OnPaginationChanged` and `OnGroupingChanged`. See
  [docs/api](../api/README.md) (namespace `Dnet.NetWasm.Components.Grid`).
- Large data: `GridOptions.UseVirtualization` renders only the rows in view; paging is the alternative.
- Number, date and boolean columns: besides `CellDataFn`, a column can give the value with its type, `IntegerDataFn = p => p.Age`
  (`DecimalDataFn`, `DateDataFn`, `BooleanDataFn`). The grid then sorts, groups and totals by that value without making an object
  per row, which shows from tens of thousands of rows on, and sorts by the value itself in every culture. `CellDataFn` stays what
  the cells show and the filters read, so it can return a formatted text.
- Totals: give a column an `Aggregate` (`GridAggregate.Sum`, `Average`, `Min`, `Max`, `Count`) or an `AggregateFn`, and the grid
  shows a totals row under the rows and the same aggregates in group rows. They count the rows that pass the filters.
  `GridOptions.TotalsScope` limits the totals to the current page, and `BlgGrid.Totals` takes totals computed by a server.
- Row detail: `GridOptions.DetailTemplate` is the content of the panel under a row (`new Slot<RowNode<TItem>>(row => …)`). The
  row's first cell gets a button that expands it; `ExpandRowDetailAsync` and its siblings do it from code. Set `RowKeySelector`
  so that rows stay expanded when the data is replaced. A panel is as tall as a whole number of rows.
- Loading: bind `BlgGrid.Loading` to a signal while the app fetches the data; the grid shows a loading status
  (`GridOptions.LoadingTemplate` replaces its text) and disables the paginator.
- Page sizes: `GridOptions.PaginationPageSizeOptions` (for example `[10, 25, 50, 100]`) adds the sizes to the paginator;
  `SetPageSizeAsync` and `GoToPageAsync` change the size and the page from code.
- Totals, row detail, the loading state and page sizes are not in Dnet.Blazor (ADR-0020).
- Column widths: the user drags a column's right edge, or focuses it and presses Left or Right (Shift for bigger steps). The
  centre columns that grow can always be resized; `GridOptions.EnableColResize` adds every other column, the pinned ones too,
  and `GridColumn.Resizable` a single one. `GridColumn.MinWidth` and `MaxWidth` (or `GridOptions.ColumnMinWidth` and
  `ColumnMaxWidth`) bound the width, and `BlgGrid.OnColumnResized` tells the app the new one, for example to save it.
- Keyboard: from a focused cell the arrow keys, Home/End and PageUp/PageDown move through the cells of the three zones, the
  selection checkboxes and the group rows (Left and Right collapse and expand a group); Ctrl+Home and Ctrl+End go to the first
  and the last row. Enter and Space click the cell. Resizing and these keys go beyond Dnet.Blazor (ADR-0021).
- Smaller options (ADR-0022): `GridOptions.LocalizeBooleans` shows boolean values in the app's language and lets the filter
  field take those words; `NullValueSortedToEnd` keeps the rows without a value last in both sort directions;
  `ColumnWidth` is the width of the columns declared without one; `FilterDebounceMilliseconds` is the pause before a filter
  field filters. With checkbox selection and groups, a group's checkbox shows a partial selection.
- Maximize from code: with `GridOptions.EnableMaximize`, bind `BlgGrid.Maximized` to a `Signal<bool>` to maximize the grid, to
  follow the user's button and Escape, or to keep the state; `MaximizedChanged` tells the user's changes apart (ADR-0023).
- Server-side data: the `SearchModel` the events receive also lists the grouped columns (`GroupByColumns`), and
  `GetSearchModel()` returns it at any time.
