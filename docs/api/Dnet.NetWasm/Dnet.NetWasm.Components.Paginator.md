# Dnet.NetWasm.Components.Paginator

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetPaginator

```csharp
public sealed class DnetPaginator : Component
```

Page navigation: page input, first/previous/next/last buttons and range. Port of `DnetPaginator`.

- `public DnetPaginator()`
- `public int ControlsZone { get; set; }`: Grid zone of the buttons.
- `public Prop<int> CurrentPage { get; set; }`: The current page.
- `public Prop<bool> Disabled { get; set; }`: Disables the controls.
- `public Prop<string> FirstPageLabel { get; set; }`: The first-page button's label.
- `public int GridGap { get; set; }`: Column gap in pixels.
- `public Prop<string> LastPageLabel { get; set; }`: The last-page button's label.
- `public Prop<string> NextPageLabel { get; set; }`: The next-page button's label.
- `public Prop<string> OfText { get; set; }`: The "of" text.
- `public Action<int> OnGoToFirstPage { get; set; }`: Raised with page 1.
- `public Action<int> OnGoToLastPage { get; set; }`: Raised with the last page.
- `public Action<int> OnGoToNextPage { get; set; }`: Raised with the next page.
- `public Action<int> OnGoToPreviousPage { get; set; }`: Raised with the previous page.
- `public Action<int> OnGoToSpecificPage { get; set; }`: Raised with a page typed in the input.
- `public Action<int> OnPageSizeChanged { get; set; }`: Raised with the page size the user chose; the parent then gives the new `DnetPaginator.PageSize` and page. Not in Dnet.Blazor (ADR-0020).
- `public bool OneRow { get; set; }`: One grid row instead of two.
- `public Prop<string> PageInputLabel { get; set; }`: The page input's label.
- `public int PageNumberZone { get; set; }`: Grid zone of the page input.
- `public Prop<int> PageSize { get; set; }`: Items per page.
- `public Prop<string> PageSizeLabel { get; set; }`: The accessible name of the group of page-size buttons.
- `public Prop<IReadOnlyList<int>> PageSizeOptions { get; set; }`: The page sizes offered as buttons before the page input; none by default. Not in Dnet.Blazor (ADR-0020).
- `public Prop<string> PageText { get; set; }`: The "Page" text.
- `public Prop<string> PaginationLabel { get; set; }`: The navigation's accessible name.
- `public Prop<string> PreviousPageLabel { get; set; }`: The previous-page button's label.
- `public int RangeZone { get; set; }`: Grid zone of the range.
- `public Prop<int> TotalItems { get; set; }`: Total items.

## IPaginator

```csharp
public interface IPaginator
```

Page arithmetic (Dnet.Blazor's `IPaginator`).

- `string GetRangeLabel(int page, int pageSize, int length)`: "1 - 5 of 20".
- `Tuple<int, int> GetRangePage(int currentPage, int pageSize, int totalItems)`: The start index and count of a page.

## Paginator

```csharp
public class Paginator : IPaginator
```

The default `IPaginator`.

- `public Paginator(DnetLocalizer localizer = null)`: Creates the paginator; the range label uses `localizer` (Spanish by default).
- `public string GetRangeLabel(int page, int pageSize, int length)`: "1 - 5 of 20".
- `public Tuple<int, int> GetRangePage(int currentPage, int pageSize, int totalItems)`: The start index and count of a page.
