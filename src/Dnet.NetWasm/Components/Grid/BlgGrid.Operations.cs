using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Components.Grid.Virtualize;
using Dnet.NetWasm.Components.Paginator;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Grid;

// The grid's operations: Dnet.Blazor's partial files (GridInitialization, TreeOperations, PaginationOperations,
// SortingOperations, FilteringOperations, GroupingOperations, SelectionOperations, MouseEvents, MaximizeOperations,
// PublicApiMethods, VirtualizationOperations), with StateHasChanged/ActiveRender replaced by the grid's version signals.
public sealed partial class BlgGrid<TItem>
{
    private static readonly List<TreeRowNode<TItem>> EmptyTreeChildren = new(0);

    private ISorting<TItem> sortingService = null!;
    private IFiltering<TItem> filteringService = null!;
    private IGrouping<TItem> groupingService = null!;
    private IAdvancedFiltering<TItem> advancedFilteringService = null!;
    private IPaginator paginatorService = null!;

    internal long nextId = -1;
    private int bodyHorizontalScrollContainerWidth;
    private TreeRowNode<TItem> treeRn = null!;
    private List<TreeRowNode<TItem>>? sourceTreeNodes;
    private TItem[]? sourceItems;
    private List<RowNode<TItem>> rowNodes = new();
    private List<RowNode<TItem>>? scratchRowNodes;
    private readonly List<int> incrementalChangedIndices = new();
    private readonly List<TreeRowNode<TItem>> incrementalChangedNodes = new();
    private readonly List<TItem> incrementalChangedValues = new();
    private int sourceItemCount;
    private Dictionary<object, int>? sourceIndicesByKey;
    private Func<TItem, object?>? indexedKeySelector;
    // Built when a row is looked up by id outside the rendered window; every update of the rows invalidates it.
    private readonly Dictionary<long, RowNode<TItem>> rowNodesById = new();
    private bool rowNodesByIdCurrent;
    // Some row has a stable key (RowKeySelector): selection is kept by key across rebuilds.
    private bool hasStableKeys;
    // A row was selected while hasStableKeys is false; SetRowDataAsync clears selection by rebuilding rows.
    private bool hasUnkeyedSelection;
    // Some rows carry span dictionaries, which a set without row-spanning columns clears.
    private bool hasSpanDictionaries;
    // Every node passes the simple (Show) or advanced (AdvShow) filters, as built: the default services' reset is skipped while no
    // filter is set, instead of walking a million nodes to set what they already have.
    private bool allShown;
    private bool allAdvShown;
    private readonly HashSet<object> selectedRowKeys = new();
    private GridLayoutSnapshot<TItem>? layoutSnapshot;
    private readonly List<string> groupByColumns = new();
    internal List<GridColumn<TItem>> gridColumns = new();
    private List<RowNode<TItem>> renderedRowNodes = new();
    private string gridClasses = "blg-arcadia-theme";
    private SearchModel searchModel = null!;
    private int activeGroups;
    private bool firstRender = true;
    private GridApi<TItem> gridApi = null!;
    private bool isDataNoInitialized;
    private bool isColumnsNoInitialized;
    private RowNode<TItem>? previousHoverRowNode;
    private bool updatingGridData;
    private bool pinnedRight;
    private bool pinnedLeft;
    internal IEnumerable<TItem> gridData = new List<TItem>();
    private bool isExpanded;
    private bool disposed;
    private IEnumerable<TItem>? gridDataSource;
    private List<GridColumn<TItem>>? gridColumnsSource;
    private GridOptions<TItem>? gridOptionsSource;
    private Signal<bool> maximized = null!;
    // The page size the user or the app chose (SetPageSizeAsync), in place of the options' until other options come.
    private int? pageSizeChoice;

    // Virtualization.
    private List<RowNode<TItem>> itemsToShow = new();
    private List<RowNode<TItem>>? scratchItemsToShow;
    private int itemsBefore;
    private int visibleItemCapacity;
    private int itemCount;
    internal const int DefaultSurfaceLimit = 4_000_000;
    private int surfaceLimit = DefaultSurfaceLimit;
    private int pageOffsetRows;
    private int virtualDataRevision;
    private float itemSize;
    private float containerSize;
    private CancellationTokenSource? refreshCts;
    private long refreshVersion;
    private long renderedRefreshVersion;
    private Exception? refreshException;
    private long virtualRequestsStarted;
    private long virtualRequestsCancelled;
    private long virtualResponsesDiscarded;
    private long virtualResponsesApplied;
    private long virtualRefreshDurationMilliseconds;
    private bool hasResolvedInitialVirtualWindow;
    private int lastRenderedGridItemCount = -1;
    private bool lastRenderedHadError;
    private int lastRenderedItemCount;
    // Dnet.Blazor keeps Blazor's placeholder count, which the grid never sets.
    private readonly int lastRenderedPlaceholderCount = 0;
    private IReadOnlyList<RowNode<TItem>> loadedItems = Array.Empty<RowNode<TItem>>();
    private int loadedItemsStartIndex;
    private ItemsProviderDelegate<RowNode<TItem>> itemsProvider = null!;

    private void RebuildLayoutSnapshot()
    {
        // A column declared without a width takes the grid's (ADR-0022).
        if (Options.ColumnWidth is > 0 and var width)
        {
            foreach (var column in gridColumns)
            {
                if (column.Width <= 0) column.Width = width;
            }
        }

        layoutSnapshot = GridLayoutSnapshot<TItem>.Create(gridColumns, Options);
    }

    private GridColumn<TItem>? FindGridColumn(string dataField) =>
        layoutSnapshot != null && layoutSnapshot.ColumnsByDataField.TryGetValue(dataField, out var column) ? column : gridColumns.Find(c => c.DataField == dataField);

    private GridColumn<TItem>? FindGridColumn(int columnId) =>
        layoutSnapshot != null && layoutSnapshot.ColumnsById.TryGetValue(columnId, out var column) ? column : gridColumns.Find(c => c.ColumnId == columnId);

    // Initialization.

    private void InitializeGridWorkingData()
    {
        gridClasses = string.IsNullOrWhiteSpace(Options.GridClass) ? "blg-arcadia-theme" : "blg-arcadia-theme " + Options.GridClass;
        searchModel = new SearchModel
        {
            PaginationModel = new PaginationModel { CurrentPage = Options.PaginationStartPage, PageSize = pageSizeChoice ?? Options.PaginationPageSize },
            GroupByColumns = new List<string>(groupByColumns),
        };
        BuildRows();
        RebuildRowIndexes();
        gridApi.RowNodes = rowNodes;
        gridApi.TreeRowNodes = treeRn;
    }

    private static TreeRowNode<TItem> InitializeTree() => new()
    {
        Data = new RowNode<TItem> { IsGroup = true, Show = false, Expanded = true },
        Children = new List<TreeRowNode<TItem>>(),
    };

    private async Task InitializeGrid()
    {
        if (layoutSnapshot is null) RebuildLayoutSnapshot();
        // Reapplying definitions must start from leaves, including when a grouping column was removed.
        if (!Options.EnableServerSideGrouping && treeRn.Children is { Count: > 0 } children && children[0].Data!.IsGroup)
            BuildRows();
        var numberOfRows = !Options.EnableServerSidePagination ? rowNodes.Count : Options.NumberOfRows;
        searchModel.PaginationModel.ItemsCount = numberOfRows;
        // In debug mode the default operations do not run.
        var treeModified = !Options.IsDebugMode && OperationsByDefault();
        RebuildGroupSums();
        if (Options.GroupDefaultExpanded && activeGroups > 0 && treeRn != null)
        {
            treeRn = ExpandCollapseTreeRowNode(treeRn, true);
            treeModified = true;
        }

        await Update(reuseBuiltRows: !treeModified);
    }

    private bool OperationsByDefault()
    {
        if (Options.GroupDefaultExpanded) isExpanded = true;
        if (!rowNodes.Any()) return false;
        var modified = false;
        if (!Options.EnableServerSideAdvancedFilter) modified |= AdvancedFilterBy();
        if (!Options.EnableServerSideFilter) modified |= FilterBy();
        if (!Options.EnableServerSideSorting) modified |= SortByDefault();
        if (!Options.EnableServerSideGrouping) modified |= GroupByDefault();
        return modified;
    }

    private bool SortByDefault()
    {
        var index = gridColumns.FindIndex(e => e.Sortable && e.SortStatus != SortOrder.None);
        if (index == -1) return false;
        _ = SortBy(gridColumns[index]);
        return true;
    }

    private bool GroupByDefault()
    {
        activeGroups = 0;
        groupByColumns.Clear();
        SyncGroupsToSearchModel();
        if (!Options.EnableGrouping) return false;
        var grouped = false;
        for (var i = 0; i < gridColumns.Count; ++i)
        {
            var index = gridColumns.FindIndex(e => e.RowGroup && e.RowGroupIndex == i);
            if (index == -1) break;
            activeGroups++;
            grouped = true;
            _ = AuxAddGroup(gridColumns[index].DataField);
        }

        return grouped;
    }

    // The row tree.

    // The rows of the data, as a new tree and, flattened, as the rows to show: a new tree is flat and shows every row, so the rows
    // are listed as they are built instead of by a walk of the tree after it.
    private void BuildRows()
    {
        var rows = new List<RowNode<TItem>>();
        TItem[]? items = null;
        var count = 0;
        treeRn = BuildRowNodes(reuse: true, rows, captureItems: !typeof(TItem).IsValueType, out items, out count);
        sourceTreeNodes = treeRn.Children;
        scratchRowNodes = null;
        rowNodes = rows;
        sourceItems = items;
        sourceItemCount = count;
        PruneExpandedDetails(rows);
    }

    // With reuse, a row whose stable key was in the previous data keeps its node, reset as a new one: the cells mounted for it stay,
    // and only those whose values changed are written.
    private TreeRowNode<TItem> BuildRowNodes(bool reuse = false, List<RowNode<TItem>>? rows = null) =>
        BuildRowNodes(reuse, rows, captureItems: false, out _, out _);

