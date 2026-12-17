using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.PickList;

/// <summary>
/// A key-based, paged multi-selection: a search field, a selection counter with "select page" and "clear", one
/// switch per item and a paginator. Selection is a set of keys the parent owns (<see cref="SelectedKeys"/>), so it
/// survives searches and page changes. Port of Dnet.Blazor's <c>PickList&lt;TItem, TKey&gt;</c>.
/// </summary>
/// <remarks>
/// <para>Selection keeps Dnet.Blazor's controlled shape: the component reads <see cref="SelectedKeys"/> and reports a
/// new set through <see cref="SelectedKeysChanged"/>, which is required. The parent accepts a change by storing it
/// (<c>SelectedKeys = selected, SelectedKeysChanged = keys =&gt; selected.Value = keys</c>); when it does not, the
/// switch returns to the parent's value. The search works the same way when <see cref="SearchTextChanged"/> is set,
/// and is internal otherwise.</para>
/// <para>Keys are an <see cref="ISet{T}"/> because <c>IReadOnlySet&lt;T&gt;</c> needs .NET 5 and the library targets
/// netstandard2.1; the component never changes the set it is given, it reports a new one.</para>
/// </remarks>
public sealed partial class PickList<TItem, TKey> where TKey : notnull
{
    private readonly Signal<int> pageIndex = new(0);
    private readonly Signal<int?> filteredCount = new(null);
    private readonly Signal<int?> totalCount = new(null);
    private readonly Signal<bool> isLoading = new(false);
    private readonly Signal<string?> internalSearch = new(null);
    private readonly Signal<IReadOnlyList<TItem>> visibleItems = new(Array.Empty<TItem>());
    private readonly Signal<long> selectionGeneration = new(0);
    private readonly Signal<long> searchGenerationValue = new(0);
    private readonly Dictionary<TKey, Signal<bool>> rowStates = new();
    private Computed<IReadOnlyList<long>> searchGeneration = null!;
    private Computed<IReadOnlyList<Row>> rows = null!;
    private DnetLocalizer localizer = null!;
    private PickListStrings? registeredStrings;
    private CancellationTokenSource? loadCts;
    private long requestGeneration;
    private string? providerSearchText;
    private Signal<string>? searchInput;
    private bool alive = true;
    private Signal<PickListSelectionFilter> selectionFilter = null!;
    private PickListSelectionFilter appliedFilter;

    /// <summary>Gets or sets the complete local collection. It cannot be used with <see cref="ItemsProvider"/>.</summary>
    public Prop<IReadOnlyList<TItem>?> Items { get; set; } = new((IReadOnlyList<TItem>?)null);

    /// <summary>Gets or sets the provider used for paged, server-side data.</summary>
    public PickListItemsProvider<TItem>? ItemsProvider { get; set; }

    /// <summary>Gets or sets the stable key selector for an item. Required.</summary>
    public Func<TItem, TKey> ItemKey { get; set; } = default!;

    /// <summary>Gets or sets the visual content of an item. Required.</summary>
    public Slot<TItem> ItemTemplate { get; set; } = default!;

    /// <summary>Gets or sets the local-search text selector. It is required in local mode.</summary>
    public Func<TItem, string?>? SearchTextSelector { get; set; }

    /// <summary>Gets or sets whether the user cannot change selection for an item.</summary>
    public Func<TItem, bool>? IsItemDisabled { get; set; }

    /// <summary>Gets or sets the globally selected keys (a value, a signal or a function of signals).</summary>
    public Prop<ISet<TKey>> SelectedKeys { get; set; } = new(new HashSet<TKey>());

    /// <summary>Raised with a new selected-key set when the user changes selection. Required.</summary>
    public Action<ISet<TKey>>? SelectedKeysChanged { get; set; }

    /// <summary>Gets or sets the externally controlled search text (the initial text when the search is internal).</summary>
    public Prop<string?> SearchText { get; set; } = (string?)null;

    /// <summary>Raised when a controlled search text changes. Without it, search is managed internally.</summary>
    public Action<string?>? SearchTextChanged { get; set; }

    /// <summary>Gets or sets the number of visible items per page.</summary>
    public Prop<int> PageSize { get; set; } = 10;

