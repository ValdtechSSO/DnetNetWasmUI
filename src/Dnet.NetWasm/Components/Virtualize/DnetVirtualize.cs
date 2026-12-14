// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Port of ASP.NET Core 11.0.0's Virtualize<TItem> (src/Components/Web/src/Virtualization/Virtualize.cs) to NetWasm.UI (ADR-0016).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Virtualize;

/// <summary>
/// Renders only the items of a list that are in view, and spacers that keep the scroll range of the rest. Port of ASP.NET Core's
/// <c>Virtualize&lt;TItem&gt;</c>, which Dnet.Blazor's Select, Autocomplete and List panels use: the same parameters, item-size
/// measurement, anchoring, <see cref="ScrollToItemAsync"/> and markup (two spacers around the rows, inside the element that holds
/// the component). The browser side is the <c>&lt;dnet-virtualize&gt;</c> element of <c>_content/Dnet.NetWasm/assets/dnet.mjs</c>,
/// which the page must load: without it no item is shown.
/// </summary>
/// <remarks>
/// A row is one node: <see cref="ItemContent"/> returns an element, or a component's <c>Render()</c>, as a NetWasm.UI keyed list's
/// rows do (Blazor's <c>RenderFragment&lt;TItem&gt;</c> may render several). Rows are kept per item index while they stay in the window.
/// </remarks>
/// <typeparam name="TItem">The type of the items being rendered.</typeparam>
public sealed partial class DnetVirtualize<TItem>
{
    private readonly Signal<int> version = new(0);
    private readonly Dictionary<int, TaskCompletionSource<ViewportFillDirection?>> pendingAlignments = new();
    private readonly Dictionary<int, TaskCompletionSource<bool[]>> pendingFollowQueries = new();
    private readonly InitialIndexState initialIndex = new();

    internal bool CanScroll => jsInitialized && !disposed;

    private bool jsInitialized;
    private bool disposed;
    private int requestSeq;
    private int renderSeq;
    private int itemsBefore;
    private int visibleItemCapacity;

    // If the client reports a viewport so large that it could show more than MaxItemCount items, we keep track of the "unused"
    // capacity: the blank space to leave at the bottom of the viewport, so the bottom spacer does not stay visible forever.
    private int unusedItemCapacity;
    private int itemCount;
    private int loadedItemsStartIndex;
    private int lastRenderedItemCount;
    private int lastRenderedPlaceholderCount;
    private float itemSize;
    private float lastSetItemSize;
    private IEnumerable<TItem>? loadedItems;
    private TItem? previousFirstLoadedItem;
    private int previousFirstLoadedItemIndex = -1;
    private TItem? previousLastLoadedItem;
    private int previousLastLoadedItemIndex = -1;
    private CancellationTokenSource? refreshCts;
    private CancellationTokenSource? currentScrollCts;
    private TaskCompletionSource<bool>? nextRenderTcs;
    private bool skipNextDistributionRefresh;
    private Exception? refreshException;
    private ItemsProviderDelegate<TItem> itemsProvider = null!;
    private ItemsProviderDelegate<TItem> defaultItemsProvider = null!;
    private Func<TItem, Node>? itemTemplate;
    private Func<PlaceholderContext, Node> placeholder = null!;
    private bool loading;
    private float totalMeasuredHeight;
    private int measuredItemCount;
    private bool pendingScrollToBottom;
    private VirtualizeAnchorMode lastRenderedAnchorMode;

    // When true, the next render tells the browser to restore the anchor snapshot so the viewport stays stable after a prepend or append.
    private bool pendingAnchorRestore;
    private bool deferAnchorRestoreClear;

    private bool CanDetectPrepend => previousFirstLoadedItem is not null;

    /// <summary>Gets or sets the item template for the list. See <see cref="ItemContent"/>.</summary>
    public Func<TItem, Node>? ChildContent { get; set; }

    /// <summary>Gets or sets the item template for the list: one node per item (an element, or a component's <c>Render()</c>).</summary>
    public Func<TItem, Node>? ItemContent { get; set; }

    /// <summary>Gets or sets the template for items that have not yet been loaded in memory. The default reserves one item's height.</summary>
    public Func<PlaceholderContext, Node>? Placeholder { get; set; }

    /// <summary>
    /// Gets or sets the content to show when <see cref="Items"/> is empty or when the <see cref="ItemsProviderResult{TItem}.TotalItemCount"/> is zero.
    /// </summary>
    public Func<Node>? EmptyContent { get; set; }

    /// <summary>Gets the size of each item in pixels. Defaults to 50px. It seeds the estimate; rendered items are measured.</summary>
    public Prop<float> ItemSize { get; set; } = 50f;

    /// <summary>Gets or sets the function providing items to the list.</summary>
    public ItemsProviderDelegate<TItem>? ItemsProvider { get; set; }

    /// <summary>
    /// Gets or sets the fixed item source. A new collection (or a getter that returns one) refreshes the list; after changing a collection
    /// in place, call <see cref="RefreshDataAsync"/>.
    /// </summary>
    public Prop<ICollection<TItem>?> Items { get; set; } = new((ICollection<TItem>?)null);

    /// <summary>
    /// Gets or sets a value that determines how many additional items will be rendered before and after the visible region. This helps
    /// to reduce the frequency of rendering during scrolling. However, higher values mean that more elements will be present in the page.
    /// </summary>
    public Prop<int> OverscanCount { get; set; } = 15;

    /// <summary>
    /// Gets or sets the tag name of the HTML element that will be used as the virtualization spacer. One such element will be rendered
    /// before the visible items, and one more after them, with a reserved height that controls the scroll range. The default value is
    /// "div". If you are placing the component inside an element that requires a specific child tag name, set it here: for example "tr"
    /// inside a "tbody".
    /// </summary>
    public string SpacerElement { get; set; } = "div";

    /// <summary>
    /// Gets or sets the maximum number of items that will be rendered, even if the client reports that its viewport is large enough to
    /// show more. The default value is 100. Only a safeguard against excessive memory usage or large data loads.
    /// </summary>
    public Prop<int> MaxItemCount { get; set; } = 100;