    private TreeRowNode<TItem> BuildRowNodes(bool reuse, List<RowNode<TItem>>? rows, bool captureItems, out TItem[]? capturedItems, out int nonNullCount)
    {
        var tree = InitializeTree();
        var children = tree.Children!;
        var previous = reuse ? PreviousRowNodesByKey() : null;
        // Read once: the options are a property's value, and there may be a million rows.
        var keySelector = Options.RowKeySelector;
        indexedKeySelector = keySelector;
        var usedStableKeys = sourceIndicesByKey = keySelector is null ? null : new Dictionary<object, int>();
        hasStableKeys = false;
        hasUnkeyedSelection = false;
        allShown = allAdvShown = true;
        // New rows: the default filter and sort caches belong to the old ones.
        (filteringService as Filtering<TItem>)?.Forget();
        (advancedFilteringService as AdvancedFiltering<TItem>)?.Forget();
        (sortingService as Sorting<TItem>)?.Forget();

        if (keySelector is null && previous is null && gridData is List<TItem> fastList)
        {
            var n = fastList.Count;
            var items = captureItems && n > 0 ? new TItem[n] : null;
            var count = 0;
#if NET8_0_OR_GREATER
            CollectionsMarshal.SetCount(children, n);
            var childSpan = CollectionsMarshal.AsSpan(children);
            var srcSpan = CollectionsMarshal.AsSpan(fastList);
            Span<RowNode<TItem>> rowSpan = default;
            if (rows is not null)
            {
                CollectionsMarshal.SetCount(rows, n);
                rowSpan = CollectionsMarshal.AsSpan(rows);
            }

            var id = nextId;
            for (var i = 0; i < n; i++)
            {
                var data = srcSpan[i];
                if (data is not null) count++;
                if (items is not null) items[i] = data;
                var rowNode = new RowNode<TItem>
                {
                    RowNodeId = ++id,
                    BuiltByGrid = true,
                    RowData = data,
                    Show = true,
                    Expanded = true,
                    AdvShow = true,
                    SourceIndex = i,
                };
                childSpan[i] = new TreeRowNode<TItem> { Data = rowNode, Children = EmptyTreeChildren, ColumnName = "" };
                if (rows is not null) rowSpan[i] = rowNode;
            }

            nextId = id;
#else
            children.Capacity = n;
            if (rows is not null) rows.Capacity = n;
            var id = nextId;
            for (var i = 0; i < n; i++)
            {
                var data = fastList[i];
                if (data is not null) count++;
                if (items is not null) items[i] = data;
                var rowNode = new RowNode<TItem>
                {
                    RowNodeId = ++id,
                    BuiltByGrid = true,
                    RowData = data,
                    Show = true,
                    Expanded = true,
                    AdvShow = true,
                    SourceIndex = i,
                };
                children.Add(new TreeRowNode<TItem> { Data = rowNode, Children = EmptyTreeChildren, ColumnName = "" });
                rows?.Add(rowNode);
            }

            nextId = id;
#endif
            capturedItems = items;
            nonNullCount = count;
            return tree;
        }

        if (gridData is ICollection<TItem> collection)
        {
            children.Capacity = collection.Count;
            if (rows is not null) rows.Capacity = collection.Count;
            usedStableKeys?.EnsureCapacity(collection.Count);
        }

        var sourceIndex = 0;
        var generalNonNull = 0;
        if (gridData is List<TItem> list)
        {
            for (var i = 0; i < list.Count; i++) Add(list[i]);
        }
        else
        {
            foreach (var data in gridData) Add(data);
        }

        if (captureItems && rows is { Count: > 0 })
        {
            var items = new TItem[rows.Count];
            for (var i = 0; i < rows.Count; i++) items[i] = rows[i].RowData!;
            capturedItems = items;
        }
        else
        {
            capturedItems = null;
        }

        nonNullCount = generalNonNull;
        return tree;

        void Add(TItem data)
        {
            if (data is not null) generalNonNull++;
            var stableKey = keySelector?.Invoke(data);
            // A stable key must be unique; a duplicated one falls back to the row id.
            if (stableKey is not null && !usedStableKeys!.TryAdd(stableKey, sourceIndex)) stableKey = null;
            var rowNodeId = GetId();
            if (stableKey is not null) hasStableKeys = true;
            RowNode<TItem> rowNode;
            if (stableKey is not null && previous is not null && previous.Remove(stableKey, out var reused))
            {
                reused.ResetForReuse(rowNodeId, data);
                rowNode = reused;
            }
            else
            {
                rowNode = new RowNode<TItem>
                {
                    RowNodeId = rowNodeId,
                    StableKey = stableKey,
                    BuiltByGrid = true,
                    RowData = data,
                    Show = true,
                    Expanded = true,
                    AdvShow = true,
                };
            }

            rowNode.SourceIndex = sourceIndex++;

            children.Add(new TreeRowNode<TItem> { Data = rowNode, Children = EmptyTreeChildren, ColumnName = "" });
            rows?.Add(rowNode);
        }
    }

    private Dictionary<object, RowNode<TItem>>? PreviousRowNodesByKey()
    {
        if (Options.RowKeySelector is null || !hasStableKeys || treeRn is null) return null;
        var previous = new Dictionary<object, RowNode<TItem>>(rowNodes.Count);
        foreach (var rowNode in GetAllRowNodes())
        {
            if (!rowNode.IsGroup && rowNode.StableKey is not null) previous[rowNode.StableKey] = rowNode;
        }

        return previous;
    }

    // The rows in display order: every node, children of expanded ones, depth first; a group gets its value and level on the way.
    // One list for the whole tree (a list per node cost a million lists), with the nodes `include` accepts.
    private List<RowNode<TItem>> FlattenTree(TreeRowNode<TItem> tree, int level, Predicate<RowNode<TItem>>? include = null)
    {
        var list = new List<RowNode<TItem>>(Math.Max(16, rowNodes.Count));
        Flatten(tree, level, list, include);
        return list;
    }

