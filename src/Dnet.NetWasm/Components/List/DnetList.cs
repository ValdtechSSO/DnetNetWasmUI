using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Paginator;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.List;

/// <summary>
/// A searchable, sortable, pageable list with single or multiple selection, select-all, drag and drop between
/// connected lists and click-to-transfer. Port of Dnet.Blazor's <c>DnetList&lt;TItem&gt;</c>.
/// </summary>
/// <remarks>
/// <para>The rows are virtualized with <see cref="Virtualize.DnetVirtualize{TItem}"/>, as Dnet.Blazor's with Blazor's <c>Virtualize</c>.</para>
/// <para>Connected lists share a <see cref="DnetListDragAndDropService{TItem}"/>: the one registered in the app's
/// services when there is one (Dnet.Blazor registers it per scope), otherwise one per item type.</para>
/// </remarks>
public sealed partial class DnetList<TItem>
{
    private readonly Signal<List<RowNode<TItem>>> rows = new(new List<RowNode<TItem>>());
    private readonly Signal<SortOrder> sortStatus = new(SortOrder.None);
    private readonly Signal<string> filter = new(string.Empty);
    private readonly Signal<bool> allNodesSelected = new(false);
    private readonly Signal<int> currentPage = new(0);
    private readonly Signal<int> pageSize = new(0);
    private readonly Signal<int> itemsCount = new(0);
    private readonly Dictionary<RowNode<TItem>, MountedRow> mountedRows = new();

    internal sealed class MountedRow(bool selected, bool fadingOut)
    {
        public Signal<bool> Selected { get; } = new(selected);
        public Signal<bool> FadingOut { get; } = new(fadingOut);
    }
    private List<RowNode<TItem>> rowNodesBk = new();
    private List<RowNode<TItem>> filteredRowNodes = new();
    private List<RowNode<TItem>> selectedRowNodes = new();
    private RowNode<TItem>? previousSelectedRowNode;
    private bool hasLocalFilter;
    private long nextId = -1;
    private SearchModel searchModel = new();
    private List<TItem> items = new();
    private ICollection<TItem>? itemsSource;
    private DnetLocalizer localizer = null!;
    private IPaginator paginator = null!;
    private DnetListDragAndDropService<TItem> dragAndDrop = null!;
    private bool templated;

    internal bool Templated => templated;

    internal int MountedRowCount => mountedRows.Count;

    private Node RenderItem(RowNode<TItem> row) => new DnetListItem<TItem> { List = this, Row = row }.Render();
    private bool alive = true;

    /// <summary>Raised with the selected items after the user selects or deselects one, or all.</summary>
    public Action<List<TItem>>? OnSelectionChange { get; set; }

    /// <summary>Raised with the item whose checkbox the user clicked.</summary>
    public Action<TItem>? OnCheckboxClick { get; set; }

    /// <summary>Raised with the request after the user changes page (server side).</summary>
    public Action<SearchModel>? OnPaginationChanged { get; set; }

    /// <summary>Raised with the request after the user searches (server side).</summary>
    public Action<SearchModel>? OnSearch { get; set; }

    /// <summary>Raised with the request after the user sorts (server side).</summary>
    public Action<SearchModel>? OnSort { get; set; }

    /// <summary>Raised when the user starts dragging items out of the list.</summary>
    public Action? OnDragStart { get; set; }

    /// <summary>Raised with the dragged items when the user drops them from the connected list.</summary>
    public Action<List<TItem>>? OnDrop { get; set; }

    /// <summary>The items. Required; a new collection resets the list, as Dnet.Blazor does when the reference changes.</summary>
    public Prop<ICollection<TItem>?> Items { get; set; } = new((ICollection<TItem>?)null);

    /// <summary>Replaces an item's text.</summary>
    public Slot<TItem>? ListItemContent { get; set; }

    /// <summary>Content before an item's text.</summary>
    public Slot<TItem>? ItemPrefixContent { get; set; }

    /// <summary>Content after an item's text.</summary>
    public Slot<TItem>? ItemSufixContent { get; set; }

    /// <summary>What the list shows and allows. Read when the list is built.</summary>
    public ListOptions<TItem> ListOptions { get; set; } = new();