    /// <summary>
    /// Gets or sets the anchor mode that controls how the viewport behaves at the edges of the list when new items arrive. The default is
    /// <see cref="VirtualizeAnchorMode.Start"/>.
    /// </summary>
    public Prop<VirtualizeAnchorMode> AnchorMode { get; set; } = VirtualizeAnchorMode.Start;

    /// <summary>
    /// Gets or sets a comparer used to detect whether items were prepended or appended when using <see cref="ItemsProvider"/>. Defaults to
    /// <see cref="EqualityComparer{T}.Default"/>; for classes without value equality, compare by a unique identifier. In-memory
    /// <see cref="Items"/> detect prepends by object identity.
    /// </summary>
    public IEqualityComparer<TItem> ItemComparer { get; set; } = EqualityComparer<TItem>.Default;

    /// <summary>
    /// Gets or sets the zero-based index of the item to scroll to on first interactive render. Applied once; to scroll later, call
    /// <see cref="ScrollToItemAsync"/>. Out-of-range values are clamped. The default value, <c>0</c>, means no initial scroll.
    /// </summary>
    public int InitialItemIndex { get; set; }

    /// <summary>
    /// Instructs the component to re-request data from its <see cref="ItemsProvider"/>, or to read <see cref="Items"/> again. This is useful
    /// if external data may have changed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the completion of the operation.</returns>
    public async Task RefreshDataAsync()
    {
        totalMeasuredHeight = 0;
        measuredItemCount = 0;
        await RefreshDataCoreAsync(renderOnSuccess: true, CancellationToken.None, prefetchForPotentialPrepend: true);
    }

