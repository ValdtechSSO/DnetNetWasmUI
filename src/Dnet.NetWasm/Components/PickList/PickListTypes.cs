using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.Components.PickList;

/// <summary>Loads one window of items for a <see cref="PickList{TItem,TKey}"/>.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <param name="request">The requested page, search text and count requirements.</param>
/// <returns>The requested page and any requested counts.</returns>
public delegate ValueTask<PickListItemsProviderResult<TItem>> PickListItemsProvider<TItem>(PickListItemsProviderRequest request);

/// <summary>Which items a <see cref="PickList{TItem,TKey}"/> shows by their selection. Not in Dnet.Blazor (ADR-0026).</summary>
public enum PickListSelectionFilter
{
    /// <summary>Every item.</summary>
    All = 0,

    /// <summary>The selected items only.</summary>
    Selected = 1,

    /// <summary>The items that are not selected.</summary>
    Unselected = 2,
}

/// <summary>Describes a server-side <see cref="PickList{TItem,TKey}"/> data request.</summary>
/// <param name="PageIndex">The zero-based page.</param>
/// <param name="PageSize">The number of items per page.</param>
/// <param name="SearchText">The search text, if any.</param>
/// <param name="RequestTotalCount">Whether the result must carry the total count.</param>
/// <param name="RequestFilteredCount">Whether the result must carry the filtered count.</param>
/// <param name="CancellationToken">Cancelled when a newer request replaces this one.</param>
public sealed record PickListItemsProviderRequest(
    int PageIndex,
    int PageSize,
    string? SearchText,
    bool RequestTotalCount,
    bool RequestFilteredCount,
    CancellationToken CancellationToken)
{
    /// <summary>
    /// Which items to return by their selection; the provider reads the selected keys from the app, which owns them. The
    /// filtered count is the count after this filter and the search. Not in Dnet.Blazor (ADR-0026).
    /// </summary>
    public PickListSelectionFilter SelectionFilter { get; init; }
}

/// <summary>A page returned by a <see cref="PickListItemsProvider{TItem}"/>.</summary>
/// <typeparam name="TItem">The item type.</typeparam>
/// <param name="Items">The page's items.</param>
/// <param name="TotalCount">The number of items without the search, when requested.</param>
/// <param name="FilteredCount">The number of items that match the search, when requested.</param>
public sealed record PickListItemsProviderResult<TItem>(
    IReadOnlyList<TItem> Items,
    int? TotalCount,
    int? FilteredCount);

/// <summary>
/// Text used by <see cref="PickList{TItem,TKey}"/>. Register an instance in the app's services for an
/// application-wide default, or set <c>Strings</c> on a component instance. Port of Dnet.Blazor's <c>PickListStrings</c>.
/// </summary>
public sealed record PickListStrings
{
    // Null backing fields distinguish an omitted label from an explicit legacy English override.
    private string? searchPlaceholder;
    private string? selectedLabel;
    private string? selectVisibleLabel;
    private string? clearLabel;
    private string? emptyLabel;
    private string? noResultsLabel;
    private string? paginationLabel;
    private string? pageText;
    private string? ofText;
    private string? firstPageLabel;
    private string? previousPageLabel;
    private string? pageLabelFormat;
    private string? nextPageLabel;
    private string? lastPageLabel;
    private string? loadingLabel;
    private string? selectionFilterAllLabel;
    private string? selectionFilterSelectedLabel;
    private string? selectionFilterUnselectedLabel;

    /// <summary>Gets the default English strings.</summary>
    public static PickListStrings Default { get; } = new();

    /// <summary>Gets the placeholder and accessible label for the search field.</summary>
    public string SearchPlaceholder { get => searchPlaceholder ?? "Search"; init => searchPlaceholder = value; }

    /// <summary>Gets the selected-items counter label.</summary>
    public string SelectedLabel { get => selectedLabel ?? "Selected"; init => selectedLabel = value; }

    /// <summary>Gets the select-current-page action label.</summary>
    public string SelectVisibleLabel { get => selectVisibleLabel ?? "Select page"; init => selectVisibleLabel = value; }

    /// <summary>Gets the clear-selection action label.</summary>
    public string ClearLabel { get => clearLabel ?? "Clear"; init => clearLabel = value; }

    /// <summary>Gets the empty-list label.</summary>
    public string EmptyLabel { get => emptyLabel ?? "No items"; init => emptyLabel = value; }

    /// <summary>Gets the no-search-results label.</summary>
    public string NoResultsLabel { get => noResultsLabel ?? "No results"; init => noResultsLabel = value; }

    /// <summary>Gets the accessible label for the pager.</summary>
    public string PaginationLabel { get => paginationLabel ?? "Pagination"; init => paginationLabel = value; }

    /// <summary>Gets the text displayed before the current page input.</summary>
    public string PageText { get => pageText ?? "Page"; init => pageText = value; }

    /// <summary>Gets the text displayed between page or range values and their total.</summary>
    public string OfText { get => ofText ?? "of"; init => ofText = value; }

