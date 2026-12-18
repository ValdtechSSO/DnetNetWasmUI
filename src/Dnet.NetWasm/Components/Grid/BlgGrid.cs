using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Components.Grid.Virtualize;
using Dnet.NetWasm.Components.Paginator;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// A data grid with pinned columns, sorting, simple and advanced filters, grouping, single and multiple selection, cell
/// templates and spans, pagination, virtualization and maximization. Port of Dnet.Blazor's <c>BlgGrid&lt;TItem&gt;</c>.
/// </summary>
/// <remarks>
/// <para>The markup, classes and ARIA are Dnet.Blazor's. As in Dnet.Blazor there is no row element: each zone's header grid and cell
/// grid holds its cells directly, and each mounted cell has its own signal (ADR-0018). <c>aria-multiselectable</c> carries
/// <c>true</c>/<c>false</c> (ADR-0007).</para>
/// <para><see cref="GridData"/>, <see cref="GridColumns"/> and <see cref="GridOptions"/> are compared by reference, as in Dnet.Blazor:
/// give a new collection (or call <see cref="RefreshDataAsync"/>) after changing one in place.</para>
/// <para>The app must load <c>dnet.mjs</c> (ADR-0013): the grid's behaviour element drives hover, keyboard navigation, horizontal
/// scrolling, header measurement, Escape and the virtualization window. Without it the grid shows its first window of rows
/// and pages with the paginator.</para>
/// <para>The events are actions where Dnet.Blazor awaits <c>EventCallback</c>s; an async handler (server-side operations) runs
/// after the grid's own update, and then calls <see cref="SetRowDataAsync"/> as in Dnet.Blazor.</para>
/// <para>The sorting, filtering, grouping and paginator services are the defaults unless the app registers closed implementations
/// (<c>ISorting&lt;Person&gt;</c>, <c>IFiltering&lt;Person&gt;</c>, <c>IGrouping&lt;Person&gt;</c>, <c>IAdvancedFiltering&lt;Person&gt;</c>,
/// <c>IPaginator</c>), where Dnet.Blazor registers open generic ones.</para>
/// </remarks>
public sealed partial class BlgGrid<TItem>
{
    internal static readonly Context<BlgGrid<TItem>?> Current = new("BlgGrid", null);

    // The grid's own markup (styles, status, paginator, header) follows `version`. The virtual window's spacers and row count follow
    // `windowVersion` so vertical scrolling does not re-evaluate the header or chrome. The zones' cells follow `cellVersion`, and
    // compute their data values again on `cellDataVersion` and their templates on `cellTemplateVersion`. Horizontal scrolling
    // moves one custom property only.
    internal const int DefaultHorizontalOverscanColumns = 2;

    private readonly Signal<int> version = new(0);
    private readonly Signal<int> windowVersion = new(0);
    private readonly Signal<int> mountedRowCount = new(0);
    private readonly Signal<int> cellVersion = new(0);
    private readonly Signal<int> cellDataVersion = new(0);
    private readonly Signal<int> cellTemplateVersion = new(0);
    private readonly Signal<string> horizontalOffset = new("0px");
    private string jsHorizontalOffset = "0px";
    private readonly Signal<double> horizontalScrollLeft = new(0);
    private readonly Signal<double> centerViewportWidth = new(0);
    private readonly string headerContainerId = "blg-header-" + Guid.NewGuid().ToString("N");
    private Computed<CenterLayoutInfo> centerLayout = null!;
    private Computed<HorizontalWindowInfo> horizontalWindow = null!;
    private DnetLocalizer localizer = null!;

    private readonly record struct CenterLayoutInfo(
        string Template, string CenterWidthPx, string CanvasWidthPx, int[] ColumnWidths, int LeadingWidth,
        bool HasCenterCheckbox, bool HasGrouping, int GroupingWidth);

    internal readonly record struct HorizontalWindowInfo(
        bool Virtualized, int Start, int End, int TotalCount, int LeftPx, int RightPx, int FirstDataTrack, int TotalTracks);

    /// <summary>Raised with the clicked cell.</summary>
    public Action<CellClikedData<TItem>>? OnCellClicked { get; set; }

    /// <summary>Raised with the clicked row.</summary>
    public Action<RowNode<TItem>>? OnRowClicked { get; set; }

    /// <summary>Raised with the double-clicked row.</summary>
    public Action<RowNode<TItem>>? OnRowDoubleClicked { get; set; }