    /// <summary>Scrolls the viewport so the item at <paramref name="itemIndex"/> is aligned to the start of the visible area.</summary>
    /// <remarks>Each call cancels any previously-running call (last call wins).</remarks>
    /// <param name="itemIndex">The zero-based index of the item to scroll to.</param>
    /// <param name="cancellationToken">A token that lets the caller request cancellation.</param>
    /// <returns>
    /// A <see cref="Task"/> that completes when the target is aligned or superseded by another call, or faults with
    /// <see cref="OperationCanceledException"/> if <paramref name="cancellationToken"/> is cancelled.
    /// </returns>
    public Task ScrollToItemAsync(int itemIndex, CancellationToken cancellationToken = default)
    {
        if (!jsInitialized)
        {
            // Throw synchronously so misuse is reported on the call site, not on the Task.
            throw new InvalidOperationException(
                "ScrollToItemAsync cannot be called before the DnetVirtualize has been initialized in the browser. " +
                "Use the InitialItemIndex parameter to set the initial scroll position.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }

        initialIndex.Abort();
        return ScrollToItemAsyncCore(itemIndex, cancellationToken);
    }

    partial void OnInit()
    {
        defaultItemsProvider = DefaultItemsProvider;

        // OnParametersSet: runs while building and whenever a parameter's signals change, then renders.
        var first = true;
        new Effect(() =>
        {
            var size = ItemSize.Value;
            var items = Items.Value;
            _ = OverscanCount.Value;
            _ = MaxItemCount.Value;
            _ = AnchorMode.Value;
            OnParametersSet(size, items);
            if (first)
            {
                first = false;
                return;
            }

            // Inside the effect's own run: a plain write, not a nested batch.
            Rerender(batch: false);
        });

        OnCleanup(Release);
    }

    private void OnParametersSet(float size, ICollection<TItem>? items)
    {
        if (size <= 0)
        {
            throw new InvalidOperationException($"{GetType()} requires a positive value for parameter 'ItemSize'.");
        }

        if (itemSize <= 0)
        {
            itemSize = size;
        }

        // Without this reset, visibleItemCapacity is under/over-estimated after a size change.
        if (lastSetItemSize != size)
        {
            lastSetItemSize = size;
            totalMeasuredHeight = 0;
            measuredItemCount = 0;
        }

        if (initialIndex.Phase == InitialIndexPhase.None && InitialItemIndex > 0)
        {
            MoveWindowToContain(InitialItemIndex);
        }

        if (ItemsProvider != null)
        {
            if (items != null)
            {
                throw new InvalidOperationException(
                    $"{GetType()} can only accept one item source from its parameters. Do not supply both 'Items' and 'ItemsProvider'.");
            }

            itemsProvider = ItemsProvider;
        }
        else if (items != null)
        {
            itemsProvider = defaultItemsProvider;

            // A fixed set of in-memory data costs nothing to re-query on each cycle (it completes synchronously).
            _ = RefreshDataCoreAsync(renderOnSuccess: false, CancellationToken.None);
        }
        else
        {
            throw new InvalidOperationException(
                $"{GetType()} requires either the 'Items' or 'ItemsProvider' parameters to be specified and non-null.");
        }

        itemTemplate = ItemContent ?? ChildContent;
        placeholder = Placeholder ?? DefaultPlaceholder;
    }

    // Blazor's re-render request: a new render of the window and spacers, then OnAfterRenderAsync's JS part.
    private void Rerender(bool batch = true)
    {
        if (disposed)
        {
            return;
        }

        // Peek: inside an effect, reading Value would subscribe it to the signal it writes.
        if (batch)
        {
            Scheduler.Batch(() => version.Value = version.Peek() + 1);
        }
        else
        {
            version.Value = version.Peek() + 1;
        }

        AfterRender();
    }

    private void AfterRender()
    {
        if (!jsInitialized || disposed)
        {
            return;
        }

        var scrollToBottom = pendingScrollToBottom;
        if (scrollToBottom)
        {
            pendingScrollToBottom = false;
        }

        var anchorMode = AnchorMode.Value;
        var anchorModeChanged = lastRenderedAnchorMode != anchorMode;
        lastRenderedAnchorMode = anchorMode;

        // If a mutation captured an anchor snapshot, restore it to keep the same row at the same viewport offset. Skip while a
        // ScrollToItemAsync is in flight: we are intentionally moving the viewport.
        var shouldRestore = pendingAnchorRestore && !pendingScrollToBottom && currentScrollCts is null;
        var deferClear = shouldRestore
            && (anchorMode == VirtualizeAnchorMode.None
                || anchorMode == VirtualizeAnchorMode.End
                || ((anchorMode & VirtualizeAnchorMode.Start) != 0 && deferAnchorRestoreClear));
        if (!deferClear)
        {
            pendingAnchorRestore = false;
            deferAnchorRestoreClear = false;
        }

        var seq = ++renderSeq;
        host.Call("refresh", seq.ToString(CultureInfo.InvariantCulture), loading ? "1" : "0", scrollToBottom ? "1" : "0",
            anchorModeChanged ? ((int)anchorMode).ToString(CultureInfo.InvariantCulture) : string.Empty, shouldRestore ? "1" : "0");
    }

    // The browser applied a refresh: the rest of OnAfterRenderAsync.
    private void AfterRenderApplied()
    {
        pendingAnchorRestore = false;
        deferAnchorRestoreClear = false;
        RenderCommitted();
        _ = ApplyInitialIndexAsync();
    }

    // Wait until the loaded slice matches the window; earlier renders measure stale DOM.
    private void RenderCommitted()
    {
        var pending = nextRenderTcs;
        if (pending is not null && loadedItemsStartIndex == itemsBefore && (lastRenderedItemCount > 0 || itemCount == 0))
        {
            nextRenderTcs = null;
            pending.TrySetResult(true);
        }
    }

    private async Task ApplyInitialIndexAsync()
    {
        try
        {
            // Apply InitialItemIndex once: drive the first fetch via ScrollToItemAsync rather than letting the spacer observer fire
            // at scrollTop=0 and reset the window to index 0.
            if (initialIndex.Phase == InitialIndexPhase.None && jsInitialized)
            {
                if (InitialItemIndex > 0)
                {
                    initialIndex.BeginFillingViewport(itemSize);
                    await ScrollToItemAsyncCore(InitialItemIndex, CancellationToken.None);
                }
                else if (itemCount > 0)
                {
                    initialIndex.Complete();
                }
            }

            if (jsInitialized
                && !loading
                && loadedItemsStartIndex == itemsBefore
                && lastRenderedItemCount > 0
                && lastRenderedPlaceholderCount == 0
                && initialIndex.IsPositioning)
            {
                var fillDirection = await AlignToTargetAsync(InitialItemIndex, CancellationToken.None);
                var finalAlignmentUnavailable = fillDirection is null && initialIndex.Phase == InitialIndexPhase.ApplyingMeasuredGeometry;
                if (finalAlignmentUnavailable)
                {
                    initialIndex.Abort();
                    return;
                }

                UpdateWindowFromViewport(fillDirection, visibleItemCapacity, unusedItemCapacity);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    // The template's content: the spacers around the window's rows, as Virtualize's BuildRenderTree writes them.
    private Fragment Body() => new Slot(() => Spread(
        El(SpacerElement,
            Attr("data-dnet-virtualize-reserved-height", () => { _ = version.Value; return GetSpacerHeightPx(itemsBefore); }),
            Attr("aria-hidden", "true")),
        Each(Window, row => row.Index, RenderRow),
        When(() => { _ = version.Value; return ShowEmptyContent(); }, () => EmptyContent!()),
        El(SpacerElement,
            Attr("aria-hidden", "true"),
            Attr("data-dnet-virtualize-reserved-height", () =>
            {
                _ = version.Value;
                return GetSpacerHeightPx(Math.Max(0, itemCount - visibleItemCapacity - itemsBefore));
            }),
            Attr("data-dnet-virtualize-loop-breaker-transform", () =>
            {
                _ = version.Value;
                return unusedItemCapacity != 0 ? GetSpacerHeightPx(unusedItemCapacity) : null!;
            }))));

    private bool ShowEmptyContent() => loadedItems != null && !loading && itemCount == 0 && EmptyContent != null;

    private readonly record struct Row(int Index, bool IsPlaceholder, float Size, TItem? Item);

    private Node RenderRow(Row row) =>
        row.IsPlaceholder ? placeholder(new PlaceholderContext(row.Index, row.Size)) : itemTemplate!(row.Item!);

    // Virtualize's BuildRenderTree: the rows between the spacers.
    private IReadOnlyList<Row> Window()
    {
        _ = version.Value;
        if (refreshException != null)
        {
            var oldRefreshException = refreshException;
            refreshException = null;
            throw oldRefreshException;
        }

        var rows = new List<Row>();
        var lastItemIndex = Math.Min(itemsBefore + visibleItemCapacity, itemCount);
        var renderIndex = itemsBefore;
        var placeholdersBeforeCount = Math.Min(loadedItemsStartIndex, lastItemIndex);

        // Placeholders before the loaded items.
        for (; renderIndex < placeholdersBeforeCount; renderIndex++)
        {
            rows.Add(new Row(renderIndex, true, itemSize, default));
        }

        lastRenderedItemCount = 0;

        if (!ShowEmptyContent() && loadedItems != null && itemTemplate != null)
        {
            var itemsToShow = loadedItems
                .Skip(itemsBefore - loadedItemsStartIndex)
                .Take(lastItemIndex - loadedItemsStartIndex);

            var isFirstRenderedItem = true;
            foreach (var item in itemsToShow)
            {
                rows.Add(new Row(renderIndex + lastRenderedItemCount, false, 0f, item));
                lastRenderedItemCount++;

                if (isFirstRenderedItem && itemsProvider != defaultItemsProvider)
                {
                    previousFirstLoadedItem = item;
                    previousFirstLoadedItemIndex = renderIndex;
                    isFirstRenderedItem = false;
                }

                if (itemsProvider != defaultItemsProvider)
                {
                    previousLastLoadedItem = item;
                    previousLastLoadedItemIndex = renderIndex + lastRenderedItemCount - 1;
                }
            }

            renderIndex += lastRenderedItemCount;
        }

        lastRenderedPlaceholderCount = Math.Max(0, lastItemIndex - itemsBefore - lastRenderedItemCount);

        // Placeholders after the loaded items.
        for (; renderIndex < lastItemIndex; renderIndex++)
        {
            rows.Add(new Row(renderIndex, true, itemSize, default));
        }

        return rows;
    }

    private string GetSpacerHeightPx(int count) => (count * GetItemHeight()).ToString(CultureInfo.InvariantCulture);

    private float GetItemHeight() => initialIndex.IsPositioning ? initialIndex.SpacerItemSize : GetMeasuredItemHeight();

    private float GetMeasuredItemHeight() => measuredItemCount > 0 ? totalMeasuredHeight / measuredItemCount : itemSize;

    private Node DefaultPlaceholder(PlaceholderContext context) =>
        Div(Attr("data-dnet-virtualize-reserved-height", GetSpacerHeightPx(1)));

    // Messages of the <dnet-virtualize> element.
    private void Message(DomEvent e)
    {
        var parts = (e.Value ?? string.Empty).Split('|');
        switch (parts[0])
        {
            case "ready":
                Initialize();
                break;
            case "spacer" when parts.Length == 6:
                var spacerSize = ParseFloat(parts[2]);
                var spacerSeparation = ParseFloat(parts[3]);
                var containerSize = ParseFloat(parts[4]);
                var reason = (SpacerVisibilityReason)int.Parse(parts[5], CultureInfo.InvariantCulture);
                if (parts[1] == "before") OnBeforeSpacerVisible(spacerSize, spacerSeparation, containerSize, reason);
                else OnAfterSpacerVisible(spacerSize, spacerSeparation, containerSize, reason);
                break;
            case "rendered":
                AfterRenderApplied();
                break;
            case "aligned" when parts.Length == 3:
                Complete(pendingAlignments, int.Parse(parts[1], CultureInfo.InvariantCulture),
                    parts[2].Length == 0 ? null : (ViewportFillDirection?)int.Parse(parts[2], CultureInfo.InvariantCulture));
                break;
            case "following" when parts.Length == 4:
                Complete(pendingFollowQueries, int.Parse(parts[1], CultureInfo.InvariantCulture), new[] { parts[2] == "1", parts[3] == "1" });
                break;
        }
    }

    private static float ParseFloat(string text) => float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static void Complete<T>(Dictionary<int, TaskCompletionSource<T>> pending, int seq, T result)
    {
        if (pending.TryGetValue(seq, out var completion))
        {
            pending.Remove(seq);
            completion.TrySetResult(result);
        }
    }

    // OnAfterRenderAsync(firstRender): the element is in the page.
    private void Initialize()
    {
        if (jsInitialized || disposed)
        {
            return;
        }

        jsInitialized = true;
        lastRenderedAnchorMode = AnchorMode.Value;
        host.Call("init", ((int)lastRenderedAnchorMode).ToString(CultureInfo.InvariantCulture));
        RenderCommitted();
        _ = ApplyInitialIndexAsync();
    }

    private Task<ViewportFillDirection?> AlignToItemAsync(int localIndex, CancellationToken cancellationToken)
    {
        if (!jsInitialized || disposed)
        {
            return Task.FromResult<ViewportFillDirection?>(null);
        }

        var seq = ++requestSeq;
        var completion = new TaskCompletionSource<ViewportFillDirection?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingAlignments[seq] = completion;
        host.Call("align", seq.ToString(CultureInfo.InvariantCulture), localIndex.ToString(CultureInfo.InvariantCulture));
        return WithCancellation(completion.Task, cancellationToken);
    }

    private async Task<bool> IsFollowingAsync(bool bottom)
    {
        if (!jsInitialized || disposed)
        {
            return false;
        }

        var seq = ++requestSeq;
        var completion = new TaskCompletionSource<bool[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingFollowQueries[seq] = completion;
        host.Call("following", seq.ToString(CultureInfo.InvariantCulture));
        var result = await completion.Task;
        return bottom ? result[1] : result[0];
    }

    private static async Task<T> WithCancellation<T>(Task<T> task, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
        {
            return await task;
        }

        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
        {
            if (await Task.WhenAny(task, cancelled.Task) != task)
            {
                throw new OperationCanceledException(cancellationToken);
            }
        }

        return await task;
    }

    private async Task ScrollToItemAsyncCore(int itemIndex, CancellationToken cancellationToken)
    {
        // Cancel-and-switch (last call wins); the finally block guards cleanup by reference.
        currentScrollCts?.Cancel();

        var ourCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        currentScrollCts = ourCts;
        var token = ourCts.Token;
        ViewportFillDirection? fillDirection = null;

        if (jsInitialized)
        {
            host.Call("beginProgrammaticScroll");
        }

        try
        {
            token.ThrowIfCancellationRequested();
            var refetchRequired = MoveWindowToContain(itemIndex);
            await EnsureRenderCommittedAsync(refetchRequired, token);
            fillDirection = await AlignToTargetAsync(itemIndex, token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Ignore exceptions caused by cancellations.
        }
        finally
        {
            // Only the current owner clears shared state; orphaned operations leave it alone.
            if (ReferenceEquals(currentScrollCts, ourCts))
            {
                currentScrollCts = null;
            }

            ourCts.Dispose();
        }

        UpdateWindowFromViewport(fillDirection, visibleItemCapacity, unusedItemCapacity);
    }

    private bool MoveWindowToContain(int itemIndex)
    {
        var overscan = OverscanCount.Value;
        var clamped = ClampToItemRange(itemIndex);
        // A key press can arrive after ready but before the first spacer measurement. The
        // existing slice then has zero capacity, even if its start index already matches.
        var firstWindow = visibleItemCapacity <= 0;
        var capacity = firstWindow ? overscan * 2 + 1 : visibleItemCapacity;
        var desiredItemsBefore = Math.Max(0, clamped - overscan);
        if (itemCount > 0 && desiredItemsBefore + capacity > itemCount)
        {
            desiredItemsBefore = Math.Max(0, itemCount - capacity);
        }

        var windowChanged = desiredItemsBefore != itemsBefore;
        if (firstWindow)
        {
            // Seed capacity when called before any spacer-observer feedback so the refresh asks for a meaningful slice.
            visibleItemCapacity = capacity;
        }

        if (windowChanged)
        {
            itemsBefore = desiredItemsBefore;
            skipNextDistributionRefresh = false;
        }

        var alreadyLoadedForWindow = loadedItems is not null && loadedItemsStartIndex == itemsBefore;
        return firstWindow || windowChanged || !alreadyLoadedForWindow;
    }

    private async Task EnsureRenderCommittedAsync(bool refetchRequired, CancellationToken token)
    {
        // Set up the signal BEFORE any render.
        var renderCommitTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        nextRenderTcs = renderCommitTcs;
        using var renderReg = token.Register(static state => ((TaskCompletionSource<bool>)state!).TrySetCanceled(), renderCommitTcs);

        if (refetchRequired)
        {
            await RefreshDataCoreAsync(renderOnSuccess: true, token);
            token.ThrowIfCancellationRequested();
        }
        else
        {
            // Window already loaded: trigger one render so we can wait for the DOM to reflect it.
            Rerender();
        }

        // The rendered acknowledgement signals once the rendered slice matches our window, so one await is enough.
        await renderCommitTcs.Task;
        token.ThrowIfCancellationRequested();
    }

    private async Task<ViewportFillDirection?> AlignToTargetAsync(int itemIndex, CancellationToken token)
    {
        // Re-clamp in case itemCount shifted during the fetch.
        var localIndex = ClampToItemRange(itemIndex) - itemsBefore;
        if (localIndex < 0 || localIndex >= visibleItemCapacity || lastRenderedItemCount == 0)
        {
            // Window doesn't contain the target (e.g., empty provider result): bail cleanly.
            return null;
        }

        if (!jsInitialized)
        {
            return null;
        }

        return await AlignToItemAsync(localIndex, token);
    }

    private int ClampToItemRange(int requested)
    {
        if (itemCount <= 0)
        {
            return Math.Max(0, requested);
        }

        if (requested < 0)
        {
            return 0;
        }

        return requested >= itemCount ? itemCount - 1 : requested;
    }

    private void UpdateItemSizeFromRenderedContent(float spacerSize, float spacerSeparation, float containerSize)
    {
        if (initialIndex.Phase != InitialIndexPhase.FillingViewport)
        {
            return;
        }

        CalculateItemDistribution(spacerSize, spacerSeparation, containerSize, out _, out _, out _);
    }

    private void CancelInFlightScrollForUserInteraction()
    {
        initialIndex.Abort();
        if (currentScrollCts is not null)
        {
            currentScrollCts.Cancel();
            currentScrollCts = null;
            refreshCts?.Cancel();
        }
    }

    private void OnBeforeSpacerVisible(float spacerSize, float spacerSeparation, float containerSize, SpacerVisibilityReason reason)
    {
        if (reason == SpacerVisibilityReason.RenderedContentMeasurement)
        {
            UpdateItemSizeFromRenderedContent(spacerSize, spacerSeparation, containerSize);
            return;
        }

        if (pendingAnchorRestore)
        {
            return;
        }

        if (initialIndex.Phase == InitialIndexPhase.None && InitialItemIndex > 0)
        {
            return;
        }

        switch (reason)
        {
            case SpacerVisibilityReason.ProgrammaticScroll:
                return;
            case SpacerVisibilityReason.UserScroll:
                CancelInFlightScrollForUserInteraction();
                break;
            case SpacerVisibilityReason.ViewportFill:
                // A fill callback while our own scroll is in flight is a side effect of that scroll: acting on it would move the target.
                if (currentScrollCts is not null || initialIndex.Phase == InitialIndexPhase.ApplyingMeasuredGeometry)
                {
                    return;
                }

                break;
        }

        CalculateItemDistribution(spacerSize, spacerSeparation, containerSize, out var newItemsBefore, out var newCapacity, out var newUnused);

        if (initialIndex.IsPositioning)
        {
            UpdateWindowFromViewport(ViewportFillDirection.Before, newCapacity, newUnused);
            return;
        }

        // Slide window up by at least one if spacer is visible but position unchanged.
        if (lastRenderedItemCount > 0 && newItemsBefore == itemsBefore && newItemsBefore > 0)
        {
            newItemsBefore--;
        }

        UpdateItemDistribution(newItemsBefore, newCapacity, newUnused);
    }

    private void OnAfterSpacerVisible(float spacerSize, float spacerSeparation, float containerSize, SpacerVisibilityReason reason)
    {
        if (reason == SpacerVisibilityReason.RenderedContentMeasurement)
        {
            UpdateItemSizeFromRenderedContent(spacerSize, spacerSeparation, containerSize);
            return;
        }

        if (pendingAnchorRestore || reason == SpacerVisibilityReason.ProgrammaticScroll)
        {
            return;
        }

        if (reason == SpacerVisibilityReason.UserScroll)
        {
            CancelInFlightScrollForUserInteraction();
        }
        else if (reason == SpacerVisibilityReason.ViewportFill
            && (currentScrollCts is not null || initialIndex.Phase == InitialIndexPhase.ApplyingMeasuredGeometry))
        {
            // Bottom-spacer fill while our own scroll is in flight: the real fill runs once the scroll completes.
            return;
        }

        var hadNewMeasurements = CalculateItemDistribution(spacerSize, spacerSeparation, containerSize, out var itemsAfter, out var newCapacity, out var newUnused);

        if (initialIndex.IsPositioning)
        {
            UpdateWindowFromViewport(ViewportFillDirection.After, newCapacity, newUnused);
            return;
        }

        var newItemsBefore = Math.Max(0, itemCount - itemsAfter - newCapacity);

        // Slide window down by at least one if spacer is visible but position unchanged.
        if (lastRenderedItemCount > 0 && newItemsBefore == itemsBefore && newItemsBefore < itemCount - newCapacity)
        {
            newItemsBefore++;
        }

        // Track whether the viewport is at the bottom of the list. In End mode, keep scrolling to bottom while measurements converge.
        if (itemsAfter == 0 && hadNewMeasurements && (AnchorMode.Value & VirtualizeAnchorMode.End) != 0)
        {
            pendingScrollToBottom = true;
            pendingAnchorRestore = false;
        }

        UpdateItemDistribution(newItemsBefore, newCapacity, newUnused);
    }

    private void UpdateWindowFromViewport(ViewportFillDirection? fillDirection, int capacity, int unused)
    {
        if (fillDirection == ViewportFillDirection.Covered)
        {
            if (initialIndex.IsPositioning && lastRenderedPlaceholderCount == 0)
            {
                AdvanceInitialIndexPhase();
            }

            return;
        }

        if (fillDirection is null)
        {
            return;
        }

        var maximumCapacity = Math.Min(GetMaximumItemCapacity(), itemCount);
        var doubledCapacity = (long)Math.Max(1, visibleItemCapacity) * 2;
        var desiredCapacity = (int)Math.Min(Math.Max((long)capacity, doubledCapacity), maximumCapacity);
        var availableItems = fillDirection == ViewportFillDirection.Before
            ? itemsBefore
            : Math.Max(0, itemCount - itemsBefore - visibleItemCapacity);
        var addedItems = Math.Min(Math.Max(0, desiredCapacity - visibleItemCapacity), availableItems);

        if (addedItems > 0 || unused != unusedItemCapacity)
        {
            skipNextDistributionRefresh = false;
            UpdateItemDistribution(
                fillDirection == ViewportFillDirection.Before ? itemsBefore - addedItems : itemsBefore,
                visibleItemCapacity + addedItems,
                unused);
        }
        else if (initialIndex.IsPositioning && !loading)
        {
            AdvanceInitialIndexPhase();
        }
    }

    private void AdvanceInitialIndexPhase()
    {
        if (initialIndex.Phase == InitialIndexPhase.FillingViewport)
        {
            if (lastRenderedItemCount == 0 || lastRenderedPlaceholderCount > 0)
            {
                initialIndex.Complete();
                return;
            }

            initialIndex.BeginApplyingMeasuredGeometry(GetMeasuredItemHeight());
            Rerender();
        }
        else
        {
            initialIndex.Complete();
        }
    }

    private float GetEffectiveItemSizeForStaleSpacer()
    {
        var effectiveItemSize = GetItemHeight();
        if (effectiveItemSize <= 0 || float.IsNaN(effectiveItemSize) || float.IsInfinity(effectiveItemSize))
        {
            effectiveItemSize = itemSize > 0 ? itemSize : ItemSize.Value;
        }

        return effectiveItemSize;
    }

    private bool AccumulateMeasurement(float spacerSeparation)
    {
        // Accumulate item height measurements only when no placeholders are rendered, so the separation is the real items' height.
        if (lastRenderedItemCount <= 0 || lastRenderedPlaceholderCount > 0 || spacerSeparation <= 0)
        {
            return false;
        }

        totalMeasuredHeight += spacerSeparation;
        measuredItemCount += lastRenderedItemCount;
        return true;
    }

    private void RecalibrateItemSize(float spacerSeparation)
    {
        if (lastRenderedItemCount > 0)
        {
            itemSize = (spacerSeparation - (lastRenderedPlaceholderCount * itemSize)) / lastRenderedItemCount;
        }

        if (itemSize <= 0)
        {
            // Something unusual occurred, likely a misuse: reset to the user-provided item size.
            itemSize = ItemSize.Value;
        }
    }

    private bool CalculateItemDistribution(float spacerSize, float spacerSeparation, float containerSize,
        out int itemsInSpacer, out int capacity, out int unused)
    {
        var hadNewMeasurements = AccumulateMeasurement(spacerSeparation);
        RecalibrateItemSize(spacerSeparation);
        var effectiveItemSize = GetEffectiveItemSizeForStaleSpacer();
        var overscan = OverscanCount.Value;
        var maxItemCount = GetMaximumItemCapacity();

        itemsInSpacer = Math.Max(0, (int)Math.Floor(spacerSize / effectiveItemSize) - overscan);
        capacity = (int)Math.Ceiling(containerSize / effectiveItemSize) + 2 * overscan;
        unused = Math.Max(0, capacity - maxItemCount);
        capacity -= unused;

        return hadNewMeasurements;
    }

    // Counts OverscanCount as used capacity, so a very low MaxItemCount cannot cause an infinite loading loop.
    private int GetMaximumItemCapacity() => (int)Math.Min((long)MaxItemCount.Value + (long)OverscanCount.Value * 2, int.MaxValue);

    private int GetItemsProviderRequestCount(bool prefetchForPotentialPrepend)
    {
        var anchorMode = AnchorMode.Value;
        var isAtLoadedTail = itemCount > 0 && itemsBefore + visibleItemCapacity >= itemCount;
        var shouldPrefetchForPrepend = prefetchForPotentialPrepend && (anchorMode & VirtualizeAnchorMode.Start) != 0 && CanDetectPrepend;
        if (itemsProvider != defaultItemsProvider
            && (shouldPrefetchForPrepend || ((anchorMode & VirtualizeAnchorMode.End) != 0 && isAtLoadedTail)))
        {
            // A bounded look-ahead lets small prepends/appends reuse this result when shifting the rendered window.
            return (int)Math.Min((long)GetMaximumItemCapacity(), (long)visibleItemCapacity + Math.Max(1, OverscanCount.Value));
        }

        return visibleItemCapacity;
    }

    private void UpdateItemDistribution(int newItemsBefore, int newCapacity, int newUnused)
    {
        // If the item count just changed to a lower number and we're scrolled past the end of the new set, clamp.
        if (newItemsBefore + newCapacity > itemCount)
        {
            newItemsBefore = Math.Max(0, itemCount - newCapacity);
        }

        // If anything about the offset changed, re-render.
        if (newItemsBefore != itemsBefore || newCapacity != visibleItemCapacity || newUnused != unusedItemCapacity)
        {
            itemsBefore = newItemsBefore;
            visibleItemCapacity = newCapacity;
            unusedItemCapacity = newUnused;

            // After a successful data load the measurement cycle re-triggers with refined measurements: skip that one redundant
            // provider call, except at the end of the list, where refined capacity may reveal that more items are needed.
            var skipRefresh = skipNextDistributionRefresh
                && loadedItems != null
                && loadedItemsStartIndex == itemsBefore
                && itemsBefore + newCapacity < itemCount;
            skipNextDistributionRefresh = false;

            if (skipRefresh)
            {
                Rerender();
            }
            else
            {
                var refreshTask = RefreshDataCoreAsync(renderOnSuccess: true, CancellationToken.None);

                if (!refreshTask.IsCompleted)
                {
                    Rerender();
                }
            }
        }
    }

    private async ValueTask RefreshDataCoreAsync(bool renderOnSuccess, CancellationToken ownerCancellationToken, bool prefetchForPotentialPrepend = false)
    {
        refreshCts?.Cancel();
        CancellationTokenSource? ownCts = null;
        CancellationToken cancellationToken;

        if (itemsProvider == defaultItemsProvider)
        {
            // The default provider (a fixed Items collection) completes synchronously: no CancellationTokenSource needed.
            refreshCts = null;
            cancellationToken = ownerCancellationToken;
        }
        else
        {
            ownCts = ownerCancellationToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(ownerCancellationToken)
                : new CancellationTokenSource();
            refreshCts = ownCts;
            cancellationToken = ownCts.Token;
            loading = true;
        }

        var request = new ItemsProviderRequest(itemsBefore, GetItemsProviderRequestCount(prefetchForPotentialPrepend), cancellationToken);

        try
        {
            var result = await itemsProvider(request);

            // InitialItemIndex out of range, or TotalItemCount shrank between fetches: re-clamp.
            if (!cancellationToken.IsCancellationRequested && result.TotalItemCount > 0 && itemsBefore >= result.TotalItemCount)
            {
                itemCount = result.TotalItemCount;
                MoveWindowToContain(itemsBefore);
                request = new ItemsProviderRequest(itemsBefore, visibleItemCapacity, cancellationToken);
                result = await itemsProvider(request);
            }

            // Only apply the result if the task was not canceled.
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var previousItemCount = itemCount;
            var countDelta = result.TotalItemCount - previousItemCount;
            var itemsAdded = countDelta > 0 && previousItemCount > 0;
            var isDefaultProvider = itemsProvider == defaultItemsProvider;

            if (itemsAdded && isDefaultProvider && CanDetectPrepend)
            {
                var newFirstItem = Items.Value!.ElementAtOrDefault(itemsBefore);
                // EqualityComparer<TItem>.Default works for value-type TItem too.
                if (newFirstItem != null && !EqualityComparer<TItem>.Default.Equals(previousFirstLoadedItem!, newFirstItem))
                {
                    result = await AdjustForPrependAsync(countDelta, result.TotalItemCount, cancellationToken);
                }
                else if (ShouldAnchorForAppend(countDelta, previousItemCount))
                {
                    pendingAnchorRestore = true;
                    deferAnchorRestoreClear = true;
                }
                else if (ShouldScrollToBottomForAppend(countDelta, previousItemCount))
                {
                    pendingScrollToBottom = true;
                }
            }
            else if (itemsAdded && !isDefaultProvider && CanDetectPrepend)
            {
                var items = result.Items as IReadOnlyList<TItem> ?? result.Items.ToList();
                result = new ItemsProviderResult<TItem>(items, result.TotalItemCount);

                // Compare the same global item index across provider windows. If scrolling moved past the previous first item, use
                // the previous last item when the windows overlap.
                var comparisonItem = previousFirstLoadedItem;
                var comparisonItemOffset = previousFirstLoadedItemIndex - request.StartIndex;
                if (comparisonItemOffset < 0 || comparisonItemOffset >= items.Count)
                {
                    comparisonItem = previousLastLoadedItem;
                    comparisonItemOffset = previousLastLoadedItemIndex - request.StartIndex;
                }

                var hasComparableItem = comparisonItemOffset >= 0 && comparisonItemOffset < items.Count;

                if (hasComparableItem && !ItemComparer.Equals(comparisonItem!, items[comparisonItemOffset]))
                {
                    var shouldFollowPrependedHead = await ShouldFollowPrependedHeadAsync();
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!shouldFollowPrependedHead)
                    {
                        result = AdjustProviderForPrepend(countDelta, result, request, cancellationToken, out var refetch);
                        if (refetch)
                        {
                            result = await itemsProvider(new ItemsProviderRequest(itemsBefore, visibleItemCapacity, cancellationToken));
                        }

                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }
                else if (ShouldAnchorForAppend(countDelta, previousItemCount))
                {
                    pendingAnchorRestore = true;
                    deferAnchorRestoreClear = true;
                }
                else
                {
                    var shouldFollowAppendedTail = await ShouldFollowAppendedTailAsync(previousItemCount);
                    cancellationToken.ThrowIfCancellationRequested();

                    if (shouldFollowAppendedTail)
                    {
                        (result, request) = await AdvanceWindowToAppendedTailAsync(result, request, cancellationToken);
                    }
                }
            }
            else if (itemsAdded && !isDefaultProvider)
            {
                var shouldFollowAppendedTail = await ShouldFollowAppendedTailAsync(previousItemCount);
                cancellationToken.ThrowIfCancellationRequested();

                if (shouldFollowAppendedTail)
                {
                    (result, request) = await AdvanceWindowToAppendedTailAsync(result, request, cancellationToken);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            itemCount = result.TotalItemCount;
            loadedItems = result.Items;
            loadedItemsStartIndex = itemsBefore;

            // The default provider captures the first loaded item here, to detect prepends by identity; custom providers set it while
            // rendering (the rendered item, compared with ItemComparer).
            if (itemsProvider == defaultItemsProvider)
            {
                var source = Items.Value;
                previousFirstLoadedItem = source != null && itemsBefore < source.Count ? source.ElementAtOrDefault(itemsBefore) : default;
            }

            loading = false;
            skipNextDistributionRefresh = request.Count > 0;

            if (renderOnSuccess)
            {
                Rerender();
            }
        }
        catch (Exception e)
        {
            if (e is OperationCanceledException oce && oce.CancellationToken == cancellationToken)
            {
                // We canceled the operation, so it's fine to suppress this exception.
            }
            else
            {
                // Cache this exception so the render throws it, and surface it to any waiting ScrollToItemAsync caller.
                refreshException = e;
                nextRenderTcs?.TrySetException(e);
                Rerender();
            }
        }
        finally
        {
            if (ownCts is not null && ReferenceEquals(refreshCts, ownCts))
            {
                refreshCts = null;
                if (cancellationToken.IsCancellationRequested)
                {
                    loading = false;
                }
            }

            ownCts?.Dispose();
        }
    }

    private ValueTask<ItemsProviderResult<TItem>> DefaultItemsProvider(ItemsProviderRequest request)
    {
        var items = Items.Value!;
        return new ValueTask<ItemsProviderResult<TItem>>(new ItemsProviderResult<TItem>(items.Skip(request.StartIndex).Take(request.Count), items.Count));
    }

    private async ValueTask<ItemsProviderResult<TItem>> AdjustForPrependAsync(int countDelta, int newTotalCount, CancellationToken cancellationToken)
    {
        var wasAtTop = itemsBefore == 0;
        var adjustedItemsBefore = Math.Min(itemsBefore + countDelta, Math.Max(0, newTotalCount - visibleItemCapacity));
        var adjustedRequest = new ItemsProviderRequest(adjustedItemsBefore, visibleItemCapacity, cancellationToken);
        var result = await itemsProvider(adjustedRequest);

        cancellationToken.ThrowIfCancellationRequested();

        itemsBefore = adjustedItemsBefore;
        pendingAnchorRestore = true;
        deferAnchorRestoreClear = !wasAtTop;
        return result;
    }

    // Virtualize's AdjustProviderForPrependAsync without its second provider call, which the caller makes when refetch is set.
    private ItemsProviderResult<TItem> AdjustProviderForPrepend(int countDelta, ItemsProviderResult<TItem> result, ItemsProviderRequest request,
        CancellationToken cancellationToken, out bool refetch)
    {
        var wasAtTop = itemsBefore == 0;
        var adjustedItemsBefore = Math.Min(itemsBefore + countDelta, Math.Max(0, result.TotalItemCount - visibleItemCapacity));
        var adjustedItemCount = Math.Min(visibleItemCapacity, result.TotalItemCount - adjustedItemsBefore);
        var prefetchedItems = request.StartIndex <= adjustedItemsBefore
            ? result.Items.Skip(adjustedItemsBefore - request.StartIndex).Take(adjustedItemCount).ToList()
            : new List<TItem>();

        refetch = prefetchedItems.Count != adjustedItemCount;
        cancellationToken.ThrowIfCancellationRequested();

        if (jsInitialized)
        {
            host.Call("restoreAnchor", "1");
        }

        itemsBefore = adjustedItemsBefore;
        pendingAnchorRestore = true;
        deferAnchorRestoreClear = !wasAtTop;
        return new ItemsProviderResult<TItem>(prefetchedItems, result.TotalItemCount);
    }

    // Items appended at the bottom while the viewport is near the end. In non-End modes, restore the anchor so the viewport doesn't
    // chase the new items via spacer redistribution.
    private bool ShouldAnchorForAppend(int countDelta, int previousItemCount)
        => countDelta > 0
            && countDelta < previousItemCount
            && (AnchorMode.Value & VirtualizeAnchorMode.End) == 0
            && itemsBefore + visibleItemCapacity >= previousItemCount;

    private bool ShouldScrollToBottomForAppend(int countDelta, int previousItemCount)
        => countDelta > 0 && (AnchorMode.Value & VirtualizeAnchorMode.End) != 0 && previousItemCount <= visibleItemCapacity;

    private async ValueTask<bool> ShouldFollowPrependedHeadAsync()
    {
        if ((AnchorMode.Value & VirtualizeAnchorMode.Start) == 0 || itemsBefore != 0 || !jsInitialized)
        {
            return false;
        }

        return await IsFollowingAsync(bottom: false);
    }

    private async ValueTask<bool> ShouldFollowAppendedTailAsync(int previousItemCount)
    {
        if ((AnchorMode.Value & VirtualizeAnchorMode.End) == 0
            || visibleItemCapacity <= 0
            || itemsBefore + visibleItemCapacity < previousItemCount
            || !jsInitialized)
        {
            return false;
        }

        return await IsFollowingAsync(bottom: true);
    }

    // Advances the window to the appended tail using prefetched rows when available; the new window is published only after its rows
    // are available, so renders never combine it with stale data.
    private async ValueTask<(ItemsProviderResult<TItem> Result, ItemsProviderRequest Request)> AdvanceWindowToAppendedTailAsync(
        ItemsProviderResult<TItem> result, ItemsProviderRequest request, CancellationToken cancellationToken)
    {
        var tailItemsBefore = Math.Max(0, result.TotalItemCount - visibleItemCapacity);
        if (tailItemsBefore != itemsBefore)
        {
            var tailItemCount = Math.Min(visibleItemCapacity, result.TotalItemCount - tailItemsBefore);
            var prefetchedTail = request.StartIndex <= tailItemsBefore
                ? result.Items.Skip(tailItemsBefore - request.StartIndex).Take(tailItemCount).ToList()
                : new List<TItem>();

            request = new ItemsProviderRequest(tailItemsBefore, visibleItemCapacity, cancellationToken);
            result = prefetchedTail.Count == tailItemCount
                ? new ItemsProviderResult<TItem>(prefetchedTail, result.TotalItemCount)
                : await itemsProvider(request);

            cancellationToken.ThrowIfCancellationRequested();

            itemsBefore = tailItemsBefore;
        }

        cancellationToken.ThrowIfCancellationRequested();

        pendingScrollToBottom = true;
        return (result, request);
    }

    private void Release()
    {
        disposed = true;
        refreshCts?.Cancel();
        currentScrollCts?.Cancel();
        nextRenderTcs?.TrySetCanceled();
        foreach (var pending in pendingAlignments.Values) pending.TrySetResult(null);
        foreach (var pending in pendingFollowQueries.Values) pending.TrySetResult(new[] { false, false });
        pendingAlignments.Clear();
        pendingFollowQueries.Clear();
    }

    private enum InitialIndexPhase
    {
        None,
        FillingViewport,
        ApplyingMeasuredGeometry,
        Completed,
    }

    private sealed class InitialIndexState
    {
        public InitialIndexPhase Phase { get; private set; }

        public bool IsPositioning => Phase is InitialIndexPhase.FillingViewport or InitialIndexPhase.ApplyingMeasuredGeometry;

        public float SpacerItemSize { get; private set; }

        public void Complete() => Phase = InitialIndexPhase.Completed;

        public void BeginFillingViewport(float size)
        {
            Phase = InitialIndexPhase.FillingViewport;
            SpacerItemSize = size;
        }

        public void BeginApplyingMeasuredGeometry(float size)
        {
            Phase = InitialIndexPhase.ApplyingMeasuredGeometry;
            SpacerItemSize = size;
        }

        public void Abort()
        {
            if (IsPositioning)
            {
                Phase = InitialIndexPhase.Completed;
            }
        }
    }
}