    /// <summary>The search placeholder; defaults to <see cref="ListOptions{TItem}.SearchInputPlaceHolder"/>, then the localized text.</summary>
    public string? PlaceHolder { get; set; }

    /// <summary>The search label; defaults to <see cref="ListOptions{TItem}.SearchInputLabel"/>, then the localized "Search".</summary>
    public string? Label { get; set; }

    /// <summary>Uses a filled search field by default. Set to false for the standard transparent appearance.</summary>
    public bool UsePlainControl { get; set; } = true;

    /// <summary>Raised with an item the user clicked, after its fade-out (half a second).</summary>
    public Action<TItem>? OnTransfer { get; set; }

    /// <summary>
    /// A fixed height of the list: a CSS length such as <c>"460px"</c> or <c>"60vh"</c>, or a number of pixels
    /// (<c>"460"</c>). With it the list keeps that height whatever the number of rows shown (a search, a last page), and the
    /// rows scroll in the room left. Empty, or a value that is not one length, leaves the list as Dnet.Blazor's: as tall as
    /// its container when that has a height, as its rows otherwise. Not in Dnet.Blazor (ADR-0030).
    /// </summary>
    public Prop<string?> Height { get; set; } = (string?)null;

    // The fixed height (ADR-0030): the height itself on the box, and a class for an app's own rules.

    private string RootClass() => DnetCssLength.Height(Height.Value) is null ? "dnet-list-wrapper" : "dnet-list-wrapper dnet-list-fixed-height";

    private string? RootStyle() => DnetCssLength.Height(Height.Value) is { } height ? "height: " + height : null;

    /// <summary>
    /// Replaces the rows, as Dnet.Blazor's <c>SetRowData</c>: the data a server-side search, sort or page returned,
    /// with its total and page.
    /// </summary>
    public void SetRowData(List<TItem> data, int? totalItems = null, int? page = null)
    {
        Scheduler.Batch(() =>
        {
            allNodesSelected.Value = false;
            nextId = 0;
            items = data;
            selectedRowNodes = new List<RowNode<TItem>>();
            rowNodesBk = new List<RowNode<TItem>>();

            if (ListOptions.EnablePagingination && ListOptions.EnableServerSide && totalItems is not null)
                searchModel.PaginationModel.ItemsCount = totalItems.Value;
            if (ListOptions.EnablePagingination && ListOptions.EnableServerSide && page is not null)
                searchModel.PaginationModel.CurrentPage = page.Value;
            searchModel.PaginationModel.PageSize = ListOptions.PageSize;

            BuildRowNodes();

            if (ListOptions.EnablePagingination && !ListOptions.EnableServerSide)
            {
                searchModel = new SearchModel
                {
                    PaginationModel = new PaginationModel
                    {
                        CurrentPage = items.Count > 0 ? 1 : 0,
                        ItemsCount = items.Count,
                        PageSize = ListOptions.PageSize,
                    },
                };
                AssignRangeRenderedRows();
            }

            SyncPagination();
            RowsChanged();
        });
    }

    partial void OnInit()
    {
        if (ListItemContent is null && ListOptions.DisplayValueConverter is null)
            throw new InvalidOperationException("DnetList<TItem> You must supply a value for ComponentType or for DisplayValueConverter.");

        localizer = DnetLocalization.Resolve();
        paginator = TryInject<IPaginator>(out var registered) ? registered : new Paginator.Paginator(localizer);
        dragAndDrop = TryInject<DnetListDragAndDropService<TItem>>(out var shared) ? shared : SharedDragAndDrop.Instance;
        templated = ItemPrefixContent is not null || ItemSufixContent is not null || ListItemContent is not null;
        OnCleanup(() => alive = false);

        // A new Items collection resets the list (Dnet.Blazor compares the reference in OnParametersSet).
        new Effect(() =>
        {
            var next = Items.Value ?? throw new InvalidOperationException("DnetList<TItem> requires the 'Items' parameters to be specified and non-null.");
            if (ReferenceEquals(next, itemsSource)) return;
            itemsSource = next;
            Scheduler.Batch(() => ResetItems(next));
        });
    }

    private string LabelText() => Label ?? ListOptions.SearchInputLabel ?? localizer["Common.Search"];