    /// <summary>Raised with the selected rows when the selection changes.</summary>
    public Action<List<RowNode<TItem>>>? OnSelectionChanged { get; set; }

    /// <summary>Raised with the search model when the page changes (server-side pagination).</summary>
    public Action<SearchModel>? OnPaginationChanged { get; set; }

    /// <summary>Raised with the search model when the sort changes (server-side sorting).</summary>
    public Action<SearchModel>? OnSortingChanged { get; set; }

    /// <summary>Raised with the search model after the simple filters run.</summary>
    public Action<SearchModel>? OnFilterChanged { get; set; }

    /// <summary>Raised with the search model after the advanced filters run.</summary>
    public Action<SearchModel>? OnAdvancedFilterChanged { get; set; }

    /// <summary>Raised when a column is grouped or ungrouped (server-side grouping).</summary>
    public Action<GroupModel>? OnGroupingChanged { get; set; }

    /// <summary>The rows' data. Another collection rebuilds the rows.</summary>
    public Prop<IEnumerable<TItem>> GridData { get; set; } = new((IEnumerable<TItem>)new List<TItem>());

    /// <summary>The columns. Another list re-applies them.</summary>
    public Prop<List<GridColumn<TItem>>> GridColumns { get; set; } = new(new List<GridColumn<TItem>>());

    /// <summary>The grouping column (its width and flex).</summary>
    public Prop<GridColumn<TItem>> GroupGridColumn { get; set; } = new(new GridColumn<TItem>());