    /// <summary>Gets the accessible label for the first-page action.</summary>
    public string FirstPageLabel { get => firstPageLabel ?? "First page"; init => firstPageLabel = value; }

    /// <summary>Gets the accessible label for the previous-page action.</summary>
    public string PreviousPageLabel { get => previousPageLabel ?? "Previous page"; init => previousPageLabel = value; }

    /// <summary>Gets the format for a numbered page label. Placeholder {0} is the one-based page number.</summary>
    public string PageLabelFormat { get => pageLabelFormat ?? "Page {0}"; init => pageLabelFormat = value; }

    /// <summary>Gets the accessible label for the next-page action.</summary>
    public string NextPageLabel { get => nextPageLabel ?? "Next page"; init => nextPageLabel = value; }

    /// <summary>Gets the accessible label for the last-page action.</summary>
    public string LastPageLabel { get => lastPageLabel ?? "Last page"; init => lastPageLabel = value; }

    /// <summary>Gets the label shown during the first provider load.</summary>
    public string LoadingLabel { get => loadingLabel ?? "Loading…"; init => loadingLabel = value; }

    /// <summary>
    /// Gets the selection filter's label while every item is shown. Not in Dnet.Blazor (ADR-0026): the control texts have no
    /// entry for the three filter labels, so their defaults are put together from texts that exist; give your own.
    /// </summary>
    public string SelectionFilterAllLabel { get => selectionFilterAllLabel ?? "Filter"; init => selectionFilterAllLabel = value; }

    /// <summary>Gets the selection filter's label while only the selected items are shown.</summary>
    public string SelectionFilterSelectedLabel { get => selectionFilterSelectedLabel ?? "Filter: Selected"; init => selectionFilterSelectedLabel = value; }

    /// <summary>Gets the selection filter's label while only the items that are not selected are shown.</summary>
    public string SelectionFilterUnselectedLabel { get => selectionFilterUnselectedLabel ?? "Filter: Selected = False"; init => selectionFilterUnselectedLabel = value; }

    internal static PickListStrings Resolve(PickListStrings? instance, PickListStrings? registered, DnetLocalizer localizer)
    {
        var resolved = ResolveCatalog(instance, registered, localizer);
        // The filter's defaults are built from the catalog's own words: "Filter", the counter's "Selected" and "False".
        var filter = localizer["Grid.Filter"];
        return resolved with
        {
            SelectionFilterAllLabel = instance?.selectionFilterAllLabel ?? registered?.selectionFilterAllLabel ?? filter,
            SelectionFilterSelectedLabel = instance?.selectionFilterSelectedLabel ?? registered?.selectionFilterSelectedLabel
                ?? filter + ": " + resolved.SelectedLabel,
            SelectionFilterUnselectedLabel = instance?.selectionFilterUnselectedLabel ?? registered?.selectionFilterUnselectedLabel
                ?? filter + ": " + resolved.SelectedLabel + " = " + localizer["Grid.False"],
        };
    }

    private static PickListStrings ResolveCatalog(PickListStrings? instance, PickListStrings? registered, DnetLocalizer localizer) => new()
    {
        SearchPlaceholder = instance?.searchPlaceholder ?? registered?.searchPlaceholder ?? localizer["Common.Search"],
        SelectedLabel = instance?.selectedLabel ?? registered?.selectedLabel ?? localizer["PickList.Selected"],
        SelectVisibleLabel = instance?.selectVisibleLabel ?? registered?.selectVisibleLabel ?? localizer["PickList.SelectPage"],
        ClearLabel = instance?.clearLabel ?? registered?.clearLabel ?? localizer["Common.Clear"],
        EmptyLabel = instance?.emptyLabel ?? registered?.emptyLabel ?? localizer["Common.NoItems"],
        NoResultsLabel = instance?.noResultsLabel ?? registered?.noResultsLabel ?? localizer["Common.NoResults"],
        PaginationLabel = instance?.paginationLabel ?? registered?.paginationLabel ?? localizer["PickList.Pagination"],
        PageText = instance?.pageText ?? registered?.pageText ?? localizer["PickList.Page"],
        OfText = instance?.ofText ?? registered?.ofText ?? localizer["PickList.Of"],
        FirstPageLabel = instance?.firstPageLabel ?? registered?.firstPageLabel ?? localizer["PickList.FirstPage"],
        PreviousPageLabel = instance?.previousPageLabel ?? registered?.previousPageLabel ?? localizer["PickList.PreviousPage"],
        PageLabelFormat = instance?.pageLabelFormat ?? registered?.pageLabelFormat ?? localizer["PickList.PageLabel"],
        NextPageLabel = instance?.nextPageLabel ?? registered?.nextPageLabel ?? localizer["PickList.NextPage"],
        LastPageLabel = instance?.lastPageLabel ?? registered?.lastPageLabel ?? localizer["PickList.LastPage"],
        LoadingLabel = instance?.loadingLabel ?? registered?.loadingLabel ?? localizer["Common.Loading"],
    };
}