    /// <summary>Gets or sets instance-specific UI strings.</summary>
    public Prop<PickListStrings?> Strings { get; set; } = (PickListStrings?)null;

    /// <summary>
    /// A fixed height of the list: a CSS length such as <c>"460px"</c> or <c>"100%"</c>, or a number of pixels
    /// (<c>"460"</c>). With it the list keeps that height whatever the number of items shown (a search, the selection filter,
    /// a last page): the items take the room left and scroll. Empty, or a value that is not one length, leaves the height to
    /// the content. Not in Dnet.Blazor (ADR-0029); without it the markup is Dnet.Blazor's.
    /// </summary>
    public Prop<string?> Height { get; set; } = (string?)null;

    /// <summary>
    /// Shows a button beside "select page" that filters the list by selection: every item, the selected ones, the ones that
    /// are not, and back. Not in Dnet.Blazor (ADR-0026); without it the markup is Dnet.Blazor's.
    /// </summary>
    public bool ShowSelectionFilter { get; set; }

    /// <summary>
    /// The selection filter, two-way: the button writes it, and the list follows it when the app writes it (with or without the
    /// button). A provider gets it in its request (<see cref="PickListItemsProviderRequest.SelectionFilter"/>).
    /// </summary>
    public Signal<PickListSelectionFilter>? SelectionFilter { get; set; }

    /// <summary>The selection filter the list starts with when it has no <see cref="SelectionFilter"/> signal.</summary>
    public PickListSelectionFilter DefaultSelectionFilter { get; set; }

    /// <summary>Raised with the new filter once per change the user makes with the button; never for the app's own.</summary>
    public Action<PickListSelectionFilter>? SelectionFilterChanged { get; set; }

    /// <summary>
    /// Reloads local data or the current provider window. A provider refresh always invalidates the filtered count,
    /// and may also invalidate the global count.
    /// </summary>
    /// <param name="invalidateTotalCount">Whether the global count must be requested again.</param>
    public Task RefreshAsync(bool invalidateTotalCount = false)
    {
        if (ItemsProvider is null)
        {
            Scheduler.Batch(RebuildLocalItems);
            return Task.CompletedTask;
        }

        Scheduler.Batch(() =>
        {
            filteredCount.Value = null;
            if (invalidateTotalCount) totalCount.Value = null;
        });
        return ReloadProviderAsync();
    }

    private sealed class Row
    {
        internal Row(TItem item, TKey key, long generation, bool selected)
        {
            Item = item;
            Key = key;
            Id = (key, generation);
            Selected = new Signal<bool>(selected);
        }

        internal TItem Item { get; }

        internal TKey Key { get; }

        // A rejected selection change recreates the row's switch, as Dnet.Blazor's @key="(key, generation)" does.
        internal object Id { get; }

        internal Signal<bool> Selected { get; }
    }

    private Computed<PickListStrings> resolvedLabels = null!;
    private ISet<TKey> lastSelectedKeys = null!;

    private bool IsSearchControlled => SearchTextChanged is not null;

    private string? EffectiveSearchText => IsSearchControlled ? SearchText.Value : internalSearch.Value;

    // Handlers run untracked; inside an effect this tracks a controlled SearchText, whose changes the effect wants.
    private string? CurrentSearchText => IsSearchControlled ? SearchText.Value : internalSearch.Peek();

    partial void OnInit()
    {
        ValidateConfiguration();
        localizer = DnetLocalization.Resolve();
        TryInject(out registeredStrings);
        resolvedLabels = new Computed<PickListStrings>(() => PickListStrings.Resolve(Strings.Value, registeredStrings, localizer));
        lastSelectedKeys = SelectedKeys.Value;
        selectionFilter = SelectionFilter ?? new Signal<PickListSelectionFilter>(DefaultSelectionFilter);
        appliedFilter = selectionFilter.Peek();
        internalSearch.Value = SearchText.Value;   // Build is untracked: the initial text
        searchGeneration = new Computed<IReadOnlyList<long>>(() => new[] { searchGenerationValue.Value });
        rows = new Computed<IReadOnlyList<Row>>(() =>
        {
            var generation = selectionGeneration.Value;
            if ((isLoading.Value && visibleItems.Value.Count == 0) || IsNoResults() || IsEmpty()) return Array.Empty<Row>();
            var currentSelected = lastSelectedKeys;
            var items = visibleItems.Value;
            var result = new Row[items.Count];
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var key = ItemKey(item);
                result[i] = new Row(item, key, generation, currentSelected.Contains(key));
            }
            return result;
        });
        OnCleanup(() =>
        {
            alive = false;
            CancelCurrentRequest();
        });

