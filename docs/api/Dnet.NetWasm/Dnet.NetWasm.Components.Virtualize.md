# Dnet.NetWasm.Components.Virtualize

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetVirtualize<TItem>

```csharp
public sealed class DnetVirtualize<TItem> : Component
```

Renders only the items of a list that are in view, and spacers that keep the scroll range of the rest. Port of ASP.NET Core's `Virtualize<TItem>`, which Dnet.Blazor's Select, Autocomplete and List panels use: the same parameters, item-size measurement, anchoring, `DnetVirtualize.ScrollToItemAsync` and markup (two spacers around the rows, inside the element that holds the component). The browser side is the `<dnet-virtualize>` element of `_content/Dnet.NetWasm/assets/dnet.mjs`, which the page must load: without it no item is shown.

- `public DnetVirtualize()`
- `public Prop<VirtualizeAnchorMode> AnchorMode { get; set; }`: Gets or sets the anchor mode that controls how the viewport behaves at the edges of the list when new items arrive. The default is `VirtualizeAnchorMode.Start`.
- `public Func<TItem, Node> ChildContent { get; set; }`: Gets or sets the item template for the list. See `DnetVirtualize.ItemContent`.
- `public Func<Node> EmptyContent { get; set; }`: Gets or sets the content to show when `DnetVirtualize.Items` is empty or when the `ItemsProviderResult.TotalItemCount` is zero.
- `public int InitialItemIndex { get; set; }`: Gets or sets the zero-based index of the item to scroll to on first interactive render. Applied once; to scroll later, call `DnetVirtualize.ScrollToItemAsync`. Out-of-range values are clamped. The default value, `0`, means no initial scroll.
- `public IEqualityComparer<TItem> ItemComparer { get; set; }`: Gets or sets a comparer used to detect whether items were prepended or appended when using `DnetVirtualize.ItemsProvider`. Defaults to `EqualityComparer.Default`; for classes without value equality, compare by a unique identifier. In-memory `DnetVirtualize.Items` detect prepends by object identity.
- `public Func<TItem, Node> ItemContent { get; set; }`: Gets or sets the item template for the list: one node per item (an element, or a component's `Render()`).
- `public Prop<float> ItemSize { get; set; }`: Gets the size of each item in pixels. Defaults to 50px. It seeds the estimate; rendered items are measured.
- `public Prop<ICollection<TItem>> Items { get; set; }`: Gets or sets the fixed item source. A new collection (or a getter that returns one) refreshes the list; after changing a collection in place, call `DnetVirtualize.RefreshDataAsync`.
- `public ItemsProviderDelegate<TItem> ItemsProvider { get; set; }`: Gets or sets the function providing items to the list.
- `public Prop<int> MaxItemCount { get; set; }`: Gets or sets the maximum number of items that will be rendered, even if the client reports that its viewport is large enough to show more. The default value is 100. Only a safeguard against excessive memory usage or large data loads.
- `public Prop<int> OverscanCount { get; set; }`: Gets or sets a value that determines how many additional items will be rendered before and after the visible region. This helps to reduce the frequency of rendering during scrolling. However, higher values mean that more elements will be present in the page.
- `public Func<PlaceholderContext, Node> Placeholder { get; set; }`: Gets or sets the template for items that have not yet been loaded in memory. The default reserves one item's height.
- `public string SpacerElement { get; set; }`: Gets or sets the tag name of the HTML element that will be used as the virtualization spacer. One such element will be rendered before the visible items, and one more after them, with a reserved height that controls the scroll range. The default value is "div". If you are placing the component inside an element that requires a specific child tag name, set it here: for example "tr" inside a "tbody".
- `public Task RefreshDataAsync()`: Instructs the component to re-request data from its `DnetVirtualize.ItemsProvider`, or to read `DnetVirtualize.Items` again. This is useful if external data may have changed.
- `public Task ScrollToItemAsync(int itemIndex, CancellationToken cancellationToken = null)`: Scrolls the viewport so the item at `itemIndex` is aligned to the start of the visible area.

## ItemsProviderDelegate<TItem>

```csharp
public delegate ValueTask<ItemsProviderResult<TItem>> ItemsProviderDelegate<TItem>(ItemsProviderRequest request)
```

A function that provides items to a virtualized source.

## ItemsProviderRequest

```csharp
public struct ItemsProviderRequest
```

Represents a request to an `ItemsProviderDelegate`.

- `public ItemsProviderRequest(int startIndex, int count, CancellationToken cancellationToken)`: Constructs a new `ItemsProviderRequest` instance.
- `public CancellationToken CancellationToken { get; }`: The `CancellationToken` used to relay cancellation of the request.
- `public int Count { get; }`: The requested number of items to be provided. The actual number of provided items does not need to match this value.
- `public int StartIndex { get; }`: The start index of the data segment requested.

## ItemsProviderResult<TItem>

```csharp
public struct ItemsProviderResult<TItem>
```

Represents the result of a `ItemsProviderDelegate`.

- `public ItemsProviderResult(IEnumerable<TItem> items, int totalItemCount)`: Instantiates a new `ItemsProviderResult` instance.
- `public IEnumerable<TItem> Items { get; }`: The items to provide.
- `public int TotalItemCount { get; }`: The total item count in the source generating the items provided.

## PlaceholderContext

```csharp
public struct PlaceholderContext
```

Contains context for a placeholder in a virtualized list.

- `public PlaceholderContext(int index, float size = 0)`: Constructs a new `PlaceholderContext` instance.
- `public int Index { get; }`: The item index of the placeholder.
- `public float Size { get; }`: The size of the placeholder in pixels.

## VirtualizeAnchorMode

```csharp
public enum VirtualizeAnchorMode
```

Controls how the viewport behaves at the edges of the list when new items arrive. Flags can be combined to pin both edges.

- `End = 2`: Pins the viewport to the end of the list. When the user is at or near the bottom and new items arrive at the end, the viewport auto-scrolls to show them. If the user has scrolled away, auto-scroll disengages until they return to the bottom.
- `None = 0`: No edge pinning. The viewport stays at its current scroll position regardless of item changes.
- `Start = 1`: Pins the viewport to the start of the list. When the user is at or near the top and new items arrive at the start, the viewport stays at the top showing the newest items.
