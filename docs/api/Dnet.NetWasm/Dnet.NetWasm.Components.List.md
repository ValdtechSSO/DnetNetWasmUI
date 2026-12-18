# Dnet.NetWasm.Components.List

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetList<TItem>

```csharp
public sealed class DnetList<TItem> : Component
```

A searchable, sortable, pageable list with single or multiple selection, select-all, drag and drop between connected lists and click-to-transfer. Port of Dnet.Blazor's `DnetList<TItem>`.

- `public DnetList()`
- `public Prop<string> Height { get; set; }`: A fixed height of the list: a CSS length such as `"460px"` or `"60vh"`, or a number of pixels (`"460"`). With it the list keeps that height whatever the number of rows shown (a search, a last page), and the rows scroll in the room left. Empty, or a value that is not one length, leaves the list as Dnet.Blazor's: as tall as its container when that has a height, as its rows otherwise. Not in Dnet.Blazor (ADR-0030).
- `public Slot<TItem> ItemPrefixContent { get; set; }`: Content before an item's text.
- `public Slot<TItem> ItemSufixContent { get; set; }`: Content after an item's text.
- `public Prop<ICollection<TItem>> Items { get; set; }`: The items. Required; a new collection resets the list, as Dnet.Blazor does when the reference changes.
- `public string Label { get; set; }`: The search label; defaults to `ListOptions.SearchInputLabel`, then the localized "Search".
- `public Slot<TItem> ListItemContent { get; set; }`: Replaces an item's text.
- `public ListOptions<TItem> ListOptions { get; set; }`: What the list shows and allows. Read when the list is built.
- `public Action<TItem> OnCheckboxClick { get; set; }`: Raised with the item whose checkbox the user clicked.
- `public Action OnDragStart { get; set; }`: Raised when the user starts dragging items out of the list.
- `public Action<List<TItem>> OnDrop { get; set; }`: Raised with the dragged items when the user drops them from the connected list.
- `public Action<SearchModel> OnPaginationChanged { get; set; }`: Raised with the request after the user changes page (server side).
- `public Action<SearchModel> OnSearch { get; set; }`: Raised with the request after the user searches (server side).
- `public Action<List<TItem>> OnSelectionChange { get; set; }`: Raised with the selected items after the user selects or deselects one, or all.
- `public Action<SearchModel> OnSort { get; set; }`: Raised with the request after the user sorts (server side).
- `public Action<TItem> OnTransfer { get; set; }`: Raised with an item the user clicked, after its fade-out (half a second).
- `public string PlaceHolder { get; set; }`: The search placeholder; defaults to `ListOptions.SearchInputPlaceHolder`, then the localized text.
- `public bool UsePlainControl { get; set; }`: Uses a filled search field by default. Set to false for the standard transparent appearance.
- `public void SetRowData(List<TItem> data, int? totalItems = null, int? page = null)`: Replaces the rows, as Dnet.Blazor's `SetRowData`: the data a server-side search, sort or page returned, with its total and page.

## DnetListDragAndDropService<TItem>

```csharp
public class DnetListDragAndDropService<TItem>
```

Carries the dragged items between connected lists. Port of Dnet.Blazor's `DnetListDragAndDropService`.

- `public DnetListDragAndDropService()`
- `public string FromContainer { get; set; }`: The `ListOptions.ContainerName` of the list the drag started in.
- `public List<TItem> TransferData { get; set; }`: The items being dragged.
- `public void StartDrag(List<TItem> transferData, string fromContainer)`: Starts a drag.

## DnetListItem<TItem>

```csharp
public sealed class DnetListItem<TItem> : Component
```

One row of a `DnetList`: a row of its `DnetVirtualize`, whose rows are nodes. Part of the list; Dnet.Blazor writes this markup inline in the list's Virtualize.

- `public DnetListItem()`
- `public DnetList<TItem> List { get; set; }`: The list the row belongs to.
- `public RowNode<TItem> Row { get; set; }`: The row.

## ListOptions<TItem>

```csharp
public class ListOptions<TItem>
```

What a `DnetList` shows and allows. Port of Dnet.Blazor's `ListOptions`.

- `public ListOptions()`
- `public bool CheckboxSelectionColumn { get; set; }`: Shows a selection checkbox per item and a select-all checkbox in the header.
- `public string ConnectedTo { get; set; }`: The list this one accepts drops from.
- `public string ContainerName { get; set; }`: The list's name for drag and drop.
- `public double DebounceTime { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 filters after the search field's own pause).
- `public Func<TItem, bool> DisableItem { get; set; }`: Whether an item is disabled: not selectable, transferable or draggable.
- `public Func<TItem, string> DisplayValueConverter { get; set; }`: The headline of an item.
- `public bool EnablePagingination { get; set; }`: Shows a paginator in the footer (the misspelling is Dnet.Blazor's).
- `public bool EnableSearching { get; set; }`: Shows the search field.
- `public bool EnableServerSide { get; set; }`: The caller searches, sorts and pages (`OnSearch`, `OnSort`, `OnPaginationChanged`, `SetRowData`).
- `public bool EnableSorting { get; set; }`: Sorts when the header is clicked (none, ascending, descending).
- `public string HeaderText { get; set; }`: The header text; defaults to the localized "Items".
- `public float ItemSize { get; set; }`: Kept for compatibility (Dnet.Blazor does not use it; rows are not virtualized here, B-13).
- `public bool MultiSelect { get; set; }`: Whether several items can be selected.
- `public int PageSize { get; set; }`: Items per page.
- `public string SearchInputLabel { get; set; }`: The search field's label.
- `public string SearchInputPlaceHolder { get; set; }`: The search field's placeholder.
- `public Func<TItem, string> SearchValueConverter { get; set; }`: The text the search matches (case-insensitive contains).
- `public List<string> ServerSideSearchColumns { get; set; }`: The columns a server-side search filters.
- `public string ServerSideSortColumn { get; set; }`: The sort column sent with a server-side search.
- `public SortOrder ServerSideSortOrder { get; set; }`: The sort order sent with a server-side search.
- `public bool ShowFooter { get; set; }`: Shows the footer (paginator or count).
- `public bool ShowHeader { get; set; }`: Shows the header.
- `public Func<TItem, string> SortedData { get; set; }`: The text items are sorted by (ordinal comparison, as in Dnet.Blazor).
- `public Func<TItem, string> SupportTextValueConverter { get; set; }`: The supporting text of an item.

## RowNode<TItem>

```csharp
public class RowNode<TItem>
```

A row of a `DnetList` and its selection state. Port of Dnet.Blazor's List `RowNode`.

- `public RowNode()`
- `public bool IsFadingOut { get; set; }`: Whether the row is fading out after a transfer.
- `public TItem RowData { get; set; }`: The item.
- `public long RowNodeId { get; set; }`: Identifier of the row within its list.
- `public bool Selectable { get; set; }`: Whether the row can be selected.
- `public bool Selected { get; set; }`: Whether the row is selected. Ignored while not `RowNode.Selectable`.
- `public bool Show { get; set; }`: Whether the row is shown.