        // Switches follow the selected keys: the user's accepted changes, "select page", "clear" and the parent's own.
        new Effect(() =>
        {
            var keys = SelectedKeys.Value;
            lastSelectedKeys = keys;
            Scheduler.Batch(() =>
            {
                foreach (var pair in rowStates) pair.Value.Value = keys.Contains(pair.Key);
            });
        });

        // A search text set by the parent reaches the field.
        new Effect(() =>
        {
            var text = EffectiveSearchText ?? string.Empty;
            if (searchInput is { } input && !string.Equals(input.Peek() ?? string.Empty, text, StringComparison.Ordinal)) input.Value = text;
        });

        if (ItemsProvider is null)
        {
            // Local data follows Items, a controlled search and the page size (Dnet.Blazor rebuilds on every parameter set). It
            // also follows the selection filter and, while it filters, the selected keys; another filter starts at the first page.
            new Effect(() =>
            {
                var size = PageSize.Value;
                if (size <= 0) throw new ArgumentOutOfRangeException(nameof(PageSize), size, "PageSize must be greater than zero.");
                var filter = selectionFilter.Value;
                Scheduler.Batch(() =>
                {
                    if (filter != appliedFilter)
                    {
                        appliedFilter = filter;
                        pageIndex.Value = 0;
                    }

                    RebuildLocalItems();
                });
            });
        }
        else
        {
            providerSearchText = CurrentSearchText;
            var lastPageSize = PageSize.Value;
            Load();
            new Effect(() =>
            {
                var size = PageSize.Value;
                if (size <= 0) throw new ArgumentOutOfRangeException(nameof(PageSize), size, "PageSize must be greater than zero.");
                if (size == lastPageSize) return;
                lastPageSize = size;
                ClampPageIndex();
                Load();
            });
            new Effect(() =>
            {
                var text = EffectiveSearchText;
                if (string.Equals(text, providerSearchText, StringComparison.Ordinal)) return;
                providerSearchText = text;
                Scheduler.Batch(() =>
                {
                    pageIndex.Value = 0;
                    filteredCount.Value = null;
                    Load();
                });
            });
            // Another selection filter asks the provider again from the first page; while it filters, so does another
            // selection, on the page shown, since the items that match have changed.
            var filteredKeys = selectionFilter.Peek() == PickListSelectionFilter.All ? null : SelectedKeys.Value;
            new Effect(() =>
            {
                var filter = selectionFilter.Value;
                var keys = filter == PickListSelectionFilter.All ? null : SelectedKeys.Value;
                var filterChanged = filter != appliedFilter;
                var keysChanged = !filterChanged && keys is not null && !ReferenceEquals(keys, filteredKeys);
                filteredKeys = keys;
                if (!filterChanged && !keysChanged) return;
                appliedFilter = filter;
                Scheduler.Batch(() =>
                {
                    if (filterChanged) pageIndex.Value = 0;
                    filteredCount.Value = null;
                    Load();
                });
            });
        }
    }

    private void ValidateConfiguration()
    {
        if (Items.Value is not null && ItemsProvider is not null)
            throw new InvalidOperationException("PickList accepts either Items or ItemsProvider, but not both.");
        if (ItemKey is null) throw new InvalidOperationException("PickList requires ItemKey.");
        if (ItemTemplate is null) throw new InvalidOperationException("PickList requires ItemTemplate.");
        if (SelectedKeysChanged is null)
            throw new InvalidOperationException("PickList requires two-way binding for selection. Set SelectedKeysChanged (for example keys => selected.Value = keys).");
        var size = PageSize.Value;
        if (size <= 0) throw new ArgumentOutOfRangeException(nameof(PageSize), size, "PageSize must be greater than zero.");
        if (ItemsProvider is null && SearchTextSelector is null)
            throw new InvalidOperationException("PickList requires SearchTextSelector when using Items.");
    }

    private PickListStrings Labels() => resolvedLabels.Value;

    private string CounterText()
    {
        var strings = Labels();
        return strings.SelectedLabel + ": " + localizer.Culture.FormatInteger(SelectedKeys.Value.Count) + " / "
            + (totalCount.Value is { } total ? localizer.Culture.FormatInteger(total) : "—");
    }

    private string PageLabel() => Labels().PageLabelFormat.Replace("{0}", localizer.Culture.FormatInteger(pageIndex.Value + 1));

    private int PageCount() => filteredCount.Value is { } count ? (int)Math.Ceiling(count / (double)PageSize.Value) : 0;

    // Nothing to show because of what the user asked for (a search, a selection filter), or because there is nothing.
    private bool IsNarrowed() => !string.IsNullOrWhiteSpace(EffectiveSearchText) || selectionFilter.Value != PickListSelectionFilter.All;

    private bool IsNoResults() => filteredCount.Value == 0 && IsNarrowed();

    private bool IsEmpty() => filteredCount.Value == 0 && !IsNarrowed();

    // The fixed height (ADR-0029): a class for the stylesheet and the height itself on the box.

    private string RootClass() => FixedHeight() is null ? "dnet-pick-list" : "dnet-pick-list dnet-pick-list-fixed-height";

    private string? RootStyle() => FixedHeight() is { } height ? "height: " + height : null;

    // A bare number is pixels. The value is one declaration's value: anything that could end it is not a length.
    private string? FixedHeight()
    {
        var value = Height.Value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        var digits = true;
        var dots = 0;
        foreach (var c in value)
        {
            if (c is ';' or '{' or '}' or '<' or '>' or '"' or '\'' or '\\' or '!' or '\n' or '\r') return null;
            if (c == '.') dots++;
            else if (c is < '0' or > '9') digits = false;
        }

        if (!digits) return value;
        return dots <= 1 && value[0] != '.' && value[^1] != '.' ? value + "px" : null;
    }

    // The selection filter's button (ADR-0026).

    private string FilterLabel()
    {
        var strings = Labels();
        return selectionFilter.Value switch
        {
            PickListSelectionFilter.All => strings.SelectionFilterAllLabel,
            PickListSelectionFilter.Selected => strings.SelectionFilterSelectedLabel,
            PickListSelectionFilter.Unselected => strings.SelectionFilterUnselectedLabel,
            _ => throw new ArgumentOutOfRangeException(nameof(SelectionFilter), selectionFilter.Value, "Unknown selection filter."),
        };
    }

    private string FilterClass() => selectionFilter.Value switch
    {
        PickListSelectionFilter.All => "dnet-pick-list-filter",
        PickListSelectionFilter.Selected => "dnet-pick-list-filter dnet-pick-list-action-active dnet-pick-list-filter-selected",
        PickListSelectionFilter.Unselected => "dnet-pick-list-filter dnet-pick-list-action-active dnet-pick-list-filter-unselected",
        _ => throw new ArgumentOutOfRangeException(nameof(SelectionFilter), selectionFilter.Value, "Unknown selection filter."),
    };

    private string FilterPressed() => selectionFilter.Value == PickListSelectionFilter.All ? "false" : "true";

    // The button's own change: every item, the selected ones, the ones that are not, and back. The app is told once.
    private void CycleSelectionFilter()
    {
        if (isLoading.Peek()) return;
        var next = selectionFilter.Peek() switch
        {
            PickListSelectionFilter.All => PickListSelectionFilter.Selected,
            PickListSelectionFilter.Selected => PickListSelectionFilter.Unselected,
            PickListSelectionFilter.Unselected => PickListSelectionFilter.All,
            _ => throw new ArgumentOutOfRangeException(nameof(SelectionFilter), selectionFilter.Peek(), "Unknown selection filter."),
        };
        Scheduler.Batch(() =>
        {
            selectionFilter.Value = next;
            SelectionFilterChanged?.Invoke(next);
        });
    }

    private bool IsSelectionDisabled(TItem item) => IsItemDisabled?.Invoke(item) is true;

    private bool CanSelectVisible() => !isLoading.Value && visibleItems.Value.Any(item => !IsSelectionDisabled(item));

    internal int MountedRowCount => rowStates.Count;

    private Signal<bool> RowState(Row row)
    {
        var state = row.Selected;
        rowStates[row.Key] = state;
        OnCleanup(() =>
        {
            if (rowStates.TryGetValue(row.Key, out var current) && ReferenceEquals(current, state)) rowStates.Remove(row.Key);
        });
        return state;
    }

    private Signal<string> NewSearchInput() => searchInput = new Signal<string>(CurrentSearchText ?? string.Empty);

    // Page count from the current values without subscribing to them (used where the counts are being written).
    private int PeekPageCount(int size) => filteredCount.Peek() is { } count ? (int)Math.Ceiling(count / (double)size) : 0;

    private void RebuildLocalItems()
    {
        var all = Items.Value ?? Array.Empty<TItem>();
        var text = CurrentSearchText;
        IEnumerable<TItem> filtered = all;
        // Inside the local effect these reads make it follow the filter and, while it filters, the selected keys.
        var filter = selectionFilter.Value;
        if (filter != PickListSelectionFilter.All)
        {
            var selected = SelectedKeys.Value;
            var wanted = filter == PickListSelectionFilter.Selected;
            filtered = all.Where(item => selected.Contains(ItemKey(item)) == wanted);
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var selector = SearchTextSelector!;
            filtered = all.Where(item => (selector(item) ?? string.Empty).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        var matches = filtered.ToArray();
        totalCount.Value = all.Count;
        filteredCount.Value = matches.Length;
        var size = PageSize.Value;
        ClampPageIndex(size);
        visibleItems.Value = NormalizeVisibleItems(matches.Skip(pageIndex.Peek() * size).Take(size));
        isLoading.Value = false;
    }

    private async Task ReloadProviderAsync()
    {
        var provider = ItemsProvider;
        if (provider is null || !alive) return;

        CancelCurrentRequest();
        var cts = new CancellationTokenSource();
        loadCts = cts;
        var generation = ++requestGeneration;
        Scheduler.Batch(() => isLoading.Value = true);

        var requestTotal = totalCount.Peek() is null;
        var requestFiltered = filteredCount.Peek() is null;
        var size = PageSize.Value;
        var request = new PickListItemsProviderRequest(pageIndex.Peek(), size, CurrentSearchText, requestTotal, requestFiltered, cts.Token)
        {
            SelectionFilter = selectionFilter.Peek(),
        };
        var reloaded = false;
        try
        {
            var result = await provider(request);
            if (!IsCurrentRequest(generation, cts)) return;
            if (result is null || result.Items is null)
                throw new InvalidOperationException("PickList ItemsProvider returned a null result or item collection.");
            if (requestTotal && result.TotalCount is null)
                throw new InvalidOperationException("PickList ItemsProvider must return TotalCount when requested.");
            if (requestFiltered && result.FilteredCount is null)
                throw new InvalidOperationException("PickList ItemsProvider must return FilteredCount when requested.");
            if (result.TotalCount is < 0) throw new InvalidOperationException("PickList ItemsProvider returned a negative TotalCount.");
            if (result.FilteredCount is < 0) throw new InvalidOperationException("PickList ItemsProvider returned a negative FilteredCount.");

            var previousPage = pageIndex.Peek();
            Scheduler.Batch(() =>
            {
                if (result.TotalCount is { } total) totalCount.Value = total;
                if (result.FilteredCount is { } count) filteredCount.Value = count;
                visibleItems.Value = NormalizeVisibleItems(result.Items);
                ClampPageIndex(size);
            });
            if (pageIndex.Peek() != previousPage)
            {
                reloaded = true;
                await ReloadProviderAsync();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // A newer request owns the visual state.
        }
        finally
        {
            if (!reloaded && IsCurrentRequest(generation, cts))
            {
                loadCts = null;
                cts.Dispose();
                if (alive) Scheduler.Batch(() => isLoading.Value = false);
            }
        }
    }

    // Loads the provider window. A provider that answers at once fails at once, as in Dnet.Blazor (where the error
    // surfaces from the render); a later failure is rethrown to the app instead of being lost in a discarded task.
    private void Load()
    {
        var task = ReloadProviderAsync();
        if (task.IsCompleted) task.GetAwaiter().GetResult();
        else Observe(task);
    }

    private static async void Observe(Task task) => await task;

    private bool IsCurrentRequest(long generation, CancellationTokenSource cts) => generation == requestGeneration && ReferenceEquals(loadCts, cts);

    private void CancelCurrentRequest()
    {
        if (loadCts is null) return;
        loadCts.Cancel();
        loadCts.Dispose();
        loadCts = null;
        requestGeneration++;
    }

    // Duplicate keys in one page: the last item wins, in the first one's place (Dnet.Blazor's dictionary).
    private IReadOnlyList<TItem> NormalizeVisibleItems(IEnumerable<TItem> source)
    {
        var order = new List<TKey>();
        var byKey = new Dictionary<TKey, TItem>();
        foreach (var item in source)
        {
            var key = ItemKey(item);
            if (!byKey.ContainsKey(key)) order.Add(key);
            byKey[key] = item;
        }

        return order.Select(key => byKey[key]).ToArray();
    }

    private void SetSelected(TKey key, bool isSelected)
    {
        Scheduler.Batch(() =>
        {
            var next = new HashSet<TKey>(SelectedKeys.Value);
            if (isSelected) next.Add(key);
            else next.Remove(key);
            SelectedKeysChanged!(next);
            // The parent rejected or transformed the change: recreate the switches so they show its value.
            if (!SelectedKeys.Value.SetEquals(next)) selectionGeneration.Value++;
        });
    }

    private void SelectVisible()
    {
        if (!CanSelectVisible()) return;
        var next = new HashSet<TKey>(SelectedKeys.Value);
        foreach (var item in visibleItems.Peek())
        {
            if (!IsSelectionDisabled(item)) next.Add(ItemKey(item));
        }

        Scheduler.Batch(() => SelectedKeysChanged!(next));
    }

    private void ClearSelection()
    {
        var current = SelectedKeys.Value;
        var retained = (Items.Value ?? visibleItems.Peek())
            .Where(item => IsSelectionDisabled(item) && current is not null && current.Contains(ItemKey(item)))
            .Select(ItemKey);
        Scheduler.Batch(() => SelectedKeysChanged!(new HashSet<TKey>(retained)));
    }

    private void SetSearchText(string? value)
    {
        Scheduler.Batch(() =>
        {
            if (IsSearchControlled)
            {
                SearchTextChanged!(value);
                // Only a rejected or transformed controlled value recreates the field; accepted typing keeps the focused input.
                if (!string.Equals(SearchText.Value, value, StringComparison.Ordinal)) searchGenerationValue.Value++;
            }
            else
            {
                internalSearch.Value = value;
            }

            if (ItemsProvider is null)
            {
                pageIndex.Value = 0;
                RebuildLocalItems();
            }
        });
    }

    private void GoToPage(int index)
    {
        if (isLoading.Peek() || filteredCount.Peek() is null) return;
        var count = PeekPageCount(PageSize.Value);
        if (count == 0) return;
        var normalized = Math.Max(0, Math.Min(index, count - 1));
        if (normalized == pageIndex.Peek()) return;
        Scheduler.Batch(() =>
        {
            pageIndex.Value = normalized;
            if (ItemsProvider is null) RebuildLocalItems();
            else Load();
        });
    }

    private void GoToPaginatorPage(int oneBasedPage) => GoToPage(oneBasedPage - 1);

    private void ClampPageIndex() => ClampPageIndex(PageSize.Value);

    private void ClampPageIndex(int size)
    {
        if (filteredCount.Peek() is null) return;
        var last = Math.Max(0, PeekPageCount(size) - 1);
        var clamped = Math.Max(0, Math.Min(pageIndex.Peek(), last));
        if (clamped != pageIndex.Peek()) pageIndex.Value = clamped;
    }
}