    /// <summary>The options. Another instance re-applies the columns.</summary>
    public Prop<GridOptions<TItem>> GridOptions { get; set; } = new(new GridOptions<TItem>());

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public bool HasGrouping { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public bool ItemsCount { get; set; }

    /// <summary>Compatibility alias for <see cref="GridOptions{TItem}.OverscanCount"/>; -1 uses the options.</summary>
    [Obsolete("Use GridOptions.OverscanCount instead.")]
    public Prop<int> OverscanCount { get; set; } = -1;

    /// <summary>The paginator's height in pixels.</summary>
    public Prop<int> PaginatorHeight { get; set; } = 50;

    /// <summary>
    /// The app is loading the grid's data: the grid shows the loading status (<see cref="GridOptions{TItem}.LoadingTemplate"/>, or
    /// the loading text) over its rows, marks itself busy and disables the paginator. Not in Dnet.Blazor (ADR-0020).
    /// </summary>
    public Prop<bool> Loading { get; set; } = false;

    /// <summary>Whether the grid fills the window (<see cref="GridOptions{TItem}.EnableMaximize"/>).</summary>
    public bool IsMaximized => maximized?.Peek() ?? Maximized?.Peek() ?? DefaultMaximized;

    /// <summary>
    /// The maximized state, two-way: the grid writes it when the user maximizes or restores it (the button, Escape), and
    /// follows it when the app writes it. It shows with <see cref="GridOptions{TItem}.EnableMaximize"/>. Not in Dnet.Blazor
    /// (ADR-0023).
    /// </summary>
    public Signal<bool>? Maximized { get; set; }

    /// <summary>The maximized state the grid starts with when it has no <see cref="Maximized"/> signal.</summary>
    public bool DefaultMaximized { get; set; }

    /// <summary>Raised with the new state once per change the user makes (the button, Escape); never for the app's own.</summary>
    public Action<bool>? MaximizedChanged { get; set; }

    internal int Version => version.Value;

    internal int CellVersion => cellVersion.Value;

    internal int CellDataVersion => cellDataVersion.Value;

    internal int CellTemplateVersion => cellTemplateVersion.Value;

    // Everything follows: the grid's markup, virtual window and mounted cells, which write only the values that changed.
    internal void Changed() => Scheduler.Batch(() =>
    {
        version.Value = version.Peek() + 1;
        windowVersion.Value = windowVersion.Peek() + 1;
        mountedRowCount.Value = itemsToShow.Count;
        partlySelectedGroups.Clear();
        cellVersion.Value = cellVersion.Peek() + 1;
    });

    // The grid's markup and spacers only (widths, maximize): the cells do not depend on it.
    private void ChromeChanged() => Scheduler.Batch(() =>
    {
        version.Value = version.Peek() + 1;
        windowVersion.Value = windowVersion.Peek() + 1;
    });

    // Virtual window slide (spacers, body row count and cells): the header and chrome do not depend on it.
    private void WindowChanged() => Scheduler.Batch(() =>
    {
        windowVersion.Value = windowVersion.Peek() + 1;
        mountedRowCount.Value = itemsToShow.Count;
        cellVersion.Value = cellVersion.Peek() + 1;
    });

    // Virtual spacers only (e.g. page re-anchor keeping the same mounted rows): neither header nor cells change.
    private void SpacersChanged() => windowVersion.Value = windowVersion.Peek() + 1;

    // Mounted cells only (selection/click state): header, chrome and spacers do not depend on it.
    internal void CellsChanged()
    {
        partlySelectedGroups.Clear();
        cellVersion.Value = cellVersion.Peek() + 1;
    }

    // The rows' data objects may have changed in place: the mounted cells compute their values again.
    private void CellDataChanged()
    {
        cellDataVersion.Value = cellDataVersion.Peek() + 1;
        ResetAggregates();
    }

    // Cell templates are built again for every mounted cell.
    private void CellTemplatesChanged() => cellTemplateVersion.Value = cellTemplateVersion.Peek() + 1;

    private void Track() => _ = version.Value;

    private void TrackWindow() => _ = windowVersion.Value;

    private void TrackCells() => _ = cellVersion.Value;

    private GridOptions<TItem> Options => GridOptions.Value;

#pragma warning disable CS0618
    private int EffectiveOverscanCount => Math.Max(0, OverscanCount.Value >= 0 ? OverscanCount.Value : Options.OverscanCount);
#pragma warning restore CS0618

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        sortingService = TryInject<ISorting<TItem>>(out var sorting) ? sorting : new Sorting<TItem>();
        filteringService = TryInject<IFiltering<TItem>>(out var filtering) ? filtering : new Filtering<TItem>();
        groupingService = TryInject<IGrouping<TItem>>(out var grouping) ? grouping : new Grouping<TItem>();
        advancedFilteringService = TryInject<IAdvancedFiltering<TItem>>(out var advanced) ? advanced : new AdvancedFiltering<TItem>();
        paginatorService = TryInject<IPaginator>(out var paginator) ? paginator : new Paginator.Paginator(localizer);
        Provide(Current, this);
        gridApi = new GridApi<TItem>();
        searchModel = new SearchModel();
        itemsProvider = DefaultItemsProvider;
        isDataNoInitialized = true;
        isColumnsNoInitialized = true;
        maximized = Maximized ?? new Signal<bool>(DefaultMaximized);
        // The window's spacers follow the state, whoever changed it.
        var mounted = false;
        new Effect(() =>
        {
            _ = maximized.Value;
            if (mounted) ChromeChanged();
            mounted = true;
        });
        centerLayout = new Computed<CenterLayoutInfo>(() =>
        {
            var layout = Layout();
            var options = GridOptions.Value;
            var groupingWidth = GroupingColumnWidth();
            var hasGrouping = activeGroups > 0;
            var hasCenterCheckbox = options.CheckboxSelectionColumn && !options.CheckboxSelectionPinned;
            string template;
            int centerWidth;
            int[] columnWidths;
            if (options.ResponsiveContentColumnMaxWidth is > 0 and var maximum)
            {
                template = layout.GetResponsiveContentTemplateColumns(rowNodes, options.CheckboxSelectionColumn, hasGrouping, groupingWidth, maximum, out centerWidth, out columnWidths);
            }
            else
            {
                columnWidths = layout.GetCenterColumnWidths();
                centerWidth = layout.CenterColumns.Sum(column => column.Width) + (options.CheckboxSelectionColumn ? 40 : 0) + groupingWidth;
                template = layout.GetCenterTemplateColumns(options.CheckboxSelectionColumn, hasGrouping, groupingWidth);
            }

            var leadingWidth = (hasCenterCheckbox ? 40 : 0) + groupingWidth;
            var canvasWidth = layout.PinnedLeftWidth + centerWidth + layout.PinnedRightWidth;
            return new CenterLayoutInfo(template, Px(centerWidth), Px(canvasWidth), columnWidths, leadingWidth, hasCenterCheckbox, hasGrouping, groupingWidth);
        });
        horizontalWindow = new Computed<HorizontalWindowInfo>(() =>
        {
            var center = centerLayout.Value;
            var options = GridOptions.Value;
            var viewportWidth = centerViewportWidth.Value;
            var scrollLeft = horizontalScrollLeft.Value;
            if (!options.UseVirtualization || viewportWidth <= 0 || center.ColumnWidths.Length == 0
                || (options.CheckboxSelectionColumn && options.CheckboxSelectionPinned)
                || hasSpanDictionaries || Layout().CenterColumns.Exists(static c => c.ColumnSpanFn != null || c.RowSpanFn != null))
                return default;

            var (start, end, leftPx, rightPx) = MapHorizontalWindow(scrollLeft, viewportWidth, center.LeadingWidth, center.ColumnWidths, DefaultHorizontalOverscanColumns);
            if (start == 0 && end == center.ColumnWidths.Length) return default;
            var leadingTracks = (center.HasCenterCheckbox ? 1 : 0) + (center.HasGrouping ? 1 : 0);
            var firstDataTrack = leadingTracks + (leftPx > 0 ? 2 : 1);
            var totalTracks = leadingTracks + (leftPx > 0 ? 1 : 0) + (end - start) + (rightPx > 0 ? 1 : 0);
            return new HorizontalWindowInfo(true, start, end, center.ColumnWidths.Length, leftPx, rightPx, firstDataTrack, totalTracks);
        });
        // Dnet.Blazor's OnParametersSetAsync: another data collection, column list or options instance re-initializes.
        new Effect(() =>
        {
            var data = GridData.Value;
            var columns = GridColumns.Value;
            var options = GridOptions.Value;
#pragma warning disable CS0618
            _ = OverscanCount.Value;
#pragma warning restore CS0618
            ParametersSet(data, columns, options);
        });
        OnMount(FirstRender);
        OnCleanup(() =>
        {
            disposed = true;
            refreshCts?.Cancel();
        });
    }

