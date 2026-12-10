using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// BlgGrid: Dnet.Blazor's grid unit tests (select-all, row height, maximize, header measurement, virtualization, grouping filters,
/// interop lifecycle), adapted to the behaviour element, plus cases from the grid's source.
/// </summary>
public class GridTests
{
    private sealed record Person(string Name, int Age, string Company, bool Locked = false);

    [Theory]
    [InlineData(1700, 0, 27)]
    [InlineData(1700, 500000, 500027)]
    [InlineData(3999595, 900000, 999944)]
    public void Physical_window_stays_within_the_page_even_when_logical_height_exceeds_browser_limits(
        double top, int offset, int expected)
    {
        var physicalRows = BlgGrid<Person>.DefaultSurfaceLimit / 40;
        Assert.Equal((expected, 56), BlgGrid<Person>.MapPhysicalWindow(top, offset, physicalRows, 40, 405, 300, 15));
    }

    private static readonly Person[] People =
    [
        new("Ana", 34, "Acme"),
        new("Luis", 28, "Globex", Locked: true),
        new("Marta", 41, "Acme"),
        new("Bruno", 28, "Initech"),
    ];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns() =>
    [
        new()
        {
            ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 200, CellDataType = CellDataType.Text,
            CellDataFn = c => c.RowData!.Name, Sortable = true, EnableSimpleFilter = true, ShowGroupingButtons = true,
        },
        new()
        {
            ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataType = CellDataType.Number,
            CellDataFn = c => c.RowData!.Age, Sortable = true,
        },
        new()
        {
            ColumnId = 3, ColumnOrder = 3, DataField = "Company", HeaderName = "Company", Width = 150, CellDataType = CellDataType.Text,
            CellDataFn = c => c.RowData!.Company, ShowGroupingButtons = true,
        },
    ];

    private static BlgGrid<Person> Grid(GridOptions<Person>? options = null, List<GridColumn<Person>>? columns = null, IEnumerable<Person>? data = null) => new()
    {
        GridData = new(data ?? People),
        GridColumns = new(columns ?? Columns()),
        GridOptions = new(options ?? new GridOptions<Person> { UseVirtualization = false }),
    };

    private static TestRenderer Render<T>(BlgGrid<T> grid) => TestRenderer.Render(new Host(() => grid.Render()), new Services().AddDnet());

    private static string[] Names(TestRenderer r) =>
        r.FindAll(".blg-center-cols-container [role=gridcell][aria-colindex='1']").Select(c => c.Text.Trim()).ToArray();

    // The rows shown in the centre zone: there is no row element, so the cells' row positions are counted.
    private static int RowCount(TestRenderer r) =>
        r.FindAll(".blg-center-cols-container [data-blg-row-index]").Select(c => c.GetAttribute("data-blg-row-index")).Distinct().Count();

    private static void Behavior(TestRenderer r, string message)
    {
        r.Dispatch(r.Find("dnet-blgrid-behaviors"), new DomEvent("change", value: message));
        Scheduler.Flush();
    }