    private static void Flatten(TreeRowNode<TItem> tree, int level, List<RowNode<TItem>> list, Predicate<RowNode<TItem>>? include)
    {
        var data = tree.Data!;
        if (data.IsGroup)
        {
            data.GroupValue = tree.Value;
            data.Level = level;
        }

        if (include is null || include(data)) list.Add(data);
        if (!data.Expanded) return;
        var children = tree.Children!;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var childData = child.Data!;
            // A row without children is added in place: a call per row costs as much as the rest of the walk.
            if (!childData.IsGroup && child.Children!.Count == 0)
            {
                if (include is null || include(childData)) list.Add(childData);
            }
            else
            {
                Flatten(child, level + 1, list, include);
            }
        }
    }

    private long GetId() => ++nextId;

    // The visible rows changed: the id index is built again when needed, and rows with a stable key get back their selection.
    private void RebuildRowIndexes()
    {
        rowNodesByIdCurrent = false;
        if (!hasStableKeys) return;
        foreach (var rowNode in rowNodes)
        {
            if (rowNode.IsGroup || rowNode.StableKey is null) continue;
            rowNode.SelectThisNode(selectedRowKeys.Contains(rowNode.StableKey));
        }
    }

    // A clicked row is rendered: the window is searched first, and the index of every visible row is built only for the others.
    private RowNode<TItem>? FindRowNode(long rowNodeId)
    {
        foreach (var rowNode in itemsToShow)
        {
            if (rowNode.RowNodeId == rowNodeId) return rowNode;
        }

        if (!rowNodesByIdCurrent)
        {
            rowNodesById.Clear();
            rowNodesById.EnsureCapacity(rowNodes.Count);
            foreach (var rowNode in rowNodes) rowNodesById[rowNode.RowNodeId] = rowNode;
            rowNodesByIdCurrent = true;
        }

        return rowNodesById.TryGetValue(rowNodeId, out var found) ? found : null;
    }

    private void CaptureSelectionKeys()
    {
        // Without stable keys there is nothing to keep: a walk of a million nodes on every selection change is skipped.
        if (!hasStableKeys) return;
        foreach (var rowNode in GetAllRowNodes())
        {
            if (rowNode.IsGroup || rowNode.StableKey is null) continue;
            if (rowNode.IsSelected()) selectedRowKeys.Add(rowNode.StableKey);
            else selectedRowKeys.Remove(rowNode.StableKey);
        }
    }

    // Every node of the tree, depth first, with one stack instead of an iterator per node.
    private IEnumerable<RowNode<TItem>> GetAllRowNodes()
    {
        if (treeRn is null) return rowNodes;
        return Traverse(treeRn);

        static IEnumerable<RowNode<TItem>> Traverse(TreeRowNode<TItem> root)
        {
            var stack = new Stack<TreeRowNode<TItem>>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var tree = stack.Pop();
                if (tree.Data is not null) yield return tree.Data;
                if (tree.Children is null) continue;
                for (var i = tree.Children.Count - 1; i >= 0; i--) stack.Push(tree.Children[i]);
            }
        }
    }

    private static TreeRowNode<TItem> SelectTreeRowNode(TreeRowNode<TItem> tree, bool select)
    {
        tree.Data!.SelectThisNode(select);
        foreach (var subtree in tree.Children!) SelectTreeRowNode(subtree, select);
        return tree;
    }

    private static TreeRowNode<TItem> ExpandCollapseTreeRowNode(TreeRowNode<TItem> tree, bool expandCollapse)
    {
        tree.Data!.Expanded = expandCollapse;
        foreach (var subtree in tree.Children!) ExpandCollapseTreeRowNode(subtree, expandCollapse);
        return tree;
    }

    private void AuxChangeSelectAllNodes(TreeRowNode<TItem> tree, bool value)
    {
        var disabledRow = tree.Data!.RowData != null && Options.DisableRow?.Invoke(tree.Data.RowData) == true;
        tree.Data.SelectThisNode(value && !disabledRow);
        foreach (var subtree in tree.Children!) AuxChangeSelectAllNodes(subtree, value);
    }

    // Pagination.

    private void GoToPage(int currentPage) => _ = PaginationChanged(currentPage);

    private async Task PaginationChanged(int currentPage)
    {
        searchModel.PaginationModel.CurrentPage = currentPage;
        if (Options.EnableServerSidePagination) OnPaginationChanged?.Invoke(searchModel);
        else await AssignRangeRenderedRows();
        Changed();
    }

    private void PageSizeSelected(int pageSize) => _ = SetPageSizeAsync(pageSize);

    /// <summary>Shows a page of the grid, as the paginator does. Not in Dnet.Blazor (ADR-0020).</summary>
    public Task GoToPageAsync(int page)
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, "Pages start at 1.");
        return PaginationChanged(page);
    }

    /// <summary>
    /// Changes the rows per page and goes back to the first page, as the paginator's page-size buttons do
    /// (<see cref="GridOptions{TItem}.PaginationPageSizeOptions"/>). The size stays until the grid is given other options.
    /// With server-side pagination the grid raises <see cref="OnPaginationChanged"/>. Not in Dnet.Blazor (ADR-0020).
    /// </summary>
    public async Task SetPageSizeAsync(int pageSize)
    {
        if (pageSize < 1) throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "A page has at least one row.");
        if (searchModel.PaginationModel.PageSize == pageSize) return;
        pageSizeChoice = pageSize;
        searchModel.PaginationModel.PageSize = pageSize;
        await PaginationChanged(1);
    }

    private async Task AssignRangeRenderedRows()
    {
        if (Options.Pagination)
        {
            var currentPage = searchModel.PaginationModel.CurrentPage;
            var pageSize = searchModel.PaginationModel.PageSize;
            var count = searchModel.PaginationModel.ItemsCount;
            if (currentPage <= 0) currentPage = 1;
            var (startIndex, length) = paginatorService.GetRangePage(currentPage, pageSize, count);
            renderedRowNodes = WithDetailRows(rowNodes.GetRange(startIndex, length));
        }
        else
        {
            renderedRowNodes = WithDetailRows(rowNodes);
        }

        ManageGridCellSpanning();
        gridApi.RenderedRowNodes = renderedRowNodes;
        if (Options.UseVirtualization)
        {
            SeedInitialVirtualWindow();
            if (!firstRender) await DefaultVirtualization();
        }
        else
        {
            itemsToShow = renderedRowNodes;
        }

        Changed();
    }

    // Sorting.

    private void OnSortBy(string dataField) => _ = SortByColumn(dataField);

    private async Task SortByColumn(string dataField)
    {
        if (!rowNodes.Any() || treeRn == null) return;
        var gridColumn = FindGridColumn(dataField);
        if (gridColumn is null) return;
        sortingService.UpdateOrder(gridColumns, gridColumn);
        searchModel.PaginationModel.CurrentPage = 1;
        await SortBy(gridColumn);
        await Update();
    }

    private async Task SortBy(GridColumn<TItem> gridColumn)
    {
        var cellParams = new CellParams<TItem> { GridApi = gridApi };
        if (gridColumn.SortStatus == SortOrder.None && !Options.EnableServerSideSorting)
        {
            InitializeGridWorkingData();
            await InitializeGrid();
            return;
        }

        searchModel.SortModel = new SortModel { ColumnName = gridColumn.DataField, Order = gridColumn.SortStatus };
        if (Options.EnableServerSideSorting) OnSortingChanged?.Invoke(searchModel);
        else if (groupByColumns.Contains(gridColumn.DataField))
        {
            treeRn = sortingService.SortGroupingBy(treeRn, gridColumn, cellParams);
        }
        else
        {
            treeRn = sortingService.SortBy(treeRn, gridColumn, cellParams);
            if (SortsNullsLast(gridColumn)) MoveNullsLast(treeRn, gridColumn, cellParams);
        }
    }

    // GridOptions.NullValueSortedToEnd (ADR-0022). The sorting service takes a row without a value as the smallest one, as
    // Dnet.Blazor does: last when descending already, first when ascending. Ascending, those rows are moved after the others,
    // in the order they had.
    private bool SortsNullsLast(GridColumn<TItem> column) =>
        Options.NullValueSortedToEnd && column.SortStatus == SortOrder.Ascending && (column.CellDataFn is not null || column.HasTypedData);

    private static void MoveNullsLast(TreeRowNode<TItem> tree, GridColumn<TItem> column, CellParams<TItem> cellParams)
    {
        var children = tree.Children;
        if (children is null || children.Count == 0) return;
        if (children[0].Data!.IsGroup)
        {
            foreach (var child in children) MoveNullsLast(child, column, cellParams);
            return;
        }

        cellParams.GridColumn = column;
        List<TreeRowNode<TItem>>? withValue = null;
        List<TreeRowNode<TItem>>? withoutValue = null;
        for (var i = 0; i < children.Count; i++)
        {
            var node = children[i];
            cellParams.RowData = node.Data!.RowData;
            cellParams.RowNode = node.Data;
            if (column.HasTypedData ? column.TypedHasValue(node.Data.RowData) : column.CellDataFn!(cellParams) is not null)
            {
                withValue?.Add(node);
                continue;
            }

            if (withoutValue is null)
            {
                withoutValue = new List<TreeRowNode<TItem>>();
                withValue = new List<TreeRowNode<TItem>>(children.Count);
                for (var j = 0; j < i; j++) withValue.Add(children[j]);
            }

            withoutValue.Add(node);
        }

        if (withoutValue is null || withValue!.Count == 0) return;
        withValue.AddRange(withoutValue);
        // Another list: the sorting service's keys for the old one no longer describe the order.
        tree.Children = withValue;
    }

    // Filtering.

    private bool FilterBy()
    {
        if (Options.EnableServerSideFilter)
        {
            return AdvancedFilterBy();
        }

        var filterList = new List<FilterModel>();
        foreach (var gridColumn in gridColumns)
        {
            if (gridColumn.CellDataType != CellDataType.None && !string.IsNullOrEmpty(gridColumn.Filter) && FilterText(gridColumn) is { } filter)
                filterList.Add(new FilterModel { Filter = filter, DataDield = gridColumn.DataField, Type = gridColumn.CellDataType });
        }

        var modified = false;
        if (filterList.Count > 0 || !allShown || filteringService.GetType() != typeof(Filtering<TItem>))
        {
            treeRn = filteringService.FilterBy(treeRn, filterList, gridColumns, new CellParams<TItem> { GridApi = gridApi });
            allShown = filterList.Count == 0;
            modified = true;
            ResetAggregates();
        }

        OnFilterChanged?.Invoke(searchModel);
        return modified;
    }

    // With localized booleans (ADR-0022) a boolean column's filter field takes the words its cells show. The filtering service
    // looks for the text in "True" and "False": a text found in one of the two words becomes that value, and one found in both
    // filters nothing (null).
    private string? FilterText(GridColumn<TItem> column)
    {
        var text = column.Filter!;
        if (column.CellDataType != CellDataType.Boolean || !Options.LocalizeBooleans) return text;
        var inTrue = localizer["Grid.True"].Contains(text, StringComparison.CurrentCultureIgnoreCase);
        var inFalse = localizer["Grid.False"].Contains(text, StringComparison.CurrentCultureIgnoreCase);
        if (inTrue && inFalse) return null;
        return inTrue ? bool.TrueString : inFalse ? bool.FalseString : text;
    }

    private bool AdvancedFilterBy()
    {
        searchModel.AdvancedFilterModels = new List<AdvancedFilterModel>();
        if (Options.EnableServerSideFilter)
        {
            foreach (var gridColumn in gridColumns)
            {
                if (gridColumn.CellDataType == CellDataType.None || string.IsNullOrEmpty(gridColumn.Filter)) continue;
                var filterOperator = gridColumn.CellDataType switch
                {
                    CellDataType.Number => FilterOperator.Equals,
                    CellDataType.Boolean => FilterOperator.Equals,
                    _ => FilterOperator.Contains,
                };
                searchModel.AdvancedFilterModels.Add(new AdvancedFilterModel
                {
                    AdditionalOperator = FilterOperator.None, AdditionalValue = null, Column = gridColumn.DataField, Condition = FilterCondition.None,
                    Operator = filterOperator, Type = gridColumn.CellDataType, Value = FilterText(gridColumn) ?? gridColumn.Filter,
                });
            }
        }

        var advancedFilterList = gridColumns.Where(e => e.CellDataType != CellDataType.None && !string.IsNullOrEmpty(e.AdvancedFilterModel.Value))
            .Select(e => e.AdvancedFilterModel).ToList();
        searchModel.AdvancedFilterModels.AddRange(advancedFilterList);
        var modified = false;
        if (!Options.EnableServerSideAdvancedFilter
            && (advancedFilterList.Count > 0 || !allAdvShown || advancedFilteringService.GetType() != typeof(AdvancedFiltering<TItem>)))
        {
            treeRn = advancedFilteringService.FilterBy(treeRn, advancedFilterList, gridColumns, new CellParams<TItem> { GridApi = gridApi });
            allAdvShown = advancedFilterList.Count == 0;
            modified = true;
            ResetAggregates();
        }

        OnAdvancedFilterChanged?.Invoke(searchModel);
        return modified;
    }

    private void OnAdvancedFilter() => _ = AdvancedFilterChanged();

    private async Task AdvancedFilterChanged()
    {
        searchModel.PaginationModel.CurrentPage = 1;
        AdvancedFilterBy();
        await Update();
    }

    private void OnFilter() => _ = FilterChanged();

    private async Task FilterChanged()
    {
        searchModel.PaginationModel.CurrentPage = 1;
        FilterBy();
        await Update();
    }

    /// <summary>Converts simple filters to advanced filters, as the grid does for server-side filtering.</summary>
    public List<AdvancedFilterModel> ConverToAdvancedFilter(List<FilterModel> filterModels)
    {
        var advancedFilterModels = new List<AdvancedFilterModel>();
        foreach (var filterModel in filterModels)
        {
            var filterOperator = filterModel.Type switch
            {
                CellDataType.Number => FilterOperator.Equals,
                CellDataType.Boolean => FilterOperator.Equals,
                _ => FilterOperator.Contains,
            };
            advancedFilterModels.Add(new AdvancedFilterModel
            {
                AdditionalOperator = FilterOperator.None, AdditionalValue = null, Column = filterModel.DataDield, Condition = FilterCondition.None,
                Operator = filterOperator, Type = filterModel.Type, Value = filterModel.Filter,
            });
        }

        return advancedFilterModels;
    }

    /// <summary>Clears every simple and advanced filter and rebuilds the rows.</summary>
    public async Task DeselectAllFiltered()
    {
        foreach (var gridColumn in gridColumns.Where(column => column.CellDataType != CellDataType.None))
        {
            gridColumn.Filter = "";
            var filterModel = gridColumn.AdvancedFilterModel;
            filterModel.AdditionalValue = filterModel.Value = "";
            filterModel.AdditionalOperator = FilterOperator.None;
            filterModel.Operator = Options.DefaultAdvancedFilterOperator;
            filterModel.Condition = FilterCondition.None;
            filterModel.FilterLinkCondition = FilterCondition.And;
        }

        treeRn = BuildRowNodes();
        sourceTreeNodes = treeRn.Children;
        sourceItems = !typeof(TItem).IsValueType && sourceTreeNodes is { Count: > 0 }
            ? CaptureSourceItems(sourceTreeNodes)
            : null;
        scratchRowNodes = null;
        RebuildGroupSums();
        await Update();
    }

    // Grouping.

    private void AddGroup(string columnName) => _ = AddGroupAsync(columnName);

    private async Task AddGroupAsync(string columnName)
    {
        if (!rowNodes.Any() || treeRn == null) return;
        activeGroups++;
        searchModel.PaginationModel.CurrentPage = 1;
        await AuxAddGroup(columnName);
        if (Options.GroupDefaultExpanded && treeRn != null) treeRn = ExpandCollapseTreeRowNode(treeRn, true);
        RebuildGroupSums();
        ReapplyActiveFiltersAfterGrouping();
        await Update();
    }

    private Task AuxAddGroup(string dataField)
    {
        if (groupByColumns.Contains(dataField)) return Task.CompletedTask;
        groupByColumns.Add(dataField);
        SyncGroupsToSearchModel();
        (sortingService as Sorting<TItem>)?.Forget();
        if (Options.EnableServerSideGrouping)
        {
            sourceTreeNodes = null;
            sourceItems = null;
            OnGroupingChanged?.Invoke(new GroupModel { ColumnName = dataField, Operation = GroupOperation.Add });
            return Task.CompletedTask;
        }

        if (groupingService is not Grouping<TItem>)
        {
            sourceTreeNodes = null;
            sourceItems = null;
        }

        var lastId = nextId;
        var gridColumn = FindGridColumn(dataField);
        if (gridColumn is null) return Task.CompletedTask;
        treeRn = groupingService.AddGroupByColumn(treeRn, gridColumn, gridColumns, ref lastId, new CellParams<TItem> { GridApi = gridApi });
        nextId = lastId;
        return Task.CompletedTask;
    }

    private void DeleteGroup(string columnName) => _ = DeleteGroupAsync(columnName);

    private async Task DeleteGroupAsync(string columnName)
    {
        if (!rowNodes.Any() || treeRn == null) return;
        activeGroups--;
        searchModel.PaginationModel.CurrentPage = 1;
        AuxDeleteGroup(columnName);
        RebuildGroupSums();
        ReapplyActiveFiltersAfterGrouping();
        await Update();
    }

    private void AuxDeleteGroup(string dataField)
    {
        groupByColumns.Remove(dataField);
        SyncGroupsToSearchModel();
        if (Options.EnableServerSideGrouping)
        {
            OnGroupingChanged?.Invoke(new GroupModel { ColumnName = dataField, Operation = GroupOperation.Delete });
            return;
        }

        var lastId = nextId;
        var gridColumn = FindGridColumn(dataField);
        if (gridColumn is null) return;
        treeRn = groupingService.RemoveGroupByColumn(treeRn, gridColumn, gridColumns, ref lastId, new CellParams<TItem> { GridApi = gridApi });
        nextId = lastId;
    }

    // Grouping changes the tree's shape, not the visibility of a row: filters run again only when some are active.
    private void ReapplyActiveFiltersAfterGrouping()
    {
        if (Options.EnableServerSideFilter || HasActiveSimpleFilters()) FilterBy();
        if (Options.EnableServerSideAdvancedFilter || HasActiveAdvancedFilters()) AdvancedFilterBy();
    }

    internal bool HasActiveSimpleFilters() => gridColumns.Any(column => column.CellDataType != CellDataType.None && !string.IsNullOrWhiteSpace(column.Filter));

    internal bool HasActiveAdvancedFilters() => gridColumns.Any(column =>
        column.CellDataType != CellDataType.None &&
        (!string.IsNullOrWhiteSpace(column.AdvancedFilterModel?.Value) || !string.IsNullOrWhiteSpace(column.AdvancedFilterModel?.AdditionalValue)));

    private void ExpandCollapseFromHeader(bool expanded) => _ = ExpandCollapse(expanded);

    /// <summary>Expands or collapses every group.</summary>
    public Task ExpandCollapse(bool expanded) => expanded ? ExpandAll() : CollapseAll();

    /// <summary>Expands every group.</summary>
    public async Task ExpandAll()
    {
        treeRn = ExpandCollapseTreeRowNode(treeRn, true);
        isExpanded = true;
        await Update();
    }

    /// <summary>Collapses every group.</summary>
    public async Task CollapseAll()
    {
        treeRn = ExpandCollapseTreeRowNode(treeRn, false);
        treeRn.Data!.Expanded = true;
        isExpanded = false;
        searchModel.PaginationModel.CurrentPage = 1;
        await Update();
    }

    private void ChangeExpanded(long id)
    {
        var index = rowNodes.FindIndex(rowNode => rowNode.RowNodeId == id);
        if (index < 0) return;
        rowNodes[index].Expanded = !rowNodes[index].Expanded;
        _ = Update();
    }

    // Selection and clicks.

    private void CellClicked(CellClikedEventData cellClikedEventData)
    {
        CellsChanged();
        var gridColumn = FindGridColumn(cellClikedEventData.CellId);
        var rowNode = FindRowNode(cellClikedEventData.RowNodeId);
        if (gridColumn is null || rowNode is null) return;
        OnCellClicked?.Invoke(new CellClikedData<TItem>
        {
            ColumnId = gridColumn.ColumnId,
            ColumnOrder = gridColumn.ColumnOrder,
            HeaderName = gridColumn.HeaderName,
            DataField = gridColumn.DataField,
            AdvancedFilterModel = gridColumn.AdvancedFilterModel,
            RowNode = rowNode,
        });
    }

    private void RowClicked(long rowNodeId)
    {
        var rowNode = FindRowNode(rowNodeId);
        if (rowNode is null) return;
        CellsChanged();
        OnRowClicked?.Invoke(rowNode);
    }

    private void RowDoubleClicked(long rowNodeId)
    {
        var rowNode = FindRowNode(rowNodeId);
        if (rowNode is null) return;
        OnRowDoubleClicked?.Invoke(rowNode);
    }

    private void SelectionChanged(List<long> rowNodeIds)
    {
        if (!hasStableKeys) hasUnkeyedSelection = true;
        CellsChanged();
        CaptureSelectionKeys();
        OnSelectionChanged?.Invoke(rowNodes.Where(p => p.RowData is not null && p.IsSelected()).ToList());
    }

    private void ChangeSelectAllNodes(bool value)
    {
        if (!rowNodes.Any() || treeRn == null) return;
        if (!hasStableKeys) hasUnkeyedSelection = value;
        AuxChangeSelectAllNodes(treeRn, value);
        CaptureSelectionKeys();
        // Dnet.Blazor replaces the grid's rows with this walk of the tree: the selected (or the unselected) nodes of the expanded
        // groups, the tree's own root first, without the rows DisableRow leaves unselected and with the ones the filters hide.
        // The pages that follow are then cut from that list, a row off. The walk is only the event's rows here.
        var selectedRowNodes = value
            ? FlattenTree(treeRn, 0, static e => (e.IsSelected() && e.RowData != null && !e.IsGroup) || (e.IsSelected() && e.IsGroup))
            : new List<RowNode<TItem>>();
        centerBody?.SelectallNotify(value);
        Changed();
        OnSelectionChanged?.Invoke(selectedRowNodes.Where(p => p.RowData is not null).ToList());
    }

    /// <summary>Selects every row except the ones <see cref="GridOptions{TItem}.DisableRow"/> disables, as the header checkbox does.</summary>
    public async Task SelectAll()
    {
        if (!hasStableKeys) hasUnkeyedSelection = true;
        AuxChangeSelectAllNodes(treeRn, true);
        CaptureSelectionKeys();
        await Update();
    }

    /// <summary>Clears the selection.</summary>
    public async Task DeselectAll()
    {
        hasUnkeyedSelection = false;
        treeRn = SelectTreeRowNode(treeRn, false);
        CaptureSelectionKeys();
        await Update();
    }

    /// <summary>The selected rows currently visible in the grid.</summary>
    public List<RowNode<TItem>> GetSelectedNodes() => GetSelectedNodes(visibleOnly: true);

    /// <summary>The selected rows; with <paramref name="visibleOnly"/> false, also those filtered out or collapsed.</summary>
    public List<RowNode<TItem>> GetSelectedNodes(bool visibleOnly) =>
        (visibleOnly ? rowNodes : GetAllRowNodes()).Where(rowNode => rowNode.IsSelected()).ToList();

    // Mouse (row hover from the bodies is not raised in Dnet.Blazor 6.2.1).

    private void MouseOverLeft(long rowNodeId) => MouseOver(rowNodeId);

    private void MouseOverCenter(long rowNodeId) => MouseOver(rowNodeId);

    private void MouseOverRight(long rowNodeId) => MouseOver(rowNodeId);

    private void MouseOver(long rowNodeId)
    {
        if (updatingGridData) return;
        var rowNode = rowNodes.FirstOrDefault(p => p.RowNodeId == rowNodeId);
        if (previousHoverRowNode != null && rowNodeId == -1) previousHoverRowNode.HoverThisNode(false);
        if (rowNodeId != -1)
        {
            rowNode?.HoverThisNode(true);
            previousHoverRowNode = rowNode;
        }

        Changed();
    }

    /// <summary>
    /// Kept for compatibility. Dnet.Blazor ends a column resize when the pointer leaves the grid; here the resize handle keeps the
    /// pointer until it is released (BlgGrid.Resize.cs), so there is nothing to end.
    /// </summary>
    public void MouseLeave()
    {
    }

    // Maximize.

    private void ToggleMaximized() => UserMaximized(!maximized.Peek());

    // The user's own change (the button, Escape from the grid's script): the state is written and the app is told, once.
    private void UserMaximized(bool value)
    {
        if (maximized.Peek() == value) return;
        maximized.Value = value;
        MaximizedChanged?.Invoke(value);
    }

    /// <summary>Maximizes the grid or brings it back from code; <see cref="MaximizedChanged"/> is not raised (ADR-0023).</summary>
    public void SetMaximized(bool value)
    {
        if (maximized is null) DefaultMaximized = value;
        else maximized.Value = value;
    }

    /// <summary>Brings a maximized grid back from code; <see cref="MaximizedChanged"/> is not raised.</summary>
    public void RestoreFromMaximized() => SetMaximized(false);

    /// <summary>
    /// The grid's current search model: the page, the filters, the sort and the grouped columns
    /// (<see cref="SearchModel.GroupByColumns"/>), as the server-side events receive it (ADR-0023).
    /// </summary>
    public SearchModel GetSearchModel() => searchModel;

    // The search model carries the grouped columns, in a list of its own each time: an event's handler may keep the model.
    private void SyncGroupsToSearchModel() => searchModel.GroupByColumns = new List<string>(groupByColumns);

    // Public API.

    /// <summary>Replaces existing rows by their unique, non-null RowKeySelector keys. Pass new row values.
    /// A List data source is updated in place. Other enumerable sources are materialized for the update.
    /// An unknown or repeated key rejects the complete batch.</summary>
    public async Task UpdateRowsByKeyAsync(IReadOnlyList<TItem> replacements)
    {
        if (replacements is null) throw new ArgumentNullException(nameof(replacements));
        if (replacements.Count == 0) return;
        var selectKey = Options.RowKeySelector ?? throw new InvalidOperationException("Set RowKeySelector before updating by key.");
        var data = gridData as List<TItem> ?? gridData.ToList();
        if (!ReferenceEquals(indexedKeySelector, selectKey) || sourceIndicesByKey is null || sourceIndicesByKey.Count != data.Count)
            throw new InvalidOperationException("Updating by key requires unique, non-null keys for every source row.");

        var indices = new int[replacements.Count];
        for (var i = 0; i < replacements.Count; i++)
        {
            var key = selectKey(replacements[i]);
            if (key is null || !sourceIndicesByKey.TryGetValue(key, out indices[i]) || !Equals(key, selectKey(data[indices[i]])))
                throw new ArgumentException("The update contains an unknown row key.", nameof(replacements));
        }
        // Filtered views patch rows in source order. Validate before changing the source.
        var sorted = (int[])indices.Clone();
        Array.Sort(sorted);
        for (var i = 1; i < sorted.Length; i++)
            if (sorted[i] == sorted[i - 1]) throw new ArgumentException("The update repeats a row key.", nameof(replacements));
        for (var i = 0; i < indices.Length; i++) data[indices[i]] = replacements[i];
        if (!TryUpdateRowDataIncrementally(data, sorted)) await ReplaceRowDataAsync(data, null, null);
    }

    /// <summary>Replaces the rows' data (server-side operations), with the total and the current page for server-side pagination.</summary>
    public async Task SetRowDataAsync(List<TItem> data, int? totalItems = null, int? currentPage = null)
    {
        if (totalItems is null && currentPage is null && TryUpdateRowDataIncrementally(data)) return;
        await ReplaceRowDataAsync(data, totalItems, currentPage);
    }

    private async Task ReplaceRowDataAsync(List<TItem> data, int? totalItems, int? currentPage)
    {
        CaptureSelectionKeys();
        hasResolvedInitialVirtualWindow = false;
        nextId = -1;
        gridData = data;
        BuildRows();
        RebuildRowIndexes();
        if (Options.EnableServerSidePagination && totalItems != null) searchModel.PaginationModel.ItemsCount = totalItems.Value;
        if (Options.EnableServerSidePagination && currentPage != null) searchModel.PaginationModel.CurrentPage = currentPage.Value;
        searchModel.PaginationModel.PageSize = pageSizeChoice ?? Options.PaginationPageSize;
        var treeModified = gridData.Any() && OperationsByDefault();
        RebuildGroupSums();
        centerBody?.SelectallNotify(false);
        // The rows' objects may be the same ones changed in place: the mounted cells compute their values again and write the
        // ones that differ.
        CellDataChanged();
        await Update(reuseBuiltRows: !treeModified);
    }

    // Updates a small batch of changed items in place on a client-side grid (flat, sorted, filtered, or grouped with unchanged
    // group keys) without rebuilding all row nodes or re-running filters/sorts/groups over unchanged rows. Falls back to the full
    // rebuild whenever structure, keys, group memberships or custom services require it.
    private bool TryUpdateRowDataIncrementally(List<TItem> data, int[]? suppliedIndices = null)
    {
        if (typeof(TItem).IsValueType) return false;
        if (treeRn is null || sourceTreeNodes is null || sourceItems is null || data is null
            || data.Count != sourceTreeNodes.Count || sourceItems.Length != data.Count || data.Count == 0)
            return false;
        var options = Options;
        if (options.IsDebugMode || options.Pagination || options.EnableServerSidePagination || options.EnableServerSideFilter
            || options.EnableServerSideAdvancedFilter || options.EnableServerSideSorting || options.EnableServerSideGrouping)
            return false;
        if (itemsProvider != (ItemsProviderDelegate<RowNode<TItem>>)DefaultItemsProvider) return false;
        if (hasSpanDictionaries || gridColumns.Exists(static c => c.RowSpanFn != null)) return false;
        if (!hasStableKeys && hasUnkeyedSelection) return false;
        // The rows that hold a detail panel's space are listed by the full update.
        if (HasExpandedDetails) return false;

        var hasSimpleFilter = HasActiveSimpleFilters();
        var hasAdvancedFilter = HasActiveAdvancedFilters();
        if (!hasSimpleFilter && !allShown) return false;
        if (!hasAdvancedFilter && !allAdvShown) return false;
        var sortColumn = gridColumns.Find(static c => c.Sortable && c.SortStatus != SortOrder.None);
        var isGrouped = activeGroups > 0 || groupByColumns.Count > 0 || (options.EnableGrouping && gridColumns.Exists(static c => c.RowGroup));
        List<GridColumn<TItem>>? activeGroupColumns = null;
        if (isGrouped)
        {
            if (groupingService is not Grouping<TItem> || hasSimpleFilter || hasAdvancedFilter || sortColumn is not null || groupByColumns.Count == 0)
                return false;
            activeGroupColumns = new List<GridColumn<TItem>>(groupByColumns.Count);
            for (var g = 0; g < groupByColumns.Count; g++)
            {
                var groupCol = FindGridColumn(groupByColumns[g]);
                if (groupCol is null || (groupCol.CellDataFn is null && !groupCol.HasTypedData)) return false;
                activeGroupColumns.Add(groupCol);
            }
        }

        if (hasSimpleFilter && filteringService is not Filtering<TItem>) return false;
        if (hasAdvancedFilter && advancedFilteringService is not AdvancedFiltering<TItem>) return false;
        if (sortColumn is not null && sortingService is not Sorting<TItem>) return false;

        var count = data.Count;
        var keySelector = options.RowKeySelector;
        var hasDerivedView = hasSimpleFilter || hasAdvancedFilter || sortColumn is not null || isGrouped;
        var maxChanged = Math.Max(64, count / 10);
        incrementalChangedIndices.Clear();
        incrementalChangedNodes.Clear();
        incrementalChangedValues.Clear();
        var prevItems = sourceItems;
        var nextSpan = CollectionsMarshal.AsSpan(data);
        var sourceNodesSpan = CollectionsMarshal.AsSpan(sourceTreeNodes);
        var candidates = suppliedIndices?.Length ?? count;
        for (var n = 0; n < candidates; n++)
        {
            var i = suppliedIndices is null ? n : suppliedIndices[n];
            var next = nextSpan[i];
            if (ReferenceEquals(prevItems[i], next)) continue;
            var treeNode = sourceNodesSpan[i];
            var rowNode = treeNode.Data!;
            if (keySelector is not null)
            {
                var key = keySelector(next);
                if (rowNode.StableKey is null || !Equals(key, rowNode.StableKey)) return false;
            }

            incrementalChangedIndices.Add(i);
            incrementalChangedNodes.Add(treeNode);
            incrementalChangedValues.Add(next);
            if (hasDerivedView && incrementalChangedNodes.Count > maxChanged) return false;
        }

        if (incrementalChangedNodes.Count == 0)
        {
            if (hasDerivedView) return false;
            gridData = data;
            if (!hasStableKeys) centerBody?.SelectallNotify(false);
            Scheduler.Batch(() =>
            {
                CellDataChanged();
                CellsChanged();
            });
            return true;
        }

        var cellParams = new CellParams<TItem> { GridApi = gridApi };
        if (activeGroupColumns is not null)
        {
            for (var i = 0; i < incrementalChangedNodes.Count; i++)
            {
                var rowNode = incrementalChangedNodes[i].Data!;
                var oldData = rowNode.RowData;
                var nextData = incrementalChangedValues[i];
                cellParams.RowNode = rowNode;
                for (var g = 0; g < activeGroupColumns.Count; g++)
                {
                    var groupCol = activeGroupColumns[g];
                    cellParams.GridColumn = groupCol;
                    cellParams.RowData = oldData;
                    var oldKey = groupCol.GroupKey(cellParams);
                    cellParams.RowData = nextData;
                    var newKey = groupCol.GroupKey(cellParams);
                    if (!string.Equals(oldKey, newKey, StringComparison.Ordinal)) return false;
                }
            }
        }
        // The service places changed rows by their keys, where a row without a value comes first: the full path sorts instead.
        if (sortColumn is not null && SortsNullsLast(sortColumn)) return false;
        int[]? removePositions = sortColumn is not null
            ? ((Sorting<TItem>)sortingService).CaptureOldPositions(treeRn, sortColumn, cellParams, incrementalChangedNodes)
            : null;

        var canPatchFilteredRows = sortColumn is null && (hasSimpleFilter || hasAdvancedFilter)
            && ReferenceEquals(treeRn.Children, sourceTreeNodes);
        bool[]? oldVisible = null;
        if (canPatchFilteredRows)
        {
            oldVisible = new bool[incrementalChangedNodes.Count];
            for (var i = 0; i < incrementalChangedNodes.Count; i++)
            {
                var d = incrementalChangedNodes[i].Data!;
                oldVisible[i] = d.AdvShow && d.Show;
            }
        }

        for (var i = 0; i < incrementalChangedNodes.Count; i++)
        {
            var rowNode = incrementalChangedNodes[i].Data!;
            var wasNull = rowNode.RowData is null;
            var next = incrementalChangedValues[i];
            rowNode.RowData = next;
            if (wasNull && next is not null) sourceItemCount++;
            else if (!wasNull && next is null) sourceItemCount--;
            if (!hasStableKeys)
            {
                rowNode.SelectThisNode(false);
                rowNode.ClickThisNode(false);
                rowNode.HoverThisNode(false);
            }
        }

        var visibilityChanged = false;
        if (hasAdvancedFilter)
        {
            var advancedFilterList = gridColumns
                .Where(static e => e.CellDataType != CellDataType.None && (!string.IsNullOrEmpty(e.AdvancedFilterModel.Value) || !string.IsNullOrEmpty(e.AdvancedFilterModel.AdditionalValue)))
                .Select(static e => e.AdvancedFilterModel).ToList();
            searchModel.AdvancedFilterModels = advancedFilterList;
            if (!((AdvancedFiltering<TItem>)advancedFilteringService).TryUpdateNodes(
                treeRn, incrementalChangedNodes, advancedFilterList, gridColumns, cellParams, out var advChanged))
                return false;
            visibilityChanged |= advChanged;
        }

        if (hasSimpleFilter)
        {
            var filterList = new List<FilterModel>();
            for (var i = 0; i < gridColumns.Count; i++)
            {
                var col = gridColumns[i];
                if (col.CellDataType != CellDataType.None && !string.IsNullOrEmpty(col.Filter))
                    filterList.Add(new FilterModel { Filter = col.Filter, DataDield = col.DataField, Type = col.CellDataType });
            }

            if (!((Filtering<TItem>)filteringService).TryUpdateNodes(
                treeRn, incrementalChangedNodes, filterList, gridColumns, cellParams, out var simpleChanged))
                return false;
            visibilityChanged |= simpleChanged;
        }

        var unfiltered = !hasSimpleFilter && !hasAdvancedFilter && allShown && allAdvShown;
        List<RowNode<TItem>>? syncedSortedRows = null;
        var orderChanged = false;
        if (sortColumn is not null)
        {
            var canSyncRows = unfiltered && rowNodes.Count == count;
            if (canSyncRows) syncedSortedRows = scratchRowNodes ?? new List<RowNode<TItem>>(count);
            if (!((Sorting<TItem>)sortingService).TryResortChanged(
                treeRn, sortColumn, cellParams, incrementalChangedNodes, removePositions,
                canSyncRows ? rowNodes : null, syncedSortedRows))
                return false;
            orderChanged = true;
        }

        for (var i = 0; i < incrementalChangedIndices.Count; i++)
        {
            var index = incrementalChangedIndices[i];
            if (groupParents.Length != 0) ApplyGroupSumDelta(index, prevItems[index], incrementalChangedValues[i]);
            prevItems[index] = incrementalChangedValues[i];
        }
        gridData = data;
        if (hasAdvancedFilter) OnAdvancedFilterChanged?.Invoke(searchModel);
        if (hasSimpleFilter) OnFilterChanged?.Invoke(searchModel);
        if (!hasStableKeys) centerBody?.SelectallNotify(false);
        if (!visibilityChanged && !orderChanged)
        {
            CellsChanged();
            return true;
        }

        List<RowNode<TItem>> nextRows;
        if (syncedSortedRows is not null)
        {
            nextRows = syncedSortedRows;
            scratchRowNodes = rowNodes;
        }
        else if (canPatchFilteredRows && oldVisible is not null && !orderChanged)
        {
            nextRows = scratchRowNodes ?? new List<RowNode<TItem>>(rowNodes.Count);
            scratchRowNodes = rowNodes;
            PatchFilteredRows(rowNodes, nextRows, incrementalChangedNodes, oldVisible);
        }
        else
        {
            var children = treeRn.Children!;
            nextRows = scratchRowNodes ?? new List<RowNode<TItem>>(children.Count);
            scratchRowNodes = rowNodes;
            nextRows.Clear();
            if (nextRows.Capacity < children.Count) nextRows.Capacity = children.Count;
            if (unfiltered)
            {
                for (var i = 0; i < children.Count; i++) nextRows.Add(children[i].Data!);
            }
            else
            {
                for (var i = 0; i < children.Count; i++)
                {
                    var d = children[i].Data!;
                    if (d.AdvShow && d.Show) nextRows.Add(d);
                }
            }
        }

        rowNodes = nextRows;
        renderedRowNodes = rowNodes;
        pageRowNodes = rowNodes;
        ResetAggregates();
        rowNodesByIdCurrent = false;
        gridApi.RowNodes = rowNodes;
        gridApi.RenderedRowNodes = renderedRowNodes;

        var previousItemCount = itemCount;
        var previousShownCount = itemsToShow.Count;
        var previousBefore = itemsBefore;
        itemCount = renderedRowNodes.Count;
        searchModel.PaginationModel.ItemsCount = itemCount;
        if (options.UseVirtualization)
        {
            if (itemsToShow.Count > 0) itemsToShow[0].First = false;
            var capacity = Math.Max(1, visibleItemCapacity > 0 ? visibleItemCapacity : (EffectiveOverscanCount * 2) + 1);
            visibleItemCapacity = capacity;
            var before = itemCount == 0 ? 0 : Math.Clamp(itemsBefore, 0, Math.Max(0, itemCount - capacity));
            itemsBefore = before;
            loadedItems = renderedRowNodes;
            loadedItemsStartIndex = 0;
            var take = Math.Min(capacity, Math.Max(0, itemCount - before));
            var window = new List<RowNode<TItem>>(take);
            for (var i = 0; i < take; i++)
            {
                var node = renderedRowNodes[before + i];
                node.First = i == 0;
                window.Add(node);
            }

            itemsToShow = window;
            hasResolvedInitialVirtualWindow = true;
            lastRenderedGridItemCount = itemCount;
            if (itemCount != previousItemCount)
            {
                virtualDataRevision++;
                Changed();
            }
            else if (before != previousBefore || itemsToShow.Count != previousShownCount)
            {
                WindowChanged();
            }
            else
            {
                CellsChanged();
            }
        }
        else
        {
            itemsToShow = renderedRowNodes;
            if (itemCount != previousItemCount) Changed();
            else CellsChanged();
        }

        return true;
    }

    private static TItem[] CaptureSourceItems(List<TreeRowNode<TItem>> nodes)
    {
        var items = new TItem[nodes.Count];
        for (var i = 0; i < nodes.Count; i++) items[i] = nodes[i].Data!.RowData!;
        return items;
    }

    // Updates `nextRows` from `oldRows` in O(k log N + memcpy) when an unsorted filtered view has `k` rows flip visibility.
    // Both `oldRows` and `changedNodes` are strictly ordered by `SourceIndex`.
    private static void PatchFilteredRows(List<RowNode<TItem>> oldRows, List<RowNode<TItem>> nextRows,
        List<TreeRowNode<TItem>> changedNodes, bool[] oldVisible)
    {
        var oldCount = oldRows.Count;
        var oldSpan = CollectionsMarshal.AsSpan(oldRows);
        var removeCount = 0;
        var insertCount = 0;
        for (var i = 0; i < changedNodes.Count; i++)
        {
            var d = changedNodes[i].Data!;
            var now = d.AdvShow && d.Show;
            if (oldVisible[i] && !now) removeCount++;
            else if (!oldVisible[i] && now) insertCount++;
        }

        var removePos = removeCount > 0 ? new int[removeCount] : Array.Empty<int>();
        var insertPos = insertCount > 0 ? new int[insertCount] : Array.Empty<int>();
        var addedNodes = insertCount > 0 ? new RowNode<TItem>[insertCount] : Array.Empty<RowNode<TItem>>();
        int ri = 0, ji = 0, prevRemove = 0, prevInsert = 0;
        for (var i = 0; i < changedNodes.Count; i++)
        {
            var d = changedNodes[i].Data!;
            var now = d.AdvShow && d.Show;
            if (oldVisible[i] == now) continue;
            var target = d.SourceIndex;
            if (oldVisible[i])
            {
                int lo = prevRemove, hi = oldCount;
                while (lo < hi)
                {
                    var mid = lo + ((hi - lo) >> 1);
                    if (oldSpan[mid].SourceIndex < target) lo = mid + 1;
                    else hi = mid;
                }

                removePos[ri++] = lo;
                prevRemove = lo + 1;
            }
            else
            {
                int lo = prevInsert, hi = oldCount;
                while (lo < hi)
                {
                    var mid = lo + ((hi - lo) >> 1);
                    if (oldSpan[mid].SourceIndex <= target) lo = mid + 1;
                    else hi = mid;
                }

                insertPos[ji] = lo;
                addedNodes[ji++] = d;
                prevInsert = lo;
            }
        }

        var nextCount = oldCount - removeCount + insertCount;
        CollectionsMarshal.SetCount(nextRows, nextCount);
        var nextSpan = CollectionsMarshal.AsSpan(nextRows);
        int cursor = 0, outIdx = 0, r = 0, j = 0;
        while (r < removeCount || j < insertCount)
        {
            var nextRemove = r < removeCount ? removePos[r] : oldCount;
            var nextInsert = j < insertCount ? insertPos[j] : oldCount;
            var stop = nextRemove < nextInsert ? nextRemove : nextInsert;
            if (stop > cursor)
            {
                var len = stop - cursor;
                oldSpan.Slice(cursor, len).CopyTo(nextSpan.Slice(outIdx, len));
                cursor = stop;
                outIdx += len;
            }

            if (j < insertCount && insertPos[j] <= cursor)
            {
                nextSpan[outIdx++] = addedNodes[j++];
            }
            else
            {
                cursor++;
                r++;
            }
        }

        if (cursor < oldCount)
        {
            var len = oldCount - cursor;
            oldSpan.Slice(cursor, len).CopyTo(nextSpan.Slice(outIdx, len));
        }
    }

    /// <summary>Replaces the columns.</summary>
    public async Task SetColumnDefsAsync(List<GridColumn<TItem>> columns)
    {
        if (columns is null) throw new ArgumentNullException(nameof(columns));
        if (columns.Any()) gridColumns = advancedFilteringService.InitAdvancedFilterModels(columns, Options.DefaultAdvancedFilterOperator);
        pinnedRight = gridColumns.Any(e => e.Pinned == Pinned.Right && !e.Hide);
        pinnedLeft = gridColumns.Any(e => e.Pinned == Pinned.Left && !e.Hide);
        RebuildLayoutSnapshot();
        sourceTreeNodes = null;
        sourceItems = null;
        (sortingService as Sorting<TItem>)?.Forget();
        (filteringService as Filtering<TItem>)?.Forget();
        (advancedFilteringService as AdvancedFiltering<TItem>)?.Forget();
        // The same column objects may have changed in place (alignment, wrapping, value functions).
        CellDataChanged();
        await InitializeGrid();
        Changed();
    }

    /// <summary>Rebuilds the row tree after an in-place change of <see cref="GridData"/>; prefer a new collection.</summary>
    public async Task RefreshDataAsync()
    {
        CaptureSelectionKeys();
        hasResolvedInitialVirtualWindow = false;
        nextId = -1;
        gridData = GridData.Value;
        InitializeGridWorkingData();
        CellDataChanged();
        CellTemplatesChanged();
        await InitializeGrid();
    }

    /// <summary>Re-applies the column definitions after an in-place change.</summary>
    public Task RefreshColumnsAsync() => SetColumnDefsAsync(GridColumns.Value);

    /// <summary>Applies a changed layout, including pinned state and row height.</summary>
    public async Task RefreshLayoutAsync()
    {
        itemSize = Options.RowHeight;
        pinnedRight = gridColumns.Any(e => e.Pinned == Pinned.Right && !e.Hide);
        pinnedLeft = gridColumns.Any(e => e.Pinned == Pinned.Left && !e.Hide);
        RebuildLayoutSnapshot();
        CellDataChanged();
        await Update();
    }

    // RowNode.FocusAsync: the behaviour element focuses the row's last rendered data cell, the one Dnet.Blazor's @ref keeps.
    internal void FocusRow(RowNode<TItem> rowNode)
    {
        if (disposed) return;
        behaviors.Call("focusRow", rowNode.RowNodeId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private void Retry() => _ = RetryAsync();

    private async Task RetryAsync()
    {
        refreshException = null;
        if (Options.UseVirtualization)
        {
            await UpdateItemDistributionAsync(itemsBefore, visibleItemCapacity, true);
            return;
        }

        await RefreshDataAsync();
    }

    private void ManageGridCellSpanning()
    {
        if (!gridColumns.Exists(column => column.RowSpanFn != null))
        {
            // No column spans rows: nothing is skipped or spanned, and a million rows need no dictionaries (nor a walk to clear
            // them, unless an earlier set made some).
            if (!hasSpanDictionaries) return;
            foreach (var rowNode in GetAllRowNodes())
            {
                rowNode.RowSpanSkippedCells = null;
                rowNode.RowSpanTargetCells = null;
                rowNode.FirstSpanRow = null;
            }

            hasSpanDictionaries = false;
            return;
        }

        hasSpanDictionaries = true;

        foreach (var rowNode in renderedRowNodes)
        {
            rowNode.RowSpanSkippedCells = new Dictionary<GridColumn<TItem>, bool>();
            rowNode.RowSpanTargetCells = new Dictionary<GridColumn<TItem>, uint>();
            rowNode.FirstSpanRow = new Dictionary<GridColumn<TItem>, uint>();
        }

        var cellParams = new CellParams<TItem> { GridApi = gridApi };
        for (var i = 0; i < renderedRowNodes.Count; ++i)
        {
            var rowNode = renderedRowNodes[i];
            cellParams.RowNode = rowNode;
            cellParams.RowData = rowNode.RowData;
            if (rowNode.IsGroup || rowNode.IsDetail) continue;
            foreach (var cell in gridColumns)
            {
                cellParams.GridColumn = cell;
                var skip = (cell.RowSpanFn?.Invoke(cellParams) ?? 1) - 1;
                if (rowNode.RowSpanSkippedCells!.ContainsKey(cell) || skip <= 0 || skip > int.MaxValue) continue;
                int j;
                for (j = 1; j <= skip && i + j < renderedRowNodes.Count && !renderedRowNodes[i + j].IsGroup && !renderedRowNodes[i + j].IsDetail; ++j)
                    renderedRowNodes[i + j].RowSpanSkippedCells!.Add(cell, true);
                for (var k = 1; k < j; ++k) renderedRowNodes[i + k].FirstSpanRow!.Add(cell, (uint)(j - k));
                rowNode.RowSpanTargetCells!.Add(cell, (uint)j);
            }
        }
    }

    private async Task Update(bool reuseBuiltRows = false)
    {
        if (treeRn == null) return;
        treeRn.Data!.Show = false;
        if (!reuseBuiltRows)
        {
            rowNodes = FlattenTree(treeRn, 0, static e => e.AdvShow && e.Show);
            RebuildRowIndexes();
        }

        gridApi.RowNodes = rowNodes;
        var numberOfRows = !Options.EnableServerSidePagination ? rowNodes.Count : searchModel.PaginationModel.ItemsCount;
        if (Options.EnableServerSidePagination)
        {
            renderedRowNodes = WithDetailRows(rowNodes);
            ManageGridCellSpanning();
            if (Options.UseVirtualization)
            {
                SeedInitialVirtualWindow();
                if (!firstRender) await DefaultVirtualization();
            }
            else
            {
                itemsToShow = renderedRowNodes;
            }

            Changed();
        }
        else
        {
            searchModel.PaginationModel.ItemsCount = numberOfRows;
            await AssignRangeRenderedRows();
        }
    }

    private void HeaderWithChange(int headerWidth)
    {
        if (bodyHorizontalScrollContainerWidth == headerWidth) return;
        bodyHorizontalScrollContainerWidth = headerWidth;
        ChromeChanged();
    }

    private string GetBlgViewPortHeight()
    {
        var height = Options.HeaderHeight + 15;
        return Options.SuppressFilterRow ? "calc(100% - " + Px(height) + ")" : "calc(100% - " + Px(height) + " - var(--_blg-filter-row-height))";
    }

    // Virtualization (Dnet.Blazor's VirtualizationOperations, after Blazor's Virtualize).

    private void SeedInitialVirtualWindow()
    {
        itemCount = renderedRowNodes.Count;
        virtualDataRevision++;
        pageOffsetRows = 0;
        itemsBefore = 0;
        var fallbackCapacity = Math.Max(1, (EffectiveOverscanCount * 2) + 1);
        visibleItemCapacity = Math.Max(1, visibleItemCapacity > 0 ? visibleItemCapacity : fallbackCapacity);
        loadedItems = renderedRowNodes;
        loadedItemsStartIndex = 0;
        itemsToShow = renderedRowNodes.Take(visibleItemCapacity).ToList();
        foreach (var rowNode in itemsToShow) rowNode.First = false;
        if (itemsToShow.Count > 0) itemsToShow[0].First = true;
        hasResolvedInitialVirtualWindow = true;
    }

    private async Task DefaultVirtualization()
    {
        lastRenderedItemCount = 0;
        CalculateItemDistribution(0, 0, containerSize, out var before, out var capacity);
        // Before the observer reports the viewport size, request at least one row so an overscan of zero cannot leave the grid blank.
        capacity = Math.Max(1, capacity);
        await UpdateItemDistributionAsync(before, capacity, true);
    }

    private void UpdateGridData()
    {
        if (renderedRefreshVersion != Volatile.Read(ref refreshVersion)) return;
        var lastItemIndex = Math.Min(itemsBefore + visibleItemCapacity, itemCount);
        // While the window to show is not fully loaded, the previous rows stay to avoid blank areas.
        if (loadedItems == null || itemsBefore < loadedItemsStartIndex || lastItemIndex > loadedItemsStartIndex + loadedItems.Count)
        {
            updatingGridData = false;
            return;
        }

        var hadInitialWindow = hasResolvedInitialVirtualWindow;
        var previousEmpty = itemsToShow.Count == 0;
        var previousItemCount = lastRenderedGridItemCount;
        var previousHadError = lastRenderedHadError;
        var loadedItemsOffset = itemsBefore - loadedItemsStartIndex;
        var itemsToRender = Math.Max(0, lastItemIndex - itemsBefore);
        itemsToShow = loadedItemsOffset == 0 && itemsToRender == loadedItems.Count && loadedItems is List<RowNode<TItem>> loadedList
            ? loadedList
            : loadedItems.Skip(loadedItemsOffset).Take(itemsToRender).ToList();
        foreach (var rowNode in itemsToShow) rowNode.First = false;
        if (itemsToShow.Count > 0) itemsToShow[0].First = true;
        hasResolvedInitialVirtualWindow = true;
        lastRenderedGridItemCount = itemCount;
        var hasError = refreshException is not null;
        lastRenderedHadError = hasError;
        // Steady-state virtual scroll changes only the spacers, row count and cells: skip header and grid chrome.
        if (hadInitialWindow && previousItemCount == itemCount && previousEmpty == (itemsToShow.Count == 0) && !previousHadError && !hasError)
            WindowChanged();
        else
            Changed();
        updatingGridData = false;
    }

    private int GetVirtualizationRootMargin()
    {
        const int blazorDefaultRootMargin = 50;
        var rowHeight = Math.Max(1, Options.RowHeight);
        // A grid row is heavier than a typical list item: begin the next render while half of the overscan buffer is still available.
        var halfOverscanBuffer = (long)rowHeight * EffectiveOverscanCount / 2;
        return (int)Math.Min(int.MaxValue, Math.Max(blazorDefaultRootMargin, halfOverscanBuffer));
    }

    // The browser reports physical pixels on a bounded surface. Only the page offset counts
    // hidden logical rows. A clipped DOM spacer never participates in this calculation.
    internal static (int Before, int Capacity) MapPhysicalWindow(double top, int offset, int surfaceRows,
        int rowHeight, double height, int margin, int overscan)
    {
        var capacity = Math.Min(surfaceRows, (int)Math.Ceiling((height + 2.0 * margin) / rowHeight) + 2 * overscan);
        var physicalBefore = Math.Clamp((int)Math.Floor(top / rowHeight) - overscan, 0, surfaceRows - capacity);
        return (offset + physicalBefore, capacity);
    }

    private int SurfaceRows => Math.Min(itemCount, Math.Max(1, surfaceLimit / Math.Max(1, Options.RowHeight)));

    private Task ApplyPhysicalWindow(double top, int offset, int limit, double height)
    {
        if (height <= 0 || !double.IsFinite(height) || !double.IsFinite(top) || limit <= 0) return Task.CompletedTask;
        var oldOffset = pageOffsetRows;
        var oldLimit = surfaceLimit;
        surfaceLimit = limit;
        pageOffsetRows = Math.Clamp(offset, 0, itemCount - SurfaceRows);
        var (before, capacity) = MapPhysicalWindow(top, pageOffsetRows, SurfaceRows, Math.Max(1, Options.RowHeight),
            height, GetVirtualizationRootMargin(), EffectiveOverscanCount);
        if (before == itemsBefore && capacity == visibleItemCapacity)
        {
            if (oldOffset != pageOffsetRows || oldLimit != limit) SpacersChanged();
            return Task.CompletedTask;
        }

        previousHoverRowNode?.HoverThisNode(false);
        return UpdateItemDistributionAsync(before, capacity);
    }

    private Task OnBeforeSpacerVisible(float spacerSize, float spacerSeparation, float containerSize)
    {
        previousHoverRowNode?.HoverThisNode(false);
        updatingGridData = true;
        this.containerSize = containerSize;
        CalculateItemDistribution(spacerSize, spacerSeparation, containerSize, out var before, out var capacity);
        // The before spacer is visible, so the window has to slide up by at least one row.
        if (before == itemsBefore && before > 0) before--;
        return UpdateItemDistributionAsync(before, capacity);
    }

    private Task OnAfterSpacerVisible(float spacerSize, float spacerSeparation, float containerSize)
    {
        previousHoverRowNode?.HoverThisNode(false);
        updatingGridData = true;
        this.containerSize = containerSize;
        CalculateItemDistribution(spacerSize, spacerSeparation, containerSize, out var after, out var capacity);
        var before = Math.Max(0, itemCount - after - capacity);
        // The after spacer is visible, so the window has to slide down by at least one row.
        if (before == itemsBefore && before < itemCount - capacity) before++;
        return UpdateItemDistributionAsync(before, capacity);
    }

    private void CalculateItemDistribution(float spacerSize, float spacerSeparation, float containerSize, out int itemsInSpacer, out int capacity)
    {
        if (lastRenderedItemCount > 0) itemSize = (spacerSeparation - (lastRenderedPlaceholderCount * itemSize)) / lastRenderedItemCount;
        if (itemSize <= 0) itemSize = Options.RowHeight;
        var overscanCount = EffectiveOverscanCount;
        itemsInSpacer = Math.Max(0, (int)Math.Floor(spacerSize / itemSize) - overscanCount);
        capacity = (int)Math.Ceiling(containerSize / itemSize) + 2 * overscanCount;
    }

    private Task UpdateItemDistributionAsync(int before, int capacity, bool forceRefresh = false)
    {
        if (SurfaceRows == itemCount && FitsInTwoVirtualWindows(itemCount, capacity))
        {
            // A small (usually paged) set stays mounted: swapping almost every row costs more than keeping them.
            before = 0;
            capacity = itemCount;
        }

        if (before + capacity > itemCount) before = Math.Max(0, itemCount - capacity);
        if (before == itemsBefore && capacity == visibleItemCapacity && !forceRefresh)
        {
            updatingGridData = false;
            return Task.CompletedTask;
        }

        itemsBefore = before;
        visibleItemCapacity = capacity;
        if (itemsProvider == (ItemsProviderDelegate<RowNode<TItem>>)DefaultItemsProvider)
        {
            ApplyDefaultVirtualWindow(before, capacity);
            return Task.CompletedTask;
        }

        return UpdateCustomVirtualWindowAsync();
    }

    private async Task UpdateCustomVirtualWindowAsync()
    {
        await RefreshVirtualDataAsync();
        UpdateGridData();
    }

    // Synchronous zero-allocation slice for the default in-memory provider during steady-state virtual scrolling.
    private void ApplyDefaultVirtualWindow(int before, int capacity)
    {
        refreshCts?.Dispose();
        refreshCts = null;
        var version = Interlocked.Increment(ref refreshVersion);
        Interlocked.Increment(ref virtualRequestsStarted);
        var total = renderedRowNodes.Count;
        var startIndex = Math.Clamp(before, 0, total);
        var count = Math.Clamp(capacity, 0, total - startIndex);

        if (itemsToShow.Count > 0) itemsToShow[0].First = false;
        var next = scratchItemsToShow ?? new List<RowNode<TItem>>(count);
        if (ReferenceEquals(next, renderedRowNodes)) next = new List<RowNode<TItem>>(count);
        next.Clear();
        if (next.Capacity < count) next.Capacity = count;
        var sourceSpan = CollectionsMarshal.AsSpan(renderedRowNodes);
        for (var i = 0; i < count; i++) next.Add(sourceSpan[startIndex + i]);
        if (next.Count > 0) next[0].First = true;

        var hadInitialWindow = hasResolvedInitialVirtualWindow;
        var previousEmpty = itemsToShow.Count == 0;
        var previousItemCount = lastRenderedGridItemCount;
        var previousHadError = lastRenderedHadError;
        if (!ReferenceEquals(itemsToShow, renderedRowNodes)) scratchItemsToShow = itemsToShow;
        itemsToShow = next;
        itemCount = total;
        loadedItems = next;
        loadedItemsStartIndex = startIndex;
        renderedRefreshVersion = version;
        refreshException = null;
        Interlocked.Increment(ref virtualResponsesApplied);
        hasResolvedInitialVirtualWindow = true;
        lastRenderedGridItemCount = total;
        lastRenderedHadError = false;
        if (hadInitialWindow && previousItemCount == total && previousEmpty == (next.Count == 0) && !previousHadError)
            WindowChanged();
        else
            Changed();
        updatingGridData = false;
    }

    internal static bool FitsInTwoVirtualWindows(int count, int capacity) => count > 0 && capacity > 0 && count <= (long)capacity * 2;

    private async Task RefreshVirtualDataAsync()
    {
        var usesDefaultProvider = itemsProvider == (ItemsProviderDelegate<RowNode<TItem>>)DefaultItemsProvider;
        CancellationToken cancellationToken;
        if (usesDefaultProvider)
        {
            // Every row is in memory: no cancellation source for a request that completes synchronously.
            refreshCts?.Dispose();
            refreshCts = null;
            cancellationToken = CancellationToken.None;
        }
        else
        {
            if (refreshCts is not null && !refreshCts.IsCancellationRequested) Interlocked.Increment(ref virtualRequestsCancelled);
            refreshCts?.Cancel();
            refreshCts?.Dispose();
            refreshCts = new CancellationTokenSource();
            cancellationToken = refreshCts.Token;
        }

        var version = Interlocked.Increment(ref refreshVersion);
        Interlocked.Increment(ref virtualRequestsStarted);
        var stopwatch = Stopwatch.StartNew();
        var request = new ItemsProviderRequest(itemsBefore, visibleItemCapacity, cancellationToken);
        try
        {
            var result = await itemsProvider(request);
            if (!cancellationToken.IsCancellationRequested && version == Volatile.Read(ref refreshVersion))
            {
                itemCount = result.TotalItemCount;
                loadedItems = result.Items as IReadOnlyList<RowNode<TItem>> ?? result.Items.ToList();
                loadedItemsStartIndex = request.StartIndex;
                renderedRefreshVersion = version;
                refreshException = null;
                Interlocked.Increment(ref virtualResponsesApplied);
            }
            else
            {
                Interlocked.Increment(ref virtualResponsesDiscarded);
            }
        }
        catch (OperationCanceledException e) when (e.CancellationToken == cancellationToken)
        {
        }
        catch (Exception e)
        {
            if (version == Volatile.Read(ref refreshVersion))
            {
                refreshException = e;
                lastRenderedHadError = true;
                Changed();
            }
        }
        finally
        {
            stopwatch.Stop();
            Interlocked.Add(ref virtualRefreshDurationMilliseconds, stopwatch.ElapsedMilliseconds);
        }
    }

    private ValueTask<ItemsProviderResult<RowNode<TItem>>> DefaultItemsProvider(ItemsProviderRequest request)
    {
        var totalItemCount = renderedRowNodes.Count;
        var startIndex = Math.Clamp(request.StartIndex, 0, totalItemCount);
        var count = Math.Clamp(request.Count, 0, totalItemCount - startIndex);
        return new ValueTask<ItemsProviderResult<RowNode<TItem>>>(new ItemsProviderResult<RowNode<TItem>>(renderedRowNodes.GetRange(startIndex, count), totalItemCount));
    }
}