    private void ParametersSet(IEnumerable<TItem> data, List<GridColumn<TItem>> columns, GridOptions<TItem> options)
    {
        var dataChanged = !ReferenceEquals(gridDataSource, data);
        var columnsChanged = !ReferenceEquals(gridColumnsSource, columns);
        var optionsChanged = !ReferenceEquals(gridOptionsSource, options);
        if (options.UseVirtualization) itemSize = options.RowHeight;
        // Dnet.Blazor re-renders every row here: the mounted cells compute their values again (the same objects may have changed in
        // place) and write the ones that differ.
        CellDataChanged();
        if (!(dataChanged || columnsChanged || optionsChanged || isDataNoInitialized || isColumnsNoInitialized))
        {
            Changed();
            return;
        }

        // Other options bring their own page size, in place of the one chosen with SetPageSizeAsync (ADR-0020).
        if (optionsChanged && pageSizeChoice is not null)
        {
            pageSizeChoice = null;
            searchModel.PaginationModel.PageSize = options.PaginationPageSize;
            searchModel.PaginationModel.CurrentPage = options.PaginationStartPage;
        }

        if (dataChanged || isDataNoInitialized || !Equals(indexedKeySelector, options.RowKeySelector))
        {
            CaptureSelectionKeys();
            hasResolvedInitialVirtualWindow = false;
            gridData = data;
            InitializeGridWorkingData();
            isDataNoInitialized = false;
            gridDataSource = data;
        }

        if (columnsChanged || optionsChanged || isColumnsNoInitialized)
        {
            gridColumns = advancedFilteringService.InitAdvancedFilterModels(columns, options.DefaultAdvancedFilterOperator);
            pinnedRight = gridColumns.Any(e => e.Pinned == Pinned.Right && !e.Hide);
            pinnedLeft = gridColumns.Any(e => e.Pinned == Pinned.Left && !e.Hide);
            RebuildLayoutSnapshot();
            isColumnsNoInitialized = false;
            gridColumnsSource = columns;
            gridOptionsSource = options;
        }

        _ = InitializeGrid();
    }

    // Dnet.Blazor's first OnAfterRenderAsync: the behaviour element starts its listeners and observers on its own; the first
    // virtual window is requested here.
    private void FirstRender()
    {
        if (disposed) return;
        firstRender = false;
        if (Options.UseVirtualization) _ = DefaultVirtualization();
        else Changed();
    }