    private string PlaceHolderText() => PlaceHolder ?? ListOptions.SearchInputPlaceHolder ?? localizer["List.SearchPlaceholder"];

    private string SortIconClass() => sortStatus.Value switch
    {
        SortOrder.Ascending => "dnet-icon-asc",
        SortOrder.Descending => "dnet-icon-desc",
        _ => "dnet-icon-sort",
    };

    internal MountedRow MountRow(RowNode<TItem> row)
    {
        var mounted = new MountedRow(row.Selected, row.IsFadingOut);
        mountedRows[row] = mounted;
        OnCleanup(() =>
        {
            if (mountedRows.TryGetValue(row, out var current) && ReferenceEquals(current, mounted)) mountedRows.Remove(row);
        });
        return mounted;
    }

    internal string RowClass(MountedRow state) => DnetClasses.Join("dnet-list-item",
        DnetClasses.When(state.Selected.Value, "dnet-row-selected"),
        DnetClasses.When(state.FadingOut.Value, "dnet-item-fadeout"));

    internal string TextClass(string cssClass, RowNode<TItem> row) => IsDisabled(row) ? cssClass + " disabled" : cssClass;

    internal string SelectItemLabel(RowNode<TItem> row) =>
        localizer.Format("List.SelectItem", ListOptions.DisplayValueConverter?.Invoke(row.RowData));

    internal bool IsDisabled(RowNode<TItem> row) => ListOptions.DisableItem?.Invoke(row.RowData) == true;

    private void SyncRow(RowNode<TItem> row)
    {
        if (!mountedRows.TryGetValue(row, out var mounted)) return;
        mounted.Selected.Value = row.Selected;
        mounted.FadingOut.Value = row.IsFadingOut;
    }

    // RowNode is a plain class: after a bulk state change, the mounted rows' signals are brought in step in one batch.
    private void RowsChanged() => Scheduler.Batch(() =>
    {
        foreach (var pair in mountedRows)
        {
            pair.Value.Selected.Value = pair.Key.Selected;
            pair.Value.FadingOut.Value = pair.Key.IsFadingOut;
        }
    });

    private void SyncPagination()
    {
        currentPage.Value = searchModel.PaginationModel.CurrentPage;
        pageSize.Value = searchModel.PaginationModel.PageSize;
        itemsCount.Value = searchModel.PaginationModel.ItemsCount;
    }

    private void ResetItems(IEnumerable<TItem> source)
    {
        allNodesSelected.Value = false;
        nextId = -1;
        items = source.ToList();
        rowNodesBk = new List<RowNode<TItem>>();
        filteredRowNodes = new List<RowNode<TItem>>();
        hasLocalFilter = false;
        selectedRowNodes = new List<RowNode<TItem>>();
        previousSelectedRowNode = null;
        searchModel = new SearchModel
        {
            PaginationModel = new PaginationModel { CurrentPage = 1, PageSize = ListOptions.PageSize, ItemsCount = items.Count },
        };

        BuildRowNodes();
        if (ListOptions.EnablePagingination && !ListOptions.EnableServerSide) AssignRangeRenderedRows();
        SyncPagination();
        RowsChanged();
    }

    private void BuildRowNodes()
    {
        var built = new List<RowNode<TItem>>();
        foreach (var data in items)
        {
            var row = new RowNode<TItem> { RowNodeId = ++nextId, RowData = data, Show = true };
            built.Add(row);
            rowNodesBk.Add(row);
        }

        rows.Value = built;
    }

    private void AssignRangeRenderedRows()
    {
        var source = hasLocalFilter ? filteredRowNodes : rowNodesBk;
        if (searchModel.PaginationModel.ItemsCount > 0)
        {
            var range = paginator.GetRangePage(searchModel.PaginationModel.CurrentPage, searchModel.PaginationModel.PageSize, searchModel.PaginationModel.ItemsCount);
            rows.Value = source.Skip(range.Item1).Take(range.Item2).ToList();
        }
        else
        {
            rows.Value = new List<RowNode<TItem>>(source);
        }
    }