    [Fact]
    public void Renders_the_header_and_rows_with_Dnet_Blazors_classes_and_ARIA()
    {
        using var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple }));
        var container = r.Find(".blg-arcadia-theme");
        Assert.Equal("blg-arcadia-theme", container.GetAttribute("class"));
        Assert.Equal("height: calc(100% - 0px);", container.GetAttribute("style"));
        var header = r.Find(".blg-header-container");
        Assert.StartsWith("blg-header-", header.GetAttribute("id"));
        Assert.Equal("rowgroup", header.GetAttribute("role"));
        Assert.Equal("display: grid; grid-template-rows:40px; grid-template-columns: 40px minmax(200px, 1fr) minmax(100px, 1fr) minmax(150px, 1fr)", header.GetAttribute("style"));
        var columnHeaders = r.FindAll(".blg-header-container [role=columnheader]");
        Assert.Equal(4, columnHeaders.Count);
        Assert.Equal("Seleccionar todas las filas", columnHeaders[0].Find("input").GetAttribute("aria-label"));
        Assert.Equal("none", columnHeaders[1].GetAttribute("aria-sort"));
        Assert.Equal("Name", columnHeaders[1].GetAttribute("title"));
        Assert.Equal("Ordenar por Name", columnHeaders[1].Find(".blg-header-sort-button").GetAttribute("aria-label"));
        Assert.Equal("blg-icon blg-icon-sort", columnHeaders[1].Find(".blg-header-icon-button span").GetAttribute("class"));
        Assert.Equal("200", columnHeaders[1].Find("[role=separator]").GetAttribute("aria-valuenow"));

        var grid = r.Find(".blg-center-cols-container");
        Assert.Equal("grid", grid.GetAttribute("role"));
        Assert.Equal("Grid de datos", grid.GetAttribute("aria-label"));
        Assert.Equal("4", grid.GetAttribute("aria-rowcount"));
        Assert.Equal("4", grid.GetAttribute("aria-colcount"));
        Assert.Equal("true", grid.GetAttribute("aria-multiselectable"));
        Assert.Equal("display: grid; grid-template-rows:repeat(25,56px); grid-template-columns: 40px minmax(200px, 1fr) minmax(100px, 1fr) minmax(150px, 1fr)", grid.GetAttribute("style"));
        Assert.Equal(["Ana", "Luis", "Marta", "Bruno"], Names(r));
        var first = r.Find("#Row0Cell1");
        Assert.Equal("gridcell", first.GetAttribute("role"));
        Assert.Equal("blg-cell blg-cell-value", first.GetAttribute("class"));
        Assert.Equal("0", first.GetAttribute("tabindex"));
        Assert.Equal("1", first.GetAttribute("aria-rowindex"));
        Assert.Equal("1", first.GetAttribute("aria-colindex"));
        Assert.Equal("false", first.GetAttribute("aria-selected"));
        Assert.Equal("justify-content: flex-start; grid-column-end: span 1; grid-row-end: span 1; ", first.GetAttribute("style"));
        Assert.Equal("Ana", first.GetAttribute("title"));
        Assert.Equal("-1", r.Find("#Row0Cell2").GetAttribute("tabindex"));
        Assert.Equal("blg-cell blg-cell-value blg-cell-row-end", r.Find("#Row0Cell3").GetAttribute("class"));
        Assert.Equal("blg-cell blg-cell-value blg-selection-checkbox-wrapper blg-cell-row-start", r.Find("#Row0Cell0").GetAttribute("class"));
        Assert.Equal("Seleccionar fila 1", r.Find("#Row0Cell0 input").GetAttribute("aria-label"));

        var behaviors = r.Find("dnet-blgrid-behaviors");
        Assert.True(behaviors.HasAttribute("hidden"));
        Assert.Equal(header.GetAttribute("id"), behaviors.GetAttribute("data-header"));
        Assert.False(behaviors.HasAttribute("data-virtualize"));
        Assert.Single(r.FindAll(".dnet-paginator"));
    }

    [Fact]
    public void Sorting_from_the_header_cycles_ascending_descending_and_back()
    {
        using var r = Render(Grid());
        var sort = r.FindAll(".blg-header-sort-button")[1];
        r.Click(sort);
        Scheduler.Flush();
        Assert.Equal(["Luis", "Bruno", "Ana", "Marta"], Names(r));
        Assert.Equal("ascending", r.FindAll("[role=columnheader]")[1].GetAttribute("aria-sort"));
        Assert.Equal("blg-icon blg-icon-asc", r.FindAll(".blg-header-icon-button span")[1].GetAttribute("class"));
        r.Click(r.FindAll(".blg-header-sort-button")[1]);
        Scheduler.Flush();
        Assert.Equal(["Marta", "Ana"], Names(r).Take(2));
        Assert.Equal("descending", r.FindAll("[role=columnheader]")[1].GetAttribute("aria-sort"));
        r.Click(r.FindAll(".blg-header-sort-button")[1]);
        Scheduler.Flush();
        Assert.Equal(["Ana", "Luis", "Marta", "Bruno"], Names(r));
        Assert.Equal("none", r.FindAll("[role=columnheader]")[1].GetAttribute("aria-sort"));
    }

    [Fact]
    public async Task Simple_filters_filter_rows_and_the_status_reports_no_results()
    {
        var filters = new List<SearchModel>();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, SuppressFilterRow = false });
        grid.OnFilterChanged = filters.Add;
        using var r = Render(grid);
        var input = r.Find(".blg-filter-cell .blg-filter-field input");
        Assert.Equal("Filtrar Name", input.GetAttribute("aria-label"));
        Assert.Equal(3, r.FindAll(".blg-filter-cell").Count);
        r.Input(input, "ar");
        Scheduler.Flush();
        // OnStopTyping fires after the input's debounce.
        for (var i = 0; i < 100 && Names(r).Length != 1; i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }

        Assert.Equal(["Marta"], Names(r));
        Assert.NotEmpty(filters);

        r.Input(r.Find(".blg-filter-cell .blg-filter-field input"), "zz");
        for (var i = 0; i < 100 && r.FindAll(".blg-grid-status").Count == 0; i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }

        Assert.Equal("No hay resultados para los filtros actuales.", r.Find(".blg-grid-status[role=status]").Text.Trim());
        await grid.DeselectAllFiltered();
        Scheduler.Flush();
        Assert.Equal(4, Names(r).Length);
        Assert.Equal("", r.Find(".blg-filter-cell .blg-filter-field input").GetProperty("value"));
    }

    [Fact]
    public void Grouping_from_the_header_adds_group_rows_that_collapse_and_expand()
    {
        var groups = new List<GroupModel>();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, EnableGrouping = true });
        grid.OnGroupingChanged = groups.Add;
        using var r = Render(grid);
        var groupButtons = r.FindAll(".blg-header-container .blg-header-icon-button .blg-icon-radio-button-off");
        Assert.Equal(2, groupButtons.Count);
        r.Click(r.FindAll(".blg-header-container [aria-label='Agrupar por Company']")[0]);
        Scheduler.Flush();
        var toggles = r.FindAll(".blg-tree-toggle");
        Assert.Equal(3, toggles.Count);
        Assert.Equal("true", toggles[0].GetAttribute("aria-expanded"));
        Assert.Equal(["Acme", "Globex", "Initech"], r.FindAll(".blg-tree-group-content").Select(s => s.Text.Trim()));
        Assert.Equal("Grupo", r.Find(".blg-header-container .blg-header-cell-text").Text.Trim());
        Assert.Contains("200px", r.Find(".blg-header-container").GetAttribute("style"));
        Assert.Equal(7, RowCount(r));

        r.Click(toggles[0]);
        Scheduler.Flush();
        Assert.Equal(5, RowCount(r));
        Assert.Equal("false", r.FindAll(".blg-tree-toggle")[0].GetAttribute("aria-expanded"));
        Assert.Equal("blg-icon blg-icon-tree-closed", r.Find(".blg-tree-toggle span").GetAttribute("class"));

        // The header's collapse-all button, then ungrouping.
        r.Click(r.Find(".blg-header-container [aria-label='Contraer todos los grupos']"));
        Scheduler.Flush();
        Assert.Equal(3, RowCount(r));
        r.Click(r.Find(".blg-header-container [aria-label='Quitar agrupación por Company']"));
        Scheduler.Flush();
        Assert.Equal(4, Names(r).Length);
        Assert.Empty(groups);
    }

    [Fact]
    public async Task Selection_by_checkbox_and_click_raises_the_selected_rows_and_skips_disabled_ones()
    {
        // Dnet.Blazor's GridSelectAllTests.
        List<RowNode<Person>>? selection = null;
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple, DisableRow = p => p.Locked });
        grid.OnSelectionChanged = rows => selection = rows;
        using var r = Render(grid);
        await grid.SelectAll();
        Scheduler.Flush();
        Assert.Equal(["Ana", "Bruno", "Marta"], grid.GetSelectedNodes(visibleOnly: false).Where(n => n.RowData is not null).Select(n => n.RowData!.Name).Order());
        await grid.DeselectAll();
        Scheduler.Flush();
        Assert.Empty(grid.GetSelectedNodes(visibleOnly: false));

        r.Dispatch(r.Find("#Row2Cell0 input"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.Equal(["Marta"], selection!.Select(n => n.RowData!.Name));
        Assert.Contains("blg-row-selected", r.Find("#Row2Cell1").GetAttribute("class"));
        Assert.Equal("true", r.Find("#Row2Cell1").GetAttribute("aria-selected"));
        Assert.Equal(true, r.Find("#Row2Cell0 input").GetProperty("checked"));

        // The header checkbox selects every enabled row.
        r.Click(r.Find(".blg-header-container input[type=checkbox]"));
        Scheduler.Flush();
        Assert.Equal(["Ana", "Bruno", "Marta"], selection!.Select(n => n.RowData!.Name).Order());
        Assert.Contains("blg-row-disabled", r.Find("#Row1Cell1").GetAttribute("class"));
        Assert.Equal("true", r.Find("#Row1Cell1").GetAttribute("aria-disabled"));
        // A disabled row's checkbox is not rendered.
        Assert.Empty(r.FindAll("#Row1Cell0 input"));
    }

    [Fact]
    public void Clicking_a_row_marks_or_selects_it_by_the_options()
    {
        var clicked = new List<string>();
        CellClikedData<Person>? cell = null;
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false });
        grid.OnRowClicked = row => clicked.Add(row.RowData!.Name);
        grid.OnCellClicked = data => cell = data;
        using var r = Render(grid);
        r.Click(r.Find("#Row0Cell2"));
        Scheduler.Flush();
        Assert.Contains("blg-row-clicked", r.Find("#Row0Cell1").GetAttribute("class"));
        Assert.Equal(["Ana"], clicked);
        Assert.Equal("Age", cell!.DataField);
        r.Click(r.Find("#Row2Cell1"));
        Scheduler.Flush();
        Assert.DoesNotContain("blg-row-clicked", r.Find("#Row0Cell1").GetAttribute("class"));
        Assert.Contains("blg-row-clicked", r.Find("#Row2Cell1").GetAttribute("class"));
        r.KeyDown(r.Find("#Row3Cell1"), "Enter");
        Scheduler.Flush();
        Assert.Equal(["Ana", "Marta", "Bruno"], clicked);
    }

    [Fact]
    public void With_row_click_selection_a_click_selects_and_a_second_click_deselects()
    {
        List<RowNode<Person>>? selection = null;
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, SuppressRowClickSelection = false });
        grid.OnSelectionChanged = rows => selection = rows;
        using var r = Render(grid);
        r.Click(r.Find("#Row0Cell1"));
        Scheduler.Flush();
        Assert.Equal(["Ana"], selection!.Select(n => n.RowData!.Name));
        Assert.Contains("blg-row-selected", r.Find("#Row0Cell1").GetAttribute("class"));
        // Single selection: another row replaces it.
        r.Click(r.Find("#Row2Cell1"));
        Scheduler.Flush();
        Assert.Equal(["Marta"], selection!.Select(n => n.RowData!.Name));
        Assert.DoesNotContain("blg-row-selected", r.Find("#Row0Cell1").GetAttribute("class"));
    }

    [Fact]
    public void Pagination_shows_one_page_and_moves_between_pages()
    {
        var many = Enumerable.Range(1, 30).Select(i => new Person("P" + i.ToString("00"), i, "C")).ToArray();
        using var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, PaginationPageSize = 10 }, data: many));
        Assert.Equal(10, Names(r).Length);
        Assert.Equal("P01", Names(r)[0]);
        Assert.Contains("1 - 10", r.Find(".dnet-paginator").Text);
        r.Click(r.FindAll(".dnet-paginator button")[2]);
        Scheduler.Flush();
        Assert.Equal("P11", Names(r)[0]);
        Assert.Equal("1", r.Find("[role=gridcell]").GetAttribute("aria-rowindex"));
    }

    [Fact]
    public void Replacing_options_updates_the_header_rows_and_selection()
    {
        var initial = new GridOptions<Person> { UseVirtualization = false };
        var options = new Signal<GridOptions<Person>>(initial);
        var grid = Grid();
        grid.GridOptions = new(() => options.Value);
        List<RowNode<Person>>? selected = null;
        grid.OnSelectionChanged = rows => selected = rows;
        using var r = Render(grid);

        options.Value = new()
        {
            UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple,
            DisableRow = p => p.Locked, SuppressRowClickSelection = false, HeaderHeight = 75, RowClasses = ["updated"],
        };
        Scheduler.Flush();
        Assert.Equal("4", r.Find(".blg-center-cols-container").GetAttribute("aria-colcount"));
        Assert.Single(r.FindAll(".blg-header-container input[type=checkbox]"));
        Assert.Equal("flex: 1 0 40px; height: 75px; border: none", r.Find(".blg-header-container [role=columnheader]").GetAttribute("style"));
        Assert.Contains("updated", r.Find("#Row0Cell1").GetAttribute("class")!.Split(' '));
        Assert.Equal(3, r.FindAll(".blg-center-cols-container input[type=checkbox]").Count);
        Assert.Equal("true", r.Find("#Row1Cell1").GetAttribute("aria-disabled"));
        r.Click(r.Find("#Row0Cell1"));
        r.Click(r.Find("#Row2Cell1"));
        Scheduler.Flush();
        Assert.Equal(["Ana", "Marta"], selected!.Select(row => row.RowData!.Name));
        options.Value = initial;
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".blg-header-container input[type=checkbox]"));
        Assert.Empty(r.FindAll(".blg-center-cols-container input[type=checkbox]"));
        Assert.Equal("3", r.Find(".blg-center-cols-container").GetAttribute("aria-colcount"));
        Assert.DoesNotContain("updated", r.Find("#Row0Cell1").GetAttribute("class")!.Split(' '));
    }

    [Fact]
    public void Row_and_header_heights_follow_the_options()
    {
        // Dnet.Blazor's GridRowHeightTests: filter cells carry no height; the grouping cell follows the row height.
        using var r = Render(Grid(new GridOptions<Person>
        {
            UseVirtualization = false, SuppressFilterRow = false, CheckboxSelectionColumn = true, EnableGrouping = true, IsDebugMode = true, RowHeight = 48,
        }));
        var filterCells = r.FindAll(".blg-header-container .blg-filter-cell");
        Assert.Equal(5, filterCells.Count);
        Assert.All(filterCells, cell => Assert.DoesNotContain("height:", cell.GetAttribute("style") ?? ""));
        Assert.Contains("height: 40px", r.FindAll(".blg-header-container .blg-header-cell")
            .First(c => !c.HasAttribute("role") && (c.GetAttribute("class") ?? "").Contains("notpinned")).GetAttribute("style"));
        Assert.Contains("height: 48px", r.Find("#Row0Cell0").GetAttribute("style"));
    }

    [Fact]
    public void The_maximize_button_toggles_the_grid_and_Escape_restores_it()
    {
        // Dnet.Blazor's GridMaximizeTests; Escape comes from the behaviour element.
        using (var plain = Render(Grid()))
        {
            Assert.Empty(plain.FindAll(".blg-maximize-button"));
        }

        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, EnableMaximize = true });
        using var r = Render(grid);
        var container = r.Find(".blg-arcadia-theme");
        Assert.Equal("blg-arcadia-theme blg-grid-maximizable", container.GetAttribute("class"));
        Assert.Equal("Maximizar tabla", r.Find(".blg-maximize-button").GetAttribute("aria-label"));
        Assert.Single(r.FindAll(".blg-maximize-button .blg-icon-maximize"));
        r.Click(r.Find(".blg-maximize-button"));
        Scheduler.Flush();
        Assert.True(grid.IsMaximized);
        Assert.Equal("blg-arcadia-theme blg-grid-maximizable blg-grid-maximized", r.Find(".blg-arcadia-theme").GetAttribute("class"));
        Assert.Equal("Restaurar tabla", r.Find(".blg-maximize-button").GetAttribute("title"));
        Behavior(r, "restore");
        Assert.False(grid.IsMaximized);

    }

    [Fact]
    public void The_behaviour_element_reports_scroll_header_width_and_pointer_leave()
    {
        using var r = Render(Grid());
        Behavior(r, "scroll|120.6");
        Assert.Contains("transform: translateX(-120px)", r.Find(".blg-center-cols-container").GetAttribute("style"));
        Assert.Contains("transform: translateX(-120px)", r.Find(".blg-header-container").GetAttribute("style"));
        Assert.Contains("--_blg-horizontal-offset: 0px;", r.Find(".blg-root").GetAttribute("style"));
        Behavior(r, "header-width|724");
        Assert.Equal("width:724px", r.Find(".blg-body-horizontal-scroll-container").GetAttribute("style"));
        Behavior(r, "mouseleave");
        Behavior(r, "unknown|1");
    }

    [Fact]
    public void Simultaneous_grids_have_their_own_header_ids()
    {
        // Dnet.Blazor's GridHeaderMeasurementTests.
        using var r = TestRenderer.Render(new Host(() => Div(Grid().Render(), Grid().Render())), new Services().AddDnet());
        var headers = r.FindAll(".blg-header-container");
        Assert.Equal(2, headers.Count);
        Assert.NotEqual(headers[0].GetAttribute("id"), headers[1].GetAttribute("id"));
        var behaviors = r.FindAll("dnet-blgrid-behaviors");
        Assert.Equal(headers[0].GetAttribute("id"), behaviors[0].GetAttribute("data-header"));
        Assert.Equal(headers[1].GetAttribute("id"), behaviors[1].GetAttribute("data-header"));
    }

    [Fact]
    public void Virtualization_seeds_a_window_and_slides_it_with_the_spacers()
    {
        var many = Enumerable.Range(1, 200).Select(i => new Person("P" + i.ToString("000"), i, "C")).ToArray();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = true, OverscanCount = 3, RowHeight = 40, Pagination = false, SuppressPaginationPanel = true }, data: many);
        using var r = Render(grid);
        var behaviors = r.Find("dnet-blgrid-behaviors");
        Assert.True(behaviors.HasAttribute("data-virtualize"));
        Assert.Equal("60", behaviors.GetAttribute("data-root-margin"));
        // The seeded window (2 × overscan + 1 = 7 rows) becomes 2 × overscan after mount, before the observer reports a viewport,
        // as Dnet.Blazor's first render does.
        Assert.Equal(6, Names(r).Length);
        Assert.Equal("200", r.Find(".blg-center-cols-container").GetAttribute("aria-rowcount"));
        var spacers = r.Find(".blg-viewport").Children;
        Assert.Equal("height: 0px; width: 0px", spacers[0].GetAttribute("style"));
        Assert.Equal("height: 7760px; width: 0px", spacers[2].GetAttribute("style"));

        // The top spacer is visible after scrolling 400px into a 400px viewport.
        Behavior(r, "before|800|280|400");
        var diagnostics = grid.GetDiagnostics();
        Assert.Equal(17, diagnostics.ItemsBefore);
        Assert.Equal(16, diagnostics.VisibleItemCapacity);
        Assert.Equal("P018", Names(r)[0]);
        Assert.Equal("18", r.Find(".blg-center-cols-container [role=gridcell]").GetAttribute("aria-rowindex"));
        Assert.Equal("height: 680px; width: 0px", r.Find(".blg-viewport").Children[0].GetAttribute("style"));
        Behavior(r, "after|6800|640|400");
        Assert.True(grid.GetDiagnostics().ItemsBefore > 17);
    }

    [Theory]
    [InlineData(40, 15, 300)]
    [InlineData(40, 3, 60)]
    [InlineData(40, 0, 50)]
    public void Observer_margin_prefetches_before_the_overscan_buffer_is_exhausted(int rowHeight, int overscanCount, int expectedMargin)
    {
        using var r = Render(Grid(new GridOptions<Person> { UseVirtualization = true, RowHeight = rowHeight, OverscanCount = overscanCount }));
        Assert.Equal(expectedMargin.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Find("dnet-blgrid-behaviors").GetAttribute("data-root-margin"));
    }

    [Theory]
    [InlineData(100, 56, true)]
    [InlineData(112, 56, true)]
    [InlineData(113, 56, false)]
    [InlineData(100_000, 56, false)]
    public void Small_paged_sets_avoid_unnecessary_window_swaps(int itemCount, int capacity, bool expected) =>
        Assert.Equal(expected, BlgGrid<Person>.FitsInTwoVirtualWindows(itemCount, capacity));

    [Fact]
    public void Legacy_overscan_applies_only_to_the_grid_that_receives_it()
    {
        var shared = new GridOptions<Person> { OverscanCount = 15, UseVirtualization = false };
        var overridden = Grid(shared);
#pragma warning disable CS0618
        overridden.OverscanCount = 4;
#pragma warning restore CS0618
        var usingOptions = Grid(shared);
        using var r = TestRenderer.Render(new Host(() => Div(overridden.Render(), usingOptions.Render())), new Services().AddDnet());
        Assert.Equal(15, shared.OverscanCount);
        Assert.Equal(4, overridden.GetDiagnostics().OverscanCount);
        Assert.Equal(15, usingOptions.GetDiagnostics().OverscanCount);
    }

    [Fact]
    public void Repeated_source_instances_get_unique_rows_and_empty_data_shows_the_empty_status()
    {
        var repeated = new Person("Ana", 1, "A");
        using (var r = Render(Grid(data: [repeated, repeated])))
        {
            Assert.Equal(2, RowCount(r));
            Assert.Equal(["Row0Cell1", "Row1Cell1"], r.FindAll("[aria-colindex='1']").Select(c => c.GetAttribute("id")!));
        }

        using var empty = Render(Grid(data: []));
        Assert.Equal("No hay datos.", empty.Find(".blg-grid-status[role=status]").Text.Trim());
    }

    [Fact]
    public void Grouping_reapplies_only_active_filters()
    {
        // Dnet.Blazor's GridGroupingPerformanceTests.
        var columns = Columns();
        var grid = Grid(columns: columns);
        using var r = Render(grid);
        Assert.False(grid.HasActiveSimpleFilters());
        Assert.False(grid.HasActiveAdvancedFilters());
        columns[0].Filter = "Ada";
        columns[2].AdvancedFilterModel.Value = "Acme";
        Assert.True(grid.HasActiveSimpleFilters());
        Assert.True(grid.HasActiveAdvancedFilters());
    }

    [Fact]
    public void Cell_templates_spans_and_row_classes_render()
    {
        var columns = Columns();
        columns[0].CellTemplateFn = cell => Strong(Class("name-template"), cell.RowData!.Name);
        columns[1].ColumnSpanFn = cell => cell.RowData!.Name == "Bruno" ? 2u : 1u;
        columns[2].RowSpanFn = cell => cell.RowData!.Name == "Ana" ? 2u : 1u;
        columns[2].CellStyleFn = _ => "color: red;";
        var options = new GridOptions<Person> { UseVirtualization = false, RowAlternateColorSchema = true, RowClassFn = cell => ["custom-row"] };
        using var r = Render(Grid(options, columns));
        Assert.Equal("Ana", r.Find("#Row0Cell1 .name-template").Text);
        Assert.Contains("blg-row-odd", r.Find("#Row0Cell1").GetAttribute("class"));
        Assert.Contains("custom-row", r.Find("#Row0Cell1").GetAttribute("class"));
        Assert.Contains("blg-row-even", r.Find("#Row1Cell1").GetAttribute("class"));
        // Ana's company spans Luis's row; Bruno's age spans the company column.
        Assert.Equal("justify-content: flex-start; grid-column-end: span 1; grid-row-end: span 2; color: red;", r.Find("#Row0Cell3").GetAttribute("style"));
        Assert.Equal("2", r.Find("#Row0Cell3").GetAttribute("data-blg-row-span"));
        Assert.Empty(r.FindAll("#Row1Cell3"));
        Assert.Contains("grid-column-end: span 2", r.Find("#Row3Cell2").GetAttribute("style"));
        Assert.Empty(r.FindAll("#Row3Cell3"));
    }
    [Fact]
    public void Cells_are_the_children_of_their_zone_grids_with_no_row_element()
    {
        // Dnet.Blazor renders each zone's cells straight into its CSS grid: there is no row element, in the body or in the header.
        var columns = Columns();
        columns[0].Pinned = Pinned.Left;
        using var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple }, columns));
        Assert.Empty(r.FindAll("[data-dnet-host]"));

        var center = r.Find(".blg-center-cols-container");
        Assert.Equal(r.Find(".blg-center-cols-viewport"), center.Parent);
        Assert.Equal(4 * 3, center.Children.Count);
        Assert.All(center.Children, cell => Assert.StartsWith("blg-cell blg-cell-value", cell.GetAttribute("class")));
        Assert.Equal(["Row0Cell0", "Row0Cell1", "Row0Cell2", "Row1Cell0", "Row1Cell1"], center.Children.Take(5).Select(c => c.GetAttribute("id")!));

        var left = r.Find(".blg-pinned-left-cols-container");
        Assert.Equal(r.Find(".blg-viewport-wrapper"), left.Parent);
        Assert.Equal("presentation", left.GetAttribute("role"));
        Assert.Equal(["Ana", "Luis", "Marta", "Bruno"], left.Children.Select(c => c.Text.Trim()));
        Assert.All(left.Children, cell => Assert.Equal("gridcell", cell.GetAttribute("role")));

        var header = r.Find(".blg-header-container");
        Assert.Equal(r.Find(".blg-header-viewport"), header.Parent);
        Assert.All(header.Children, cell => Assert.Contains("blg-header-cell", cell.GetAttribute("class")));
        var leftHeader = r.Find(".blg-pinned-left-header");
        Assert.Equal(r.Find(".blg-header"), leftHeader.Parent);
        Assert.Equal("presentation", leftHeader.GetAttribute("role"));
        Assert.StartsWith("display: grid; grid-template-rows:40px; grid-template-columns:", leftHeader.GetAttribute("style"));
        Assert.All(leftHeader.Children, cell => Assert.Contains("blg-header-cell", cell.GetAttribute("class")));
    }

    [Fact]
    public async Task Replacing_some_rows_of_the_data_writes_only_their_changed_cells()
    {
        var data = Enumerable.Range(0, 100).Select(i => new Person("P" + i, i, "C")).ToList();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, Pagination = false, SuppressPaginationPanel = true, RowKeySelector = p => p.Age }, data: data);
        using var r = Render(grid);
        Assert.Equal(300, grid.GetDiagnostics().MountedCellCount);
        var untouched = r.Find("#Row50Cell1");
        var before = grid.GetDiagnostics().CellUpdateCount;

        var next = data.ToList();
        foreach (var i in new[] { 3, 40, 77 }) next[i] = next[i] with { Name = "Changed " + i };
        await grid.SetRowDataAsync(next);
        Scheduler.Flush();

        // Three names changed: three cells are written; every other cell keeps its element and is not touched.
        Assert.Equal(3, grid.GetDiagnostics().CellUpdateCount - before);
        Assert.Equal(["Changed 3", "Changed 40", "Changed 77"], new[] { 3, 40, 77 }.Select(i => r.Find($"#Row{i}Cell1").Text.Trim()));
        Assert.Equal("Changed 3", r.Find("#Row3Cell1").GetAttribute("title"));
        Assert.Equal(untouched, r.Find("#Row50Cell1"));
        Assert.True(untouched.IsConnected);
        Assert.Equal(300, grid.GetDiagnostics().MountedCellCount);
    }

    [Fact]
    public void Clicks_write_only_the_cells_of_the_rows_they_change_and_scrolling_writes_none()
    {
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false });
        using var r = Render(grid);
        var before = grid.GetDiagnostics().CellUpdateCount;
        r.Click(r.Find("#Row0Cell2"));
        Scheduler.Flush();
        // Ana's three cells are marked.
        Assert.Equal(3, grid.GetDiagnostics().CellUpdateCount - before);
        r.Click(r.Find("#Row2Cell1"));
        Scheduler.Flush();
        // Ana's are unmarked and Marta's marked; Luis's and Bruno's are not touched.
        Assert.Equal(9, grid.GetDiagnostics().CellUpdateCount - before);
        Behavior(r, "scroll|80");
        Behavior(r, "header-width|900");
        Assert.Equal(9, grid.GetDiagnostics().CellUpdateCount - before);
        Assert.Contains("transform: translateX(-80px)", r.Find(".blg-center-cols-container").GetAttribute("style"));
        Assert.Contains("transform: translateX(-80px)", r.Find(".blg-header-container").GetAttribute("style"));
    }

    [Fact]
    public void Sliding_the_virtual_window_keeps_the_cells_of_the_rows_that_stay()
    {
        var many = Enumerable.Range(1, 200).Select(i => new Person("P" + i.ToString("000"), i, "C")).ToArray();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = true, OverscanCount = 3, RowHeight = 40, Pagination = false, SuppressPaginationPanel = true }, data: many);
        using var r = Render(grid);
        Behavior(r, "window|0|0|4000000|400");
        Assert.Equal((0, 19), (grid.GetDiagnostics().ItemsBefore, grid.GetDiagnostics().RenderedItemCount));
        Assert.Equal(19 * 3, grid.GetDiagnostics().MountedCellCount);
        var staying = r.Find("[aria-rowindex='10'][aria-colindex='1']");
        var before = grid.GetDiagnostics().CellUpdateCount;

        Behavior(r, "window|200|0|4000000|400");
        Assert.Equal(2, grid.GetDiagnostics().ItemsBefore);
        Assert.Equal(staying, r.Find("[aria-rowindex='10'][aria-colindex='1']"));
        // Two rows enter (six new cells) and the new first row's first cell takes the initial focus; no other cell is written.
        Assert.Equal(7, grid.GetDiagnostics().CellUpdateCount - before);
        Assert.Equal("0", r.Find("[aria-rowindex='3'][aria-colindex='1']").GetAttribute("tabindex"));
        Assert.Equal(19 * 3, grid.GetDiagnostics().MountedCellCount);
    }

    [Fact]
    public void Vertical_scroll_keeps_header_version_untouched_and_recycles_plain_cells_on_jump()
    {
        var many = Enumerable.Range(1, 200).Select(i => new Person("P" + i.ToString("000"), i, "C")).ToArray();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = true, OverscanCount = 3, RowHeight = 40, Pagination = false, SuppressPaginationPanel = true }, data: many);
        using var r = Render(grid);
        Behavior(r, "window|0|0|4000000|400");
        var versionBeforeScroll = grid.Version;
        var initialFirstCell = r.Find("[aria-rowindex='1'][aria-colindex='1']");

        // Small slide: header/chrome version does not tick; departing first cell is recycled for the entering row.
        Behavior(r, "window|200|0|4000000|400");
        Assert.Equal(versionBeforeScroll, grid.Version);
        Assert.True(initialFirstCell.IsConnected);
        Assert.Equal("P020", initialFirstCell.Text.Trim());

        // Full jump (no overlapping rows): every plain cell stays in place and is patched without cloning new elements.
        var firstCellBeforeJump = r.Find("[aria-colindex='1']");
        Behavior(r, "window|4000|0|4000000|400");
        Assert.Equal(versionBeforeScroll, grid.Version);
        Assert.True(firstCellBeforeJump.IsConnected);
        Assert.Equal(firstCellBeforeJump, r.Find("[aria-colindex='1']"));
        Assert.Equal("98", firstCellBeforeJump.GetAttribute("aria-rowindex"));
        Assert.Equal("P098", firstCellBeforeJump.Text.Trim());
        Assert.True(initialFirstCell.IsConnected);
        Assert.Equal("P115", initialFirstCell.Text.Trim());
    }

    private sealed class MutableRow(int id, string name, double salary)
    {
        public int Id { get; set; } = id;
        public string Name { get; set; } = name;
        public double Salary { get; set; } = salary;
    }

    [Fact]
    public async Task Incremental_SetRowDataAsync_updates_plain_sorted_and_filtered_views_without_rebuilding_unchanged_rows()
    {
        var data = Enumerable.Range(0, 100).Select(i => new MutableRow(i, "Row " + i, (i * 17 % 100) + 0.5)).ToList();
        var columns = new List<GridColumn<MutableRow>>
        {
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = "Name", DataField = "Name", Width = 140, CellDataFn = p => p.RowData!.Name, CellDataType = CellDataType.Text, EnableSimpleFilter = true, Sortable = true },
            new() { ColumnId = 2, ColumnOrder = 2, HeaderName = "Salary", DataField = "Salary", Width = 120, CellDataFn = p => p.RowData!.Salary, CellDataType = CellDataType.Number, IsDecimalCellDataType = true, Sortable = true, EnableAdvancedFilter = true },
        };
        var grid = new BlgGrid<MutableRow>
        {
            GridData = new(data),
            GridColumns = new(columns),
            GridOptions = new(new GridOptions<MutableRow> { UseVirtualization = true, OverscanCount = 3, RowHeight = 40, Pagination = false, SuppressPaginationPanel = true, EnableSorting = true, EnableFilter = true, SuppressFilterRow = false }),
        };
        using var r = Render(grid);
        Behavior(r, "window|0|0|4000000|400");

        // 1. Plain view: replace 3 rows without RowKeySelector; only 3 cells update and untouched elements stay connected.
        var untouched = r.Find("[aria-rowindex='5'][aria-colindex='1']");
        var versionBefore = grid.Version;
        var before = grid.GetDiagnostics().CellUpdateCount;
        var next = new List<MutableRow>(data);
        next[0] = new MutableRow(0, "Updated 0", data[0].Salary);
        next[1] = new MutableRow(1, "Updated 1", data[1].Salary);
        next[2] = new MutableRow(2, "Updated 2", data[2].Salary);
        data = next;
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        Assert.Equal(versionBefore, grid.Version);
        Assert.Equal(3, grid.GetDiagnostics().CellUpdateCount - before);
        Assert.True(untouched.IsConnected);
        Assert.Equal("Updated 0", r.Find("[aria-rowindex='1'][aria-colindex='1']").Text.Trim());

        // 2. Plain view in-place mutation (same reference): still updates the mounted cell.
        data[0].Name = "Mutated 0";
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        Assert.Equal("Mutated 0", r.Find("[aria-rowindex='1'][aria-colindex='1']").Text.Trim());

        // 3. Sorted decimal view: two consecutive incremental batches move rows into exact sorted order.
        r.Click(r.FindAll(".blg-header-sort-button")[1]); // Salary ascending
        Scheduler.Flush();
        for (var batch = 1; batch <= 2; batch++)
        {
            var sortedNext = new List<MutableRow>(data);
            sortedNext[50] = new MutableRow(50, "Lowest " + batch, -10.25 * batch);
            sortedNext[51] = new MutableRow(51, "Second " + batch, -5.75 * batch);
            data = sortedNext;
            await grid.SetRowDataAsync(data);
            Scheduler.Flush();
            Assert.Equal("Lowest " + batch, r.Find("[aria-rowindex='1'][aria-colindex='1']").Text.Trim());
            Assert.Equal("Second " + batch, r.Find("[aria-rowindex='2'][aria-colindex='1']").Text.Trim());
        }

        // Descending decimal sort + incremental batch.
        r.Click(r.FindAll(".blg-header-sort-button")[1]); // Salary descending
        Scheduler.Flush();
        var descNext = new List<MutableRow>(data);
        descNext[60] = new MutableRow(60, "Highest", 9999.99);
        data = descNext;
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        Assert.Equal("Highest", r.Find("[aria-rowindex='1'][aria-colindex='1']").Text.Trim());

        // 4. Advanced decimal filter + incremental rows entering and leaving the filter.
        r.Click(r.FindAll(".blg-header-sort-button")[1]); // Clear sort
        Scheduler.Flush();
        columns[1].AdvancedFilterModel = new AdvancedFilterModel
        {
            Column = "Salary", Type = CellDataType.Number, Operator = FilterOperator.GreaterThanOrEqual, Value = "50.5",
        };
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        var countBefore = grid.GetDiagnostics().TotalItemCount;

        // Move one row above threshold (+1) and one row below threshold (-1), then another above (+1).
        var filtNext = new List<MutableRow>(data);
        var belowIdx = filtNext.FindIndex(x => x.Salary < 50.5);
        var aboveIdx = filtNext.FindIndex(x => x.Salary >= 50.5);
        filtNext[belowIdx] = new MutableRow(filtNext[belowIdx].Id, "Entered", 200.5);
        filtNext[aboveIdx] = new MutableRow(filtNext[aboveIdx].Id, "Left", 1.5);
        data = filtNext;
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        Assert.Equal(countBefore, grid.GetDiagnostics().TotalItemCount);

        var filtNext2 = new List<MutableRow>(data);
        var belowIdx2 = filtNext2.FindIndex(x => x.Salary < 50.5);
        filtNext2[belowIdx2] = new MutableRow(filtNext2[belowIdx2].Id, "Entered 2", 300.5);
        data = filtNext2;
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        Assert.Equal(countBefore + 1, grid.GetDiagnostics().TotalItemCount);

        // Verify the filtered row order matches source order after multiple incremental patches (including index 0 and last index).
        var filtNext3 = new List<MutableRow>(data);
        filtNext3[0] = new MutableRow(0, "FirstEntered", 500.5);
        filtNext3[^1] = new MutableRow(99, "LastLeft", 0.5);
        data = filtNext3;
        await grid.SetRowDataAsync(data);
        Scheduler.Flush();
        Assert.Equal(data.Count(x => x.Salary >= 50.5), grid.GetDiagnostics().TotalItemCount);
        Assert.Equal("FirstEntered", r.Find("[aria-rowindex='1'][aria-colindex='1']").Text.Trim());
    }

    [Fact]
    public void Horizontal_window_maps_scroll_position_and_viewport_width_to_mounted_columns_and_spacers()
    {
        var widths = Enumerable.Repeat(150, 20).ToArray(); // 3,000 px total
        Assert.Equal((0, 20, 0, 0), BlgGrid<Person>.MapHorizontalWindow(0, 0, 0, widths, 2));
        Assert.Equal((0, 20, 0, 0), BlgGrid<Person>.MapHorizontalWindow(0, 3000, 0, widths, 2));
        Assert.Equal((0, 6, 0, 2100), BlgGrid<Person>.MapHorizontalWindow(0, 600, 0, widths, 2));
        Assert.Equal((8, 16, 1200, 600), BlgGrid<Person>.MapHorizontalWindow(1500, 600, 0, widths, 2));
        Assert.Equal((14, 20, 2100, 0), BlgGrid<Person>.MapHorizontalWindow(2400, 600, 0, widths, 2));
        Assert.Equal((14, 20, 2100, 0), BlgGrid<Person>.MapHorizontalWindow(99999, 600, 0, widths, 2));
        // With a 40px leading checkbox column, x=40..190 is col 0.
        Assert.Equal((0, 6, 0, 2100), BlgGrid<Person>.MapHorizontalWindow(0, 600, 40, widths, 2));
    }

    [Fact]
    public void Horizontal_virtualization_mounts_only_visible_columns_keeps_logical_aria_and_recycles_cells()
    {
        var data = Enumerable.Range(1, 30).Select(i => new Person("P" + i, i, "C" + i)).ToList();
        var columns = Enumerable.Range(1, 20).Select(c => new GridColumn<Person>
        {
            ColumnId = c, ColumnOrder = c, DataField = "Col" + c, HeaderName = "Col " + c, Width = 150,
            CellDataFn = p => p.RowData!.Name + "-C" + c, CellDataType = CellDataType.Text,
        }).ToList();
        var grid = Grid(new GridOptions<Person>
        {
            UseVirtualization = true, OverscanCount = 2, RowHeight = 40, Pagination = false, SuppressPaginationPanel = true,
        }, columns: columns, data: data);
        using var r = Render(grid);
        Behavior(r, "window|0|0|4000000|200");
        // Viewport width 600px -> cols 1..6 mounted (4 visible + 2 overscan), 14 offscreen cols replaced by 2100px right track.
        Behavior(r, "scroll|0|600");

        var container = r.Find(".blg-center-cols-container");
        Assert.Equal("20", container.GetAttribute("aria-colcount"));
        var row1Cols = r.FindAll(".blg-center-cols-container [role=gridcell][aria-rowindex='1']")
            .Select(c => c.GetAttribute("aria-colindex")!).ToArray();
        Assert.Equal(["1", "2", "3", "4", "5", "6"], row1Cols);
        Assert.Contains("2100px", container.GetAttribute("style")!);
        Assert.Contains("grid-column-start: 1;", r.Find("[aria-rowindex='1'][aria-colindex='1']").GetAttribute("style")!);
        var rowCount = grid.GetDiagnostics().RenderedItemCount;
        Assert.Equal(rowCount * 6, grid.GetDiagnostics().MountedCellCount);

        // Scrolling inside a column boundary moves --_blg-horizontal-offset without touching cells or header version.
        var versionBefore = grid.Version;
        Behavior(r, "scroll|200|600");
        var updatesAfter200 = grid.GetDiagnostics().CellUpdateCount;
        Assert.Equal(versionBefore, grid.Version);
        Behavior(r, "scroll|250|600");
        Assert.Equal(versionBefore, grid.Version);
        Assert.Equal(updatesAfter200, grid.GetDiagnostics().CellUpdateCount);

        // Jump to middle (scrollLeft = 1500): cols 9..16 mounted with 1200px left spacer and 600px right spacer.
        var recycledCandidate = r.Find("[aria-rowindex='1'][aria-colindex='1']");
        Behavior(r, "scroll|1500|600");
        Assert.Equal("20", container.GetAttribute("aria-colcount"));
        row1Cols = r.FindAll(".blg-center-cols-container [role=gridcell][aria-rowindex='1']")
            .Select(c => c.GetAttribute("aria-colindex")!).ToArray();
        Assert.Equal(["9", "10", "11", "12", "13", "14", "15", "16"], row1Cols);
        Assert.Contains("1200px", container.GetAttribute("style")!);
        Assert.Contains("600px", container.GetAttribute("style")!);
        Assert.Contains("grid-column-start: 2;", r.Find("[aria-rowindex='1'][aria-colindex='9']").GetAttribute("style")!);
        Assert.Equal("P1-C9", r.Find("[aria-rowindex='1'][aria-colindex='9']").Text.Trim());
        Assert.True(recycledCandidate.IsConnected);

        // Jump to far right (scrollLeft = 2400): cols 15..20 mounted, logical last column gets blg-cell-row-end.
        Behavior(r, "scroll|2400|600");
        row1Cols = r.FindAll(".blg-center-cols-container [role=gridcell][aria-rowindex='1']")
            .Select(c => c.GetAttribute("aria-colindex")!).ToArray();
        Assert.Equal(["15", "16", "17", "18", "19", "20"], row1Cols);
        Assert.Contains("blg-cell-row-end", r.Find("[aria-rowindex='1'][aria-colindex='20']").GetAttribute("class")!);
        Assert.Equal("P1-C20", r.Find("[aria-rowindex='1'][aria-colindex='20']").Text.Trim());

        // Widening the viewport beyond total width turns horizontal virtualization off cleanly.
        Behavior(r, "scroll|0|3500");
        Assert.Equal(rowCount * 20, grid.GetDiagnostics().MountedCellCount);
        Assert.DoesNotContain("grid-column-start:", r.Find("[aria-rowindex='1'][aria-colindex='1']").GetAttribute("style")!);
    }

    [Fact]
    public async Task SetRowDataAsync_updates_grouped_rows_incrementally_when_group_keys_stay_and_regroups_when_they_change()
    {
        var data = new List<Person>
        {
            new("Ana", 30, "Acme"),
            new("Luis", 40, "Beta"),
            new("Marta", 25, "Acme"),
            new("Bruno", 35, "Beta"),
        };
        var columns = new List<GridColumn<Person>>
        {
            new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 150, CellDataFn = p => p.RowData!.Name, CellDataType = CellDataType.Text },
            new() { ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataFn = p => p.RowData!.Age, CellDataType = CellDataType.Number },
            new() { ColumnId = 3, ColumnOrder = 3, DataField = "Company", HeaderName = "Company", Width = 150, CellDataFn = p => p.RowData!.Company, CellDataType = CellDataType.Text, RowGroup = true, RowGroupIndex = 0 },
        };
        var grid = Grid(new GridOptions<Person>
        {
            EnableGrouping = true, GroupDefaultExpanded = true, Pagination = false, SuppressPaginationPanel = true, UseVirtualization = true,
        }, columns: columns, data: data);
        using var r = Render(grid);
        var beforeIds = grid.GetDiagnostics().RenderedItemCount;
        var initialGroupNodes = r.FindAll(".blg-center-cols-container [data-blg-row-id]").Select(e => e.GetAttribute("data-blg-row-id")!).Distinct().ToArray();

        // Update non-group field (Age) only: incremental path keeps the exact same row node ids and group structure.
        var updatedSameGroup = new List<Person>(data) { [0] = new("Ana", 99, "Acme") };
        await grid.SetRowDataAsync(updatedSameGroup);
        var afterSameGroupIds = r.FindAll(".blg-center-cols-container [data-blg-row-id]").Select(e => e.GetAttribute("data-blg-row-id")!).Distinct().ToArray();
        Assert.Equal(beforeIds, grid.GetDiagnostics().RenderedItemCount);
        Assert.Equal(initialGroupNodes, afterSameGroupIds);
        Assert.Contains(r.FindAll(".blg-center-cols-container [role=gridcell]"), c => c.Text.Trim() == "99");

        // Change group key (Company: Acme -> Gamma): falls back to full regrouping and creates the new group.
        var movedGroup = new List<Person>(updatedSameGroup) { [0] = new("Ana", 99, "Gamma") };
        await grid.SetRowDataAsync(movedGroup);
        var texts = r.FindAll(".blg-center-cols-container .blg-tree-group-content").Select(e => e.Text.Trim()).ToArray();
        Assert.Contains("Gamma", texts);
        Assert.Contains("Acme", texts);
        Assert.Contains("Beta", texts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Collapsed_group_sums_follow_replacements_and_department_moves(bool keyed)
    {
        var columns = Columns();
        columns[2].RowGroup = true;
        columns[2].RowGroupIndex = 0;
        columns[1].GroupSum = person => person.Age;
        var rows = People.ToList();
        var grid = Grid(new GridOptions<Person> { EnableGrouping = true, GroupDefaultExpanded = false,
            RowKeySelector = p => p.Name, Pagination = false }, columns, rows);
        using var r = Render(grid);
        string[] Sums() => r.FindAll(".blg-center-cols-container [aria-colindex='2']").Select(c => c.Text.Trim()).ToArray();
        Assert.Equal(["75", "28", "28"], Sums());
        var untouched = r.Find("[aria-colindex='2'][aria-rowindex='3']");
        var writes = grid.GetDiagnostics().CellUpdateCount;
        var changed = new[] { rows[2] with { Age = 43 }, rows[0] with { Age = 39 } };
        if (keyed) await grid.UpdateRowsByKeyAsync(changed);
        else
        {
            rows[2] = changed[0];
            rows[0] = changed[1];
            await grid.SetRowDataAsync(rows);
        }
        Assert.Equal(["82", "28", "28"], Sums());
        Assert.Equal(1, grid.GetDiagnostics().CellUpdateCount - writes);
        Assert.True(untouched.IsConnected);
        await grid.UpdateRowsByKeyAsync([changed[0] with { Company = "Globex" }]);
        Assert.Equal(["39", "71", "28"], Sums());
        await Assert.ThrowsAsync<ArgumentException>(() => grid.UpdateRowsByKeyAsync([changed[1] with { Age = 0 }, new("unknown", 1, "Acme")]));
        await Assert.ThrowsAsync<ArgumentException>(() => grid.UpdateRowsByKeyAsync([changed[1] with { Age = 1 }, changed[1]]));
        Assert.Equal(39, rows[0].Age);
        Assert.Equal(["39", "71", "28"], Sums());
    }

    [Fact]
    public async Task Expanded_nested_groups_sum_nullable_values_at_each_level_after_a_column_refresh()
    {
        var columns = Columns();
        columns[2].RowGroup = true;
        columns[2].RowGroupIndex = 0;
        columns[0].RowGroup = true;
        columns[0].RowGroupIndex = 1;
        columns[1].GroupSum = p => p.Age > 30 ? p.Age / 2m : null;
        var grid = Grid(new GridOptions<Person> { EnableGrouping = true, GroupDefaultExpanded = true,
            RowKeySelector = p => p.Name, Pagination = false }, columns, People.ToList());
        using var r = Render(grid);
        string[] Values() => r.FindAll(".blg-center-cols-container [aria-colindex='2']").Select(c => c.Text.Trim()).ToArray();
        string[] expected = ["37.5", "17", "34", "20.5", "41", "0", "0", "28", "0", "0", "28"];
        Assert.Equal(expected, Values());
        await grid.RefreshColumnsAsync();
        Assert.Equal(expected, Values());
        await grid.UpdateRowsByKeyAsync([new("Ana", 28, "Acme")]);
        Assert.Equal(["20.5", "0", "28", "20.5", "41", "0", "0", "28", "0", "0", "28"], Values());
    }

    [Fact]
    public void Simple_filter_matches_integers_and_decimals()
    {
        var data = new List<Person>
        {
            new("Ana", 30, "Acme"),
            new("Luis", 42, "Beta"),
            new("Marta", 25, "Acme"),
        };
        var columns = new List<GridColumn<Person>>
        {
            new() { ColumnId = 1, ColumnOrder = 1, DataField = "Age", HeaderName = "Age", Width = 100, CellDataFn = p => p.RowData!.Age, CellDataType = CellDataType.Number, EnableSimpleFilter = true },
            new() { ColumnId = 2, ColumnOrder = 2, DataField = "Salary", HeaderName = "Salary", Width = 120, CellDataFn = p => p.RowData!.Age * 1000.25, CellDataType = CellDataType.Number, IsDecimalCellDataType = true, EnableSimpleFilter = true },
            new() { ColumnId = 3, ColumnOrder = 3, DataField = "Rating", HeaderName = "Rating", Width = 120, CellDataFn = p => (decimal)p.RowData!.Age / 10m, CellDataType = CellDataType.Number, IsDecimalCellDataType = true, EnableSimpleFilter = true },
        };
        var tree = new TreeRowNode<Person>
        {
            Data = new RowNode<Person> { IsGroup = true, Show = true },
            Children = data.Select((p, i) => new TreeRowNode<Person> { Data = new RowNode<Person> { RowNodeId = i + 1, RowData = p, Show = true } }).ToList(),
        };
        var filtering = new Dnet.NetWasm.Components.Grid.Infrastructure.Services.Filtering<Person>();
        var cellParams = new CellParams<Person>();

        filtering.FilterBy(tree, [new FilterModel { DataDield = "Age", Filter = "42", Type = CellDataType.Number }], columns, cellParams);
        Assert.Equal(["Luis"], tree.Children.Where(n => n.Data!.Show).Select(n => n.Data!.RowData!.Name).ToArray());

        filtering.FilterBy(tree, [new FilterModel { DataDield = "Salary", Filter = 30007.5.ToString(), Type = CellDataType.Number }], columns, cellParams);
        Assert.Equal(["Ana"], tree.Children.Where(n => n.Data!.Show).Select(n => n.Data!.RowData!.Name).ToArray());

        filtering.FilterBy(tree, [new FilterModel { DataDield = "Rating", Filter = 2.5m.ToString(), Type = CellDataType.Number }], columns, cellParams);
        Assert.Equal(["Marta"], tree.Children.Where(n => n.Data!.Show).Select(n => n.Data!.RowData!.Name).ToArray());
    }
}