    /// <summary>Lightweight counters for tests or a diagnostic host.</summary>
    public GridDiagnostics GetDiagnostics() => new()
    {
        VirtualRequestsStarted = Volatile.Read(ref virtualRequestsStarted),
        VirtualRequestsCancelled = Volatile.Read(ref virtualRequestsCancelled),
        VirtualResponsesDiscarded = Volatile.Read(ref virtualResponsesDiscarded),
        VirtualResponsesApplied = Volatile.Read(ref virtualResponsesApplied),
        VirtualRefreshDurationMilliseconds = Volatile.Read(ref virtualRefreshDurationMilliseconds),
        TotalItemCount = itemCount,
        ItemsBefore = itemsBefore,
        VisibleItemCapacity = visibleItemCapacity,
        RenderedItemCount = itemsToShow.Count,
        OverscanCount = EffectiveOverscanCount,
        MountedCellCount = mountedCells[0] + mountedCells[1] + mountedCells[2],
        CellUpdateCount = cellUpdates,
    };

    private readonly int[] mountedCells = new int[3];
    private long cellUpdates;

    internal void CountCellUpdate() => cellUpdates++;

    internal void CountMountedCells(Pinned zone, int count) => mountedCells[zone switch
    {
        Pinned.Left => 0,
        Pinned.None => 1,
        Pinned.Right => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(zone), zone, "Unknown zone."),
    }] = count;

    // The behaviour element's reports (dnet-blgrid.js).
    private void BehaviorMessage(DomEvent e)
    {
        var parts = (e.Value ?? "").Split('|');
        switch (parts[0])
        {
            case "resize-start":
            case "resize":
            case "resize-end":
            case "resize-by":
                ResizeMessage(parts);
                break;
            case "restore":
                UserMaximized(false);
                break;
            case "scroll" when parts.Length > 1 && TryNumber(parts[1], out var left):
            {
                var clampedLeft = Math.Max(0, left);
                var nextWidth = parts.Length > 2 && TryNumber(parts[2], out var width) && width > 0 ? width : -1;
                var px = Math.Floor(clampedLeft);
                var offsetText = px == 0 ? "0px" : "-" + px.ToString(CultureInfo.InvariantCulture) + "px";
                jsHorizontalOffset = offsetText;
                Scheduler.Batch(() =>
                {
                    horizontalOffset.Value = offsetText;
                    totalsOffset.Value = offsetText;
                    horizontalScrollLeft.Value = clampedLeft;
                    if (nextWidth > 0) centerViewportWidth.Value = nextWidth;
                });
                break;
            }
            case "scroll-js" when parts.Length > 1 && TryNumber(parts[1], out var left):
            {
                // dnet-blgrid.js already applied style.transform directly on the header and body containers; only update
                // the virtual column window signals here so sub-column scrolling skips full style attribute re-parsing.
                var clampedLeft = Math.Max(0, left);
                var nextWidth = parts.Length > 2 && TryNumber(parts[2], out var width) && width > 0 ? width : -1;
                var px = Math.Floor(clampedLeft);
                jsHorizontalOffset = px == 0 ? "0px" : "-" + px.ToString(CultureInfo.InvariantCulture) + "px";
                Scheduler.Batch(() =>
                {
                    // The totals row is not one of the containers the script moves: it follows this signal.
                    totalsOffset.Value = jsHorizontalOffset;
                    horizontalScrollLeft.Value = clampedLeft;
                    if (nextWidth > 0) centerViewportWidth.Value = nextWidth;
                });
                break;
            }
            case "header-width" when parts.Length > 1 && TryNumber(parts[1], out var width):
                HeaderWithChange((int)width);
                break;
            case "window" when parts.Length == 5 && TryNumber(parts[1], out var top)
                && int.TryParse(parts[2], out var offset) && int.TryParse(parts[3], out var limit) && TryNumber(parts[4], out var height):
                _ = ApplyPhysicalWindow(top, offset, limit, height);
                break;
            case "before" when parts.Length > 3 && TryNumber(parts[1], out var size) && TryNumber(parts[2], out var separation) && TryNumber(parts[3], out var container):
                _ = OnBeforeSpacerVisible((float)size, (float)separation, (float)container);
                break;
            case "after" when parts.Length > 3 && TryNumber(parts[1], out var size) && TryNumber(parts[2], out var separation) && TryNumber(parts[3], out var container):
                _ = OnAfterSpacerVisible((float)size, (float)separation, (float)container);
                break;
        }
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    // Template helpers. Each reads the grid's version, so the bindings follow every change Dnet.Blazor re-renders for.

    private GridLayoutSnapshot<TItem> Layout()
    {
        Track();
        return layoutSnapshot ??= GridLayoutSnapshot<TItem>.Create(gridColumns, Options);
    }

    private string GridContainerClasses()
    {
        Track();
        if (!GridOptions.Value.EnableMaximize) return gridClasses;
        return maximized.Value ? gridClasses + " blg-grid-maximizable blg-grid-maximized" : gridClasses + " blg-grid-maximizable";
    }

    private string MaximizeLabel()
    {
        Track();
        return localizer[maximized.Value ? "Grid.Restore" : "Grid.Maximize"];
    }

    private string MaximizeIconClass()
    {
        Track();
        return "blg-icon " + (maximized.Value ? "blg-icon-restore" : "blg-icon-maximize");
    }

    private bool ShowsLoading() => Loading.Value;

    internal string? AriaBusy() => Loading.Value ? "true" : null;

    private Slot LoadingSlot() => new(() =>
    {
        var template = GridOptions.Value.LoadingTemplate;
        if (template is not null) return template;
        return Text(() => localizer["Common.Loading"]);
    });

    private bool ShowsError()
    {
        Track();
        return refreshException is not null;
    }

    private bool ShowsEmptyStatus()
    {
        Track();
        return refreshException is null && itemsToShow.Count == 0 && (!Options.UseVirtualization || hasResolvedInitialVirtualWindow);
    }

    private Slot ErrorSlot() => new(() =>
    {
        var template = Options.ErrorTemplate;
        if (template is not null) return template.With(refreshException!);
        return Spread(
            Span(Text(() => localizer["Grid.LoadError"])),
            new Button.DnetButton
            {
                Size = Button.DnetButtonSize.Small, ButtonType = "button", OnClick = Retry,
                ChildContent = new Slot(() => Text(() => localizer["Grid.Retry"])),
            });
    });

    private Slot EmptySlot() => new(() =>
    {
        var empty = sourceItemCount == 0;
        var template = empty ? Options.EmptyTemplate : Options.NoResultsTemplate;
        if (template is not null) return template;
        return Text(() => localizer[empty ? "Grid.Empty" : "Grid.NoResults"]);
    });

    private bool HasPinnedLeft() => Layout().PinnedLeftColumns.Count > 0;

    private bool HasPinnedRight() => Layout().PinnedRightColumns.Count > 0;

    private bool HasGroups()
    {
        Track();
        return groupByColumns.Count >= 1;
    }

    private bool IsExpanded()
    {
        Track();
        return isExpanded;
    }

    private int GroupingColumnWidth()
    {
        var group = GroupGridColumn.Value;
        if (activeGroups > 0 && group.Width <= 0) group.Width = 200;
        return activeGroups > 0 ? group.Width : 0;
    }

    private string BodyWrapperStyle()
    {
        var options = GridOptions.Value;
        var offset = options.SuppressPaginationPanel ? Px(options.ScrollWidth + 10) : Px(PaginatorHeight.Value);
        return "height: calc(100% - " + offset + ");";
    }

    private string RootStyle()
    {
        var layout = centerLayout.Value;
        // Keep --_blg-horizontal-offset static on .blg-root so horizontal scroll does not trigger inherited style recalc
        // across all descendant cells; the centre header and body apply non-inherited transform: translateX(...) directly.
        return "--_blg-horizontal-offset: 0px; --_blg-responsive-center-width: " + layout.CenterWidthPx
            + "; --_blg-responsive-canvas-width: " + layout.CanvasWidthPx + "; height: calc(100% - 0px);";
    }

    private string HeaderRows()
    {
        var options = GridOptions.Value;
        var rows = Px(options.HeaderHeight);
        return options.SuppressFilterRow ? rows : rows + " var(--_blg-filter-row-height)";
    }

    // A zone's header grid. Dnet.Blazor writes the left zone's columns without a space after the colon.
    internal string HeaderStyle(Pinned pinned)
    {
        var layout = Layout();
        return pinned switch
        {
            Pinned.Left => "display: grid; grid-template-rows:" + HeaderRows() + "; grid-template-columns:" + layout.PinnedLeftTemplateColumns,
            Pinned.None => WithHorizontalTransform("display: grid; grid-template-rows:" + HeaderRows() + "; grid-template-columns: " + centerLayout.Value.Template),
            Pinned.Right => "display: grid; grid-template-rows:" + HeaderRows() + "; grid-template-columns: " + layout.PinnedRightTemplateColumns,
            _ => throw new ArgumentOutOfRangeException(nameof(pinned), pinned, "Unknown zone."),
        };
    }

    private string WithHorizontalTransform(string style)
    {
        var offset = horizontalOffset.Value;
        if (offset == "0px") offset = jsHorizontalOffset;
        return offset == "0px" ? style : style + "; transform: translateX(" + offset + ")";
    }

    internal HorizontalWindowInfo GetHorizontalWindow() => horizontalWindow.Value;

    // Maps horizontal scroll position and center viewport width onto the mounted column slice plus left/right spacer widths.
    internal static (int Start, int End, int LeftPx, int RightPx) MapHorizontalWindow(
        double scrollLeft, double viewportWidth, int leadingWidth, int[] columnWidths, int overscanCols)
    {
        var n = columnWidths.Length;
        if (viewportWidth <= 0 || n == 0) return (0, n, 0, 0);
        var totalWidth = leadingWidth;
        for (var i = 0; i < n; i++) totalWidth += columnWidths[i];
        if (totalWidth <= viewportWidth) return (0, n, 0, 0);

        var clampedScroll = Math.Clamp(scrollLeft, 0, Math.Max(0, totalWidth - viewportWidth));
        var visibleRight = clampedScroll + viewportWidth;
        var visStart = n - 1;
        var visEnd = n;
        var foundStart = false;
        var x = leadingWidth;
        for (var i = 0; i < n; i++)
        {
            var nextX = x + columnWidths[i];
            if (!foundStart && nextX > clampedScroll)
            {
                visStart = i;
                foundStart = true;
            }

            if (foundStart && x >= visibleRight)
            {
                visEnd = i;
                break;
            }

            x = nextX;
        }

        var start = Math.Max(0, visStart - overscanCols);
        var end = Math.Min(n, Math.Max(start + 1, visEnd + overscanCols));
        if (start == 0 && end == n) return (0, n, 0, 0);

        var leftPx = 0;
        for (var i = 0; i < start; i++) leftPx += columnWidths[i];
        var rightPx = 0;
        for (var i = end; i < n; i++) rightPx += columnWidths[i];
        return (start, end, leftPx, rightPx);
    }

    // A zone's cell grid.
    internal string BodyStyle(Pinned pinned)
    {
        var options = GridOptions.Value;
        // Rows that hold a detail panel's space come on top of the page's rows (ADR-0020).
        var mounted = mountedRowCount.Value;
        var pageSize = pageSizeChoice ?? options.PaginationPageSize;
        var numberOfRows = options.UseVirtualization ? mounted : detailSlotCount > 0 ? Math.Max(pageSize, mounted) : pageSize;
        var columns = pinned switch
        {
            Pinned.Left => Layout().PinnedLeftTemplateColumns,
            Pinned.None => CenterBodyTemplateColumns(),
            Pinned.Right => Layout().PinnedRightTemplateColumns,
            _ => throw new ArgumentOutOfRangeException(nameof(pinned), pinned, "Unknown zone."),
        };
        var style = "display: grid; grid-template-rows:repeat(" + numberOfRows.ToString(CultureInfo.InvariantCulture) + "," + Px(options.RowHeight)
            + "); grid-template-columns: " + columns;
        return pinned == Pinned.None ? WithHorizontalTransform(style) : style;
    }

    private string CenterBodyTemplateColumns()
    {
        var center = centerLayout.Value;
        var hwin = horizontalWindow.Value;
        if (!hwin.Virtualized) return center.Template;

        var tracks = new List<string>(hwin.TotalTracks);
        if (center.HasCenterCheckbox) tracks.Add("40px");
        if (center.HasGrouping) tracks.Add(Px(center.GroupingWidth));
        if (hwin.LeftPx > 0) tracks.Add(Px(hwin.LeftPx));
        var widths = center.ColumnWidths;
        for (var i = hwin.Start; i < hwin.End; i++) tracks.Add(Px(widths[i]));
        if (hwin.RightPx > 0) tracks.Add(Px(hwin.RightPx));
        return string.Join(" ", tracks);
    }

    private string ViewportStyle()
    {
        Track();
        var options = GridOptions.Value;
        var height = options.HeaderHeight + 15;
        // The totals row and its top border take their height from the rows' viewport.
        if (ShowsTotalsRow()) height += TotalsRowHeight() + 1;
        return "height: " + (options.SuppressFilterRow
            ? "calc(100% - " + Px(height) + ")"
            : "calc(100% - " + Px(height) + " - var(--_blg-filter-row-height))") + ";";
    }

    private bool UsesVirtualization() => GridOptions.Value.UseVirtualization;

    private string SpacerBeforeStyle()
    {
        TrackWindow();
        return GetSpacerStyle(PhysicalRowsBefore());
    }

    private string SpacerAfterStyle()
    {
        TrackWindow();
        return GetSpacerStyle(Math.Max(0, SurfaceRows - visibleItemCapacity - PhysicalRowsBefore()));
    }

    private int PhysicalRowsBefore() =>
        Math.Clamp(itemsBefore - pageOffsetRows, 0, Math.Max(0, SurfaceRows - visibleItemCapacity));

    private string VirtualGeometry()
    {
        Track();
        return FormattableString.Invariant($"{itemCount}|{Options.RowHeight}|{virtualDataRevision}|{EffectiveOverscanCount}");
    }

    private string GetSpacerStyle(int itemsInSpacer) =>
        "height: " + (itemsInSpacer * (double)itemSize).ToString(CultureInfo.InvariantCulture) + "px; width: " + Px(bodyHorizontalScrollContainerWidth);

    // What the zones' cells read: the rows of the window, the zone's columns, grouping and the window's offset. They follow the cell
    // version only, so the grid's own markup can change without a refresh of the cells.

    private List<RowNode<TItem>> ZoneRows()
    {
        TrackCells();
        return itemsToShow;
    }

    private List<GridColumn<TItem>> ZoneColumns(Pinned pinned)
    {
        TrackCells();
        var layout = layoutSnapshot ??= GridLayoutSnapshot<TItem>.Create(gridColumns, Options);
        return pinned switch
        {
            Pinned.Left => layout.PinnedLeftColumns,
            Pinned.None => layout.CenterColumns,
            Pinned.Right => layout.PinnedRightColumns,
            _ => throw new ArgumentOutOfRangeException(nameof(pinned), pinned, "Unknown zone."),
        };
    }

    private bool ZoneHasGrouping()
    {
        TrackCells();
        return groupByColumns.Count >= 1;
    }

    private int ZoneRowOffset()
    {
        TrackCells();
        return itemsBefore;
    }

    internal string AriaLabel() => GridOptions.Value.AriaLabelOverride ?? localizer["Grid.Label"];

    internal string AriaRowCount()
    {
        Track();
        return (Options.UseVirtualization ? itemCount : rowNodes.Count).ToString(CultureInfo.InvariantCulture);
    }

    internal string AriaColCount()
    {
        var options = GridOptions.Value;
        var count = Layout().CenterColumns.Count + (options.CheckboxSelectionColumn ? 1 : 0) + (activeGroups > 0 ? 1 : 0);
        return count.ToString(CultureInfo.InvariantCulture);
    }

    internal string AriaMultiselectable() => GridOptions.Value.RowSelectionType == RowSelectionType.Multiple ? "true" : "false";

    private string ScrollSpacerStyle(bool left)
    {
        var layout = Layout();
        var width = Px(left ? layout.PinnedLeftWidth : layout.PinnedRightWidth);
        return "width: " + width + "; min-width: " + width + "; max-width: " + width + ";";
    }

    private string ScrollContainerStyle()
    {
        Track();
        return "width:" + Px(bodyHorizontalScrollContainerWidth);
    }

    private string PaginatorStyle() => "height:" + Px(PaginatorHeight.Value);

    private int CurrentPage()
    {
        Track();
        return searchModel?.PaginationModel?.CurrentPage ?? 0;
    }

    private int PageSize()
    {
        Track();
        return searchModel?.PaginationModel?.PageSize ?? 10;
    }

    private int TotalItems()
    {
        Track();
        return searchModel?.PaginationModel?.ItemsCount ?? 0;
    }

    private IReadOnlyList<int>? PageSizeOptions() => GridOptions.Value.PaginationPageSizeOptions;

    private string? PageSizeLabel() => GridOptions.Value.PaginationPageSizeLabel;

    // The centre columns, when only a window of them is mounted: the behaviour element scrolls to the ones that are not.
    private string? VirtualColumnsAttribute()
    {
        var window = horizontalWindow.Value;
        return window.Virtualized ? window.TotalCount.ToString(CultureInfo.InvariantCulture) : null;
    }

    private string? VirtualizeAttribute() => GridOptions.Value.UseVirtualization ? "" : null;

    private string RootMarginText() => GetVirtualizationRootMargin().ToString(CultureInfo.InvariantCulture);

    private static string Px(int value) => value.ToString(CultureInfo.InvariantCulture) + "px";
}
