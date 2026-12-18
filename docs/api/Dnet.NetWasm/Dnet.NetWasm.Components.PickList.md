# Dnet.NetWasm.Components.PickList

Assembly `Dnet.NetWasm`. [Index](../README.md)

## PickList<TItem, TKey>

```csharp
public sealed class PickList<TItem, TKey> : Component
```

A key-based, paged multi-selection: a search field, a selection counter with "select page" and "clear", one switch per item and a paginator. Selection is a set of keys the parent owns (`PickList.SelectedKeys`), so it survives searches and page changes. Port of Dnet.Blazor's `PickList<TItem, TKey>`.

- `public PickList()`
- `public PickListSelectionFilter DefaultSelectionFilter { get; set; }`: The selection filter the list starts with when it has no `PickList.SelectionFilter` signal.
- `public Prop<string> Height { get; set; }`: A fixed height of the list: a CSS length such as `"460px"` or `"100%"`, or a number of pixels (`"460"`). With it the list keeps that height whatever the number of items shown (a search, the selection filter, a last page): the items take the room left and scroll. Empty, or a value that is not one length, leaves the height to the content. Not in Dnet.Blazor (ADR-0029); without it the markup is Dnet.Blazor's.
- `public Func<TItem, bool> IsItemDisabled { get; set; }`: Gets or sets whether the user cannot change selection for an item.
- `public Func<TItem, TKey> ItemKey { get; set; }`: Gets or sets the stable key selector for an item. Required.
- `public Slot<TItem> ItemTemplate { get; set; }`: Gets or sets the visual content of an item. Required.
- `public Prop<IReadOnlyList<TItem>> Items { get; set; }`: Gets or sets the complete local collection. It cannot be used with `PickList.ItemsProvider`.
- `public PickListItemsProvider<TItem> ItemsProvider { get; set; }`: Gets or sets the provider used for paged, server-side data.
- `public Prop<int> PageSize { get; set; }`: Gets or sets the number of visible items per page.
- `public Prop<string> SearchText { get; set; }`: Gets or sets the externally controlled search text (the initial text when the search is internal).
- `public Action<string> SearchTextChanged { get; set; }`: Raised when a controlled search text changes. Without it, search is managed internally.
- `public Func<TItem, string> SearchTextSelector { get; set; }`: Gets or sets the local-search text selector. It is required in local mode.
- `public Prop<ISet<TKey>> SelectedKeys { get; set; }`: Gets or sets the globally selected keys (a value, a signal or a function of signals).
- `public Action<ISet<TKey>> SelectedKeysChanged { get; set; }`: Raised with a new selected-key set when the user changes selection. Required.
- `public Signal<PickListSelectionFilter> SelectionFilter { get; set; }`: The selection filter, two-way: the button writes it, and the list follows it when the app writes it (with or without the button). A provider gets it in its request (`PickListItemsProviderRequest.SelectionFilter`).
- `public Action<PickListSelectionFilter> SelectionFilterChanged { get; set; }`: Raised with the new filter once per change the user makes with the button; never for the app's own.
- `public bool ShowSelectionFilter { get; set; }`: Shows a button beside "select page" that filters the list by selection: every item, the selected ones, the ones that are not, and back. Not in Dnet.Blazor (ADR-0026); without it the markup is Dnet.Blazor's.
- `public Prop<PickListStrings> Strings { get; set; }`: Gets or sets instance-specific UI strings.
- `public Task RefreshAsync(bool invalidateTotalCount = false)`: Reloads local data or the current provider window. A provider refresh always invalidates the filtered count, and may also invalidate the global count.

## PickListItemsProvider<TItem>

```csharp
public delegate ValueTask<PickListItemsProviderResult<TItem>> PickListItemsProvider<TItem>(PickListItemsProviderRequest request)
```

Loads one window of items for a `PickList`.

## PickListItemsProviderRequest

```csharp
public sealed record PickListItemsProviderRequest
```

Describes a server-side `PickList` data request.