    internal void CheckboxClicked(RowNode<TItem> row)
    {
        if (IsDisabled(row)) return;
        var previous = previousSelectedRowNode;
        row.Selected = !row.Selected;
        ManageSelections(row);
        Scheduler.Batch(() =>
        {
            SyncRow(row);
            if (previous is not null && !ReferenceEquals(previous, row)) SyncRow(previous);
        });
        OnCheckboxClick?.Invoke(row.RowData);
        OnSelectionChange?.Invoke(selectedRowNodes.Select(p => p.RowData).ToList());
    }

    private void ManageSelections(RowNode<TItem> row)
    {
        if (ListOptions.MultiSelect)
        {
            if (row.Selected)
            {
                if (!selectedRowNodes.Contains(row)) selectedRowNodes.Add(row);
            }
            else
            {
                selectedRowNodes.Remove(row);
            }

            return;
        }

        if (!row.Selected)
        {
            selectedRowNodes.Remove(row);
            if (ReferenceEquals(previousSelectedRowNode, row)) previousSelectedRowNode = null;
            return;
        }

        if (previousSelectedRowNode is not null && !ReferenceEquals(previousSelectedRowNode, row))
        {
            selectedRowNodes.Remove(previousSelectedRowNode);
            previousSelectedRowNode.Selected = false;
        }

        if (!selectedRowNodes.Contains(row)) selectedRowNodes.Add(row);
        previousSelectedRowNode = row;
    }

    private void ChangeSelectAllNodes(bool value)
    {
        Scheduler.Batch(() =>
        {
            allNodesSelected.Value = value;
            selectedRowNodes = new List<RowNode<TItem>>();
            foreach (var row in rows.Peek()) row.Selected = value && !IsDisabled(row);
            if (value) selectedRowNodes.AddRange(rows.Peek().Where(row => !IsDisabled(row)));
            RowsChanged();
        });
        OnSelectionChange?.Invoke(selectedRowNodes.Select(p => p.RowData).ToList());
    }

    private void Sort()
    {
        if (!ListOptions.EnableSorting) return;
        Scheduler.Batch(() =>
        {
            sortStatus.Value = sortStatus.Peek() switch
            {
                SortOrder.None => SortOrder.Ascending,
                SortOrder.Ascending => SortOrder.Descending,
                SortOrder.Descending => SortOrder.None,
                _ => sortStatus.Peek(),
            };

            if (ListOptions.EnableServerSide)
            {
                searchModel.PaginationModel.CurrentPage = 1;
                searchModel.SortModel.ColumnName = null;
                searchModel.SortModel.Order = sortStatus.Peek();
                SyncPagination();
                return;
            }

            if (hasLocalFilter) SortTexts(filteredRowNodes);
            else SortTexts(rowNodesBk);
            AssignRangeRenderedRows();
        });

        if (ListOptions.EnableServerSide) OnSort?.Invoke(searchModel);
    }

    // Dnet.Blazor's List.Sort with an ordinal comparison. Its comparer is descending only for Descending, so returning to
    // "none" sorts ascending again (the icon shows "unsorted"); the port keeps that.
    private void SortTexts(List<RowNode<TItem>> nodes)
    {
        var order = sortStatus.Peek() == SortOrder.Descending ? -1 : 1;
        var key = ListOptions.SortedData;
        nodes.Sort((a, b) => string.Compare(key?.Invoke(a.RowData), key?.Invoke(b.RowData), StringComparison.Ordinal) * order);
    }