- `public PickListItemsProviderRequest(int PageIndex, int PageSize, string SearchText, bool RequestTotalCount, bool RequestFilteredCount, CancellationToken CancellationToken)`: Describes a server-side `PickList` data request.
- `public CancellationToken CancellationToken { get; init; }`: Cancelled when a newer request replaces this one.
- `public int PageIndex { get; init; }`: The zero-based page.
- `public int PageSize { get; init; }`: The number of items per page.
- `public bool RequestFilteredCount { get; init; }`: Whether the result must carry the filtered count.
- `public bool RequestTotalCount { get; init; }`: Whether the result must carry the total count.
- `public string SearchText { get; init; }`: The search text, if any.
- `public PickListSelectionFilter SelectionFilter { get; init; }`: Which items to return by their selection; the provider reads the selected keys from the app, which owns them. The filtered count is the count after this filter and the search. Not in Dnet.Blazor (ADR-0026).

## PickListItemsProviderResult<TItem>

```csharp
public sealed record PickListItemsProviderResult<TItem>
```

A page returned by a `PickListItemsProvider`.

- `public PickListItemsProviderResult(IReadOnlyList<TItem> Items, int? TotalCount, int? FilteredCount)`: A page returned by a `PickListItemsProvider`.
- `public int? FilteredCount { get; init; }`: The number of items that match the search, when requested.
- `public IReadOnlyList<TItem> Items { get; init; }`: The page's items.
- `public int? TotalCount { get; init; }`: The number of items without the search, when requested.

## PickListSelectionFilter

```csharp
public enum PickListSelectionFilter
```

Which items a `PickList` shows by their selection. Not in Dnet.Blazor (ADR-0026).

- `All = 0`: Every item.
- `Selected = 1`: The selected items only.
- `Unselected = 2`: The items that are not selected.

## PickListStrings

```csharp
public sealed record PickListStrings
```

Text used by `PickList`. Register an instance in the app's services for an application-wide default, or set `Strings` on a component instance. Port of Dnet.Blazor's `PickListStrings`.

- `public PickListStrings()`
- `public string ClearLabel { get; init; }`: Gets the clear-selection action label.
- `public static PickListStrings Default { get; }`: Gets the default English strings.
- `public string EmptyLabel { get; init; }`: Gets the empty-list label.
- `public string FirstPageLabel { get; init; }`: Gets the accessible label for the first-page action.
- `public string LastPageLabel { get; init; }`: Gets the accessible label for the last-page action.
- `public string LoadingLabel { get; init; }`: Gets the label shown during the first provider load.
- `public string NextPageLabel { get; init; }`: Gets the accessible label for the next-page action.
- `public string NoResultsLabel { get; init; }`: Gets the no-search-results label.
- `public string OfText { get; init; }`: Gets the text displayed between page or range values and their total.
- `public string PageLabelFormat { get; init; }`: Gets the format for a numbered page label. Placeholder {0} is the one-based page number.
- `public string PageText { get; init; }`: Gets the text displayed before the current page input.
- `public string PaginationLabel { get; init; }`: Gets the accessible label for the pager.
- `public string PreviousPageLabel { get; init; }`: Gets the accessible label for the previous-page action.
- `public string SearchPlaceholder { get; init; }`: Gets the placeholder and accessible label for the search field.
- `public string SelectVisibleLabel { get; init; }`: Gets the select-current-page action label.
- `public string SelectedLabel { get; init; }`: Gets the selected-items counter label.
- `public string SelectionFilterAllLabel { get; init; }`: Gets the selection filter's label while every item is shown. Not in Dnet.Blazor (ADR-0026): the control texts have no entry for the three filter labels, so their defaults are put together from texts that exist; give your own.
- `public string SelectionFilterSelectedLabel { get; init; }`: Gets the selection filter's label while only the selected items are shown.
- `public string SelectionFilterUnselectedLabel { get; init; }`: Gets the selection filter's label while only the items that are not selected are shown.