    private void FilterData()
    {
        Scheduler.Batch(() =>
        {
            var text = filter.Peek();
            if (ListOptions.EnableServerSide)
            {
                searchModel.PaginationModel.CurrentPage = 1;
                searchModel.SortModel.ColumnName = ListOptions.ServerSideSortColumn;
                searchModel.SortModel.Order = ListOptions.ServerSideSortOrder;
                searchModel.AdvancedFilterModels = new List<AdvancedFilterModel>();
                var columns = ListOptions.ServerSideSearchColumns ?? new List<string>();
                for (var i = 0; i < columns.Count; i++)
                {
                    searchModel.AdvancedFilterModels.Add(new AdvancedFilterModel
                    {
                        AdditionalOperator = FilterOperator.None,
                        AdditionalValue = null,
                        Column = columns[i],
                        Condition = FilterCondition.None,
                        FilterLinkCondition = i == 0 ? FilterCondition.None : FilterCondition.Or,
                        Operator = FilterOperator.Contains,
                        Type = CellDataType.Text,
                        Value = text,
                    });
                }

                SyncPagination();
                OnSearch?.Invoke(searchModel);
                return;
            }

            hasLocalFilter = !string.IsNullOrEmpty(text);
            if (!hasLocalFilter)
            {
                filteredRowNodes.Clear();
                if (ListOptions.EnablePagingination)
                {
                    searchModel = new SearchModel
                    {
                        PaginationModel = new PaginationModel { CurrentPage = 1, ItemsCount = rowNodesBk.Count, PageSize = ListOptions.PageSize },
                    };
                }
            }
            else
            {
                var search = ListOptions.SearchValueConverter ?? throw new NullReferenceException("SearchValueConverter could not be Null");
                // Dnet.Blazor compares with the current culture, ignoring case; NetWasm has no culture data (B-01), so
                // the comparison ignores case with the invariant rules.
                filteredRowNodes = rowNodesBk.Where(p => search(p.RowData)?.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (sortStatus.Peek() != SortOrder.None) SortTexts(filteredRowNodes);
                if (ListOptions.EnablePagingination)
                {
                    searchModel = new SearchModel
                    {
                        PaginationModel = new PaginationModel { CurrentPage = 1, ItemsCount = filteredRowNodes.Count, PageSize = ListOptions.PageSize },
                    };
                }
            }

            AssignRangeRenderedRows();
            SyncPagination();
        });
    }

    private void PaginationChanged(int page)
    {
        Scheduler.Batch(() =>
        {
            searchModel.PaginationModel.CurrentPage = page;
            if (ListOptions.EnableServerSide) OnPaginationChanged?.Invoke(CreatePaginationRequest(searchModel));
            else AssignRangeRenderedRows();
            SyncPagination();
            ManageSelectedNodes();
        });
    }

    private static SearchModel CreatePaginationRequest(SearchModel model) => new()
    {
        PaginationModel = new PaginationModel
        {
            CurrentPage = model.PaginationModel.CurrentPage,
            PageSize = model.PaginationModel.PageSize,
            ItemsCount = model.PaginationModel.ItemsCount,
        },
        SortModel = new SortModel { ColumnName = model.SortModel.ColumnName, Order = model.SortModel.Order },
        AdvancedFilterModels = model.AdvancedFilterModels.Select(filter => new AdvancedFilterModel
        {
            Column = filter.Column,
            Value = filter.Value,
            AdditionalValue = filter.AdditionalValue,
            Type = filter.Type,
            Operator = filter.Operator,
            AdditionalOperator = filter.AdditionalOperator,
            Condition = filter.Condition,
            DateFormat = filter.DateFormat,
            FilterLinkCondition = filter.FilterLinkCondition,
        }).ToList(),
    };

    private void ManageSelectedNodes()
    {
        var current = rows.Peek();
        var selected = current.Count(p => p.Selected);
        allNodesSelected.Value = selected == current.Count && selected != 0;
    }

    private static void AllowDrop()
    {
    }

    private void ListDragStart()
    {
        dragAndDrop.StartDrag(selectedRowNodes.Select(p => p.RowData).ToList(), ListOptions.ContainerName);
        OnDragStart?.Invoke();
    }

    internal void ItemDragStart(RowNode<TItem> row)
    {
        if (selectedRowNodes.Count == 0) selectedRowNodes.Add(row);
    }

    private void Drop()
    {
        if (dragAndDrop.FromContainer == ListOptions.ConnectedTo) OnDrop?.Invoke(dragAndDrop.TransferData);
    }

    internal async void Transfer(RowNode<TItem> row)
    {
        if (OnTransfer is null || row.IsFadingOut || IsDisabled(row)) return;
        row.IsFadingOut = true;
        SyncRow(row);
        try
        {
            await Task.Delay(500);
            if (alive) Scheduler.Batch(() => OnTransfer?.Invoke(row.RowData));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"DnetList.Transfer: {ex}");
        }
    }

    private static void PreventSearchSubmit()
    {
    }

    private static class SharedDragAndDrop
    {
        internal static readonly DnetListDragAndDropService<TItem> Instance = new();
    }
}
