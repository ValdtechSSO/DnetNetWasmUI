using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// BlgGrid's additions to Dnet.Blazor's grid (ADR-0020): column aggregates in the totals row and in group rows, and row detail
/// panels.
/// </summary>
public class GridTotalsAndDetailTests
{
    private sealed record Person(string Name, int Age, string Company, DateTime Joined);

    private static readonly Person[] People =
    [
        new("Ana", 34, "Acme", new DateTime(2020, 3, 1)),
        new("Luis", 28, "Globex", new DateTime(2018, 7, 15)),
        new("Marta", 41, "Acme", new DateTime(2022, 1, 10)),
        new("Bruno", 28, "Initech", new DateTime(2019, 11, 30)),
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
            CellDataFn = c => c.RowData!.Name, Sortable = true, EnableSimpleFilter = true,
        },
        new()
        {
            ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataType = CellDataType.Number,
            CellDataFn = c => c.RowData!.Age, AlingContent = AlingContent.End,
        },
        new()
        {
            ColumnId = 3, ColumnOrder = 3, DataField = "Company", HeaderName = "Company", Width = 150, CellDataType = CellDataType.Text,
            CellDataFn = c => c.RowData!.Company, ShowGroupingButtons = true,
        },
        new()
        {
            ColumnId = 4, ColumnOrder = 4, DataField = "Joined", HeaderName = "Joined", Width = 150, CellDataType = CellDataType.Date,
            CellDataFn = c => c.RowData!.Joined,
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

    private static string[] Totals(TestRenderer r) => r.FindAll(".blg-totals .blg-totals-cell").Select(c => c.Text.Trim()).ToArray();

    private static void Behavior(TestRenderer r, string message)
    {
        r.Dispatch(r.Find("dnet-blgrid-behaviors"), new DomEvent("change", value: message));
        Scheduler.Flush();
    }

    // Totals row.

    [Fact]
    public void Without_aggregates_the_grid_has_no_totals_row_and_keeps_its_viewport()
    {
        using var r = Render(Grid());
        Assert.Empty(r.FindAll(".blg-totals"));
        Assert.Equal("height: calc(100% - 55px);", r.Find(".blg-viewport").GetAttribute("style"));
    }

    [Fact]
    public void The_totals_row_shows_each_columns_aggregate_under_its_column()
    {
        var columns = Columns();
        columns[0].Aggregate = GridAggregate.Count;
        columns[1].Aggregate = GridAggregate.Sum;
        columns[1].AggregateLabel = "Σ";
        columns[3].Aggregate = GridAggregate.Max;
        using var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, TotalsLabel = "Totals" }, columns));

        var totals = r.Find(".blg-totals");
        Assert.Equal("blg-header blg-totals", totals.GetAttribute("class"));
        Assert.Equal("group", totals.GetAttribute("role"));
        Assert.Equal("Totals", totals.GetAttribute("aria-label"));
        Assert.StartsWith("height: 57px; border-top: 1px solid ", totals.GetAttribute("style"));
        // The rows' viewport gives up the totals row's height (56) and its border.
        Assert.Equal("height: calc(100% - 112px);", r.Find(".blg-viewport").GetAttribute("style"));
        // The centre zone has the header's columns in one row.
        var zone = r.Find(".blg-totals-container");
        Assert.Equal("blg-header-container blg-totals-container", zone.GetAttribute("class"));
        Assert.Equal("display: grid; grid-template-rows:56px; grid-template-columns: minmax(200px, 1fr) minmax(100px, 1fr) minmax(150px, 1fr) minmax(150px, 1fr)",
            zone.GetAttribute("style"));

        Assert.Equal(["4", "Σ131", "Totals", "2022-01-10"], Totals(r));
        var cells = r.FindAll(".blg-totals .blg-totals-cell");
        Assert.Equal("justify-content: flex-end;", cells[1].GetAttribute("style"));
        Assert.Equal("Σ 131", cells[1].GetAttribute("title"));
        Assert.Equal("Σ", cells[1].Find(".blg-aggregate-label").Text);
        Assert.Equal("131", cells[1].Find(".blg-aggregate-value").Text);
        Assert.Equal("blg-header-cell blg-totals-cell blg-totals-label", cells[2].GetAttribute("class"));
    }

    [Fact]
    public void Built_in_aggregates_skip_empty_values_and_average_shows_two_decimals()
    {
        var columns = Columns();
        columns[1].CellDataFn = c => c.RowData!.Age == 28 ? null! : c.RowData.Age;
        string[] Value(GridAggregate aggregate)
        {
            columns[1].Aggregate = aggregate;
            using var r = Render(Grid(columns: columns.Select(c => new GridColumn<Person>(c) { CellDataFn = c.CellDataFn, CellDataType = c.CellDataType }).ToList()));
            return [Totals(r)[1]];
        }

        Assert.Equal(["75"], Value(GridAggregate.Sum));
        Assert.Equal([37.5m.ToString()], Value(GridAggregate.Average));
        Assert.Equal(["34"], Value(GridAggregate.Min));
        Assert.Equal(["41"], Value(GridAggregate.Max));
        Assert.Equal(["2"], Value(GridAggregate.Count));
    }

    [Fact]
    public void A_typed_column_s_aggregates_are_those_of_the_same_values_read_through_CellDataFn()
    {
        // ADR-0031: the totals read IntegerDataFn and DateDataFn instead of an object per row.
        var reads = 0;
        foreach (var aggregate in new[] { GridAggregate.Sum, GridAggregate.Average, GridAggregate.Min, GridAggregate.Max, GridAggregate.Count })
        {
            string[] TotalsOf(bool typed)
            {
                var columns = Columns();
                columns[1].Aggregate = aggregate;
                columns[3].Aggregate = aggregate;
                if (typed)
                {
                    columns[1].IntegerDataFn = p => { reads++; return p.Age; };
                    columns[3].DateDataFn = p => { reads++; return p.Joined; };
                }

                using var r = Render(Grid(columns: columns));
                return Totals(r);
            }

            var before = reads;
            var expected = TotalsOf(typed: false);
            Assert.Equal(before, reads);
            Assert.Equal(expected, TotalsOf(typed: true));
            Assert.True(reads > before);
            Assert.NotEqual("", expected[1]);
        }
    }

    [Fact]
    public void Custom_aggregates_formats_and_templates_receive_the_rows()
    {
        var columns = Columns();
        columns[0].AggregateFn = rows => string.Join("+", rows.Select(p => p.Name[0]));
        columns[1].Aggregate = GridAggregate.Average;
        columns[1].AggregateFormatFn = (value, rows) => $"{value:0.0} of {rows.Count}";
        columns[2].Aggregate = GridAggregate.Count;
        columns[2].SummaryCellTemplateFn = p => Strong(Class("mine"), p.Text + (p.IsGroup ? " in group" : " in all") + " / " + p.Rows.Count);
        using var r = Render(Grid(columns: columns));
        Assert.Equal(["A+L+M+B", $"{32.8m:0.0} of 4", "4 in all / 4", ""], Totals(r));
        Assert.Equal("4 in all / 4", r.Find(".blg-totals strong.mine").Text);
    }

    [Fact]
    public async Task Totals_count_every_filtered_row_on_any_page()
    {
        var columns = Columns();
        columns[1].Aggregate = GridAggregate.Sum;
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, SuppressFilterRow = false, PaginationPageSize = 3 }, columns);
        using var r = Render(grid);
        // Every filtered row counts, whatever the page.
        Assert.Equal(["Ana", "Luis", "Marta"], Names(r));
        Assert.Equal("131", Totals(r)[1]);

        r.Input(r.Find(".blg-filter-cell .blg-filter-field input"), "ar");
        for (var i = 0; i < 100 && Names(r).Length != 1; i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }

        Assert.Equal(["Marta"], Names(r));
        Assert.Equal("41", Totals(r)[1]);
    }

    [Fact]
    public void The_page_scope_totals_the_rows_of_the_current_page()
    {
        var columns = Columns();
        columns[1].Aggregate = GridAggregate.Sum;
        var paged = Grid(new GridOptions<Person> { UseVirtualization = false, PaginationPageSize = 3, TotalsScope = GridTotalsScope.Page }, columns);
        using var p = Render(paged);
        Assert.Equal("103", Totals(p)[1]);
        p.Click(p.FindAll(".dnet-paginator button")[2]);
        Scheduler.Flush();
        Assert.Equal(["Bruno"], Names(p));
        Assert.Equal("28", Totals(p)[1]);
    }

    [Fact]
    public async Task Totals_follow_new_data_and_the_apps_totals_replace_the_aggregates()
    {
        var columns = Columns();
        columns[1].Aggregate = GridAggregate.Sum;
        var given = new Signal<IReadOnlyDictionary<string, object?>?>(null);
        var grid = Grid(columns: columns);
        grid.Totals = new(() => given.Value);
        using var r = Render(grid);
        Assert.Equal("131", Totals(r)[1]);

        await grid.SetRowDataAsync([People[0], People[1]]);
        Scheduler.Flush();
        Assert.Equal("62", Totals(r)[1]);

        given.Value = new Dictionary<string, object?> { ["Age"] = 9000.5, ["Company"] = "all" };
        Scheduler.Flush();
        Assert.Equal(["", 9000.5m.ToString(), "all", ""], Totals(r));
    }

    [Fact]
    public void The_totals_row_has_a_cell_for_every_track_of_each_zone_and_moves_with_the_columns()
    {
        var columns = Columns();
        columns[0].Pinned = Pinned.Left;
        columns[3].Pinned = Pinned.Right;
        columns[1].Aggregate = GridAggregate.Sum;
        columns[2].RowGroup = true;
        columns[2].RowGroupIndex = 0;
        using var r = Render(Grid(new GridOptions<Person>
        {
            UseVirtualization = false, CheckboxSelectionColumn = true, EnableGrouping = true, ShowTotalsRow = true,
        }, columns));
        // The totals zones take the header's classes: each selector finds the header's cells and as many totals cells.
        // Name on the left; the checkbox, the grouping column, age and company in the centre.
        Assert.Single(r.FindAll(".blg-totals-left .blg-totals-cell"));
        Assert.Equal(2, r.FindAll(".blg-pinned-left-header .blg-header-cell").Count);
        Assert.Equal(4, r.FindAll(".blg-totals-container .blg-totals-cell").Count);
        Assert.Equal(8, r.FindAll(".blg-header-container .blg-header-cell").Count);
        Assert.Single(r.FindAll(".blg-totals-right .blg-totals-cell"));
        Assert.Equal(r.FindAll(".blg-pinned-left-header")[0].GetAttribute("style")!.Replace("grid-template-rows:40px", "grid-template-rows:56px"),
            r.Find(".blg-totals-left").GetAttribute("style"));
        Assert.Equal(r.FindAll(".blg-header-container")[0].GetAttribute("style")!.Replace("grid-template-rows:40px", "grid-template-rows:56px"),
            r.Find(".blg-totals-container").GetAttribute("style"));

        Behavior(r, "scroll-js|120|300");
        Assert.EndsWith("; transform: translateX(-120px)", r.Find(".blg-totals-container").GetAttribute("style"));
        Behavior(r, "scroll-js|0|300");
        Assert.DoesNotContain("transform", r.Find(".blg-totals-container").GetAttribute("style"));
    }

    // Group aggregates.

    [Fact]
    public void Group_rows_show_the_aggregates_of_their_filtered_rows_and_GroupSum_keeps_its_own_cell()
    {
        var columns = Columns();
        columns[2].RowGroup = true;
        columns[2].RowGroupIndex = 0;
        columns[0].Aggregate = GridAggregate.Count;
        columns[0].AggregateLabel = "n";
        columns[1].Aggregate = GridAggregate.Average;
        columns[1].GroupSum = p => p.Age;
        columns[3].Aggregate = GridAggregate.Min;
        using var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, EnableGrouping = true, GroupDefaultExpanded = false }, columns));
        string[] Column(int index) => r.FindAll($".blg-center-cols-container [role=gridcell][aria-colindex='{index}']").Select(c => c.Text.Trim()).ToArray();
        Assert.Equal(["n 2", "n 1", "n 1"], Column(1));
        // GroupSum's incremental sum wins over the column's aggregate in group rows; the totals row shows the aggregate.
        Assert.Equal(["75", "28", "28"], Column(2));
        Assert.Equal(["2020-03-01", "2018-07-15", "2019-11-30"], Column(4));
        Assert.Equal(["n4", 32.75m.ToString(), "", "2018-07-15"], Totals(r).Skip(1).ToArray());
    }

    [Fact]
    public void Group_aggregates_can_be_turned_off_and_use_the_summary_template()
    {
        var columns = Columns();
        columns[2].RowGroup = true;
        columns[2].RowGroupIndex = 0;
        columns[1].Aggregate = GridAggregate.Sum;
        columns[1].SummaryCellTemplateFn = p => Em(Class("sum"), (p.IsGroup ? "g:" : "t:") + p.Text);
        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, EnableGrouping = true, GroupDefaultExpanded = false }, columns)))
        {
            Assert.Equal(["g:75", "g:28", "g:28", "t:131"], r.FindAll("em.sum").Select(e => e.Text).ToArray());
        }

        using var off = Render(Grid(new GridOptions<Person>
        {
            UseVirtualization = false, EnableGrouping = true, GroupDefaultExpanded = false, ShowGroupAggregates = false,
        }, columns));
        Assert.Equal(["t:131"], off.FindAll("em.sum").Select(e => e.Text).ToArray());
        // Without summaries a group is one cell across the zone, as in Dnet.Blazor.
        Assert.Empty(off.FindAll(".blg-center-cols-container [role=gridcell]"));
    }

    // Row detail.

    private static GridOptions<Person> DetailOptions(Action<GridOptions<Person>>? configure = null)
    {
        var options = new GridOptions<Person>
        {
            UseVirtualization = false,
            DetailTemplate = new Slot<RowNode<Person>>(row => Div(Class("who"), "Detail of " + row.RowData!.Name)),
        };
        configure?.Invoke(options);
        return options;
    }

    private static string[] Details(TestRenderer r) => r.FindAll(".blg-row-detail .who").Select(e => e.Text).ToArray();

    [Fact]
    public void Without_a_detail_template_rows_have_no_button_and_the_markup_is_unchanged()
    {
        using var r = Render(Grid());
        Assert.Empty(r.FindAll(".blg-row-detail-toggle"));
        Assert.Empty(r.FindAll(".blg-row-detail"));
        Assert.Equal("blg-cell blg-cell-value blg-cell-row-start", r.Find("#Row0Cell1").GetAttribute("class"));
        Assert.Null(r.Find("#Row0Cell1").GetAttribute("aria-controls"));
    }

    [Fact]
    public void The_first_cell_of_a_row_expands_and_collapses_its_detail_panel()
    {
        var toggled = new List<string>();
        var clicked = new List<string>();
        var grid = Grid(DetailOptions());
        grid.OnRowDetailToggled = e => toggled.Add(e.RowNode.RowData!.Name + (e.Expanded ? " expanded" : " collapsed"));
        grid.OnRowClicked = row => clicked.Add(row.RowData!.Name);
        using var r = Render(grid);

        var buttons = r.FindAll(".blg-center-cols-container .blg-row-detail-toggle");
        Assert.Equal(4, buttons.Count);
        Assert.Equal("blg-icon-wrapper blg-tree-toggle blg-row-detail-toggle", buttons[1].GetAttribute("class"));
        Assert.Equal("Mostrar más", buttons[1].GetAttribute("aria-label"));
        Assert.Equal("false", buttons[1].GetAttribute("aria-expanded"));
        Assert.Null(buttons[1].GetAttribute("aria-controls"));
        Assert.Equal("blg-icon blg-icon-tree-closed", buttons[1].Find("span").GetAttribute("class"));
        // The button is in the row's first cell only.
        Assert.Empty(r.FindAll("#Row1Cell2 .blg-row-detail-toggle"));

        r.Click(buttons[1]);
        Scheduler.Flush();
        Assert.Equal(["Luis expanded"], toggled);
        // The button's click is not a click on its row.
        Assert.Empty(clicked);
        Assert.Equal(["Detail of Luis"], Details(r));
        var panel = r.Find(".blg-row-detail");
        var button = r.FindAll(".blg-center-cols-container .blg-row-detail-toggle")[1];
        Assert.Equal("true", button.GetAttribute("aria-expanded"));
        Assert.Equal("Mostrar menos", button.GetAttribute("aria-label"));
        Assert.Equal(panel.GetAttribute("id"), button.GetAttribute("aria-controls"));
        Assert.Equal("blg-icon blg-icon-tree-open", button.Find("span").GetAttribute("class"));
        // 140 px take three rows of 56: the panel lies over them, under the second row.
        Assert.StartsWith("position: absolute; left: 0; right: 0; top: 112px; height: calc(168px - var(--_row-gap, 0px)); margin-block: calc(var(--_row-gap, 0px) / 2); z-index: 102;", panel.GetAttribute("style"));
        var space = r.FindAll(".blg-center-cols-container .blg-row-detail-space");
        Assert.Equal(3, space.Count);
        Assert.Equal("height: 56px; grid-column: 1/-1", space[0].GetAttribute("style"));
        Assert.Equal(["3", "4", "5"], space.Select(c => c.GetAttribute("data-blg-row-index") ?? "").ToArray());
        Assert.Null(space[0].GetAttribute("role"));
        // The data rows keep their order; the ones after the panel move down.
        Assert.Equal(["Ana", "Luis", "Marta", "Bruno"], Names(r));
        Assert.Equal("6", r.Find("#Row2Cell1").GetAttribute("aria-rowindex"));

        // Enter on the button is the button's: it does not click the cell under it.
        r.Dispatch(button, new DomEvent("keydown", key: "Enter"));
        Scheduler.Flush();
        Assert.Empty(clicked);

        r.Click(button);
        Scheduler.Flush();
        Assert.Equal(["Luis expanded", "Luis collapsed"], toggled);
        Assert.Empty(r.FindAll(".blg-row-detail"));
        Assert.Empty(r.FindAll(".blg-row-detail-space"));
        Assert.Equal("3", r.Find("#Row2Cell1").GetAttribute("aria-rowindex"));
    }

    [Fact]
    public async Task The_app_expands_rows_and_some_rows_cannot_be_expanded()
    {
        var grid = Grid(DetailOptions(o =>
        {
            o.CanExpandRow = p => p.Name != "Luis";
            o.DetailRowHeightFn = p => p.Name == "Ana" ? 40 : 100;
        }));
        using var r = Render(grid);
        var rows = grid.GetSelectedNodes(visibleOnly: false);
        Assert.Empty(rows);
        var nodes = new List<RowNode<Person>>();
        grid.OnRowClicked = nodes.Add;
        // The button of a row that cannot be expanded keeps its place and is hidden.
        Assert.Contains("visibility: hidden;", r.FindAll(".blg-row-detail-toggle")[1].GetAttribute("style"));
        Assert.Null(r.FindAll(".blg-row-detail-toggle")[1].GetAttribute("aria-expanded"));

        r.Click(r.Find("#Row0Cell2"));
        r.Click(r.Find("#Row1Cell2"));
        r.Click(r.Find("#Row2Cell2"));
        Scheduler.Flush();
        var (ana, luis, marta) = (nodes[0], nodes[1], nodes[2]);
        Assert.True(grid.CanExpandRowDetail(ana));
        Assert.False(grid.CanExpandRowDetail(luis));

        await grid.ExpandRowDetailAsync(luis);
        await grid.ExpandRowDetailAsync(marta);
        await grid.ExpandRowDetailAsync(ana);
        Scheduler.Flush();
        Assert.False(grid.IsRowDetailExpanded(luis));
        Assert.True(grid.IsRowDetailExpanded(ana));
        Assert.Equal(["Detail of Ana", "Detail of Marta"], Details(r));
        // Ana's panel takes one row, Marta's two.
        var panels = r.FindAll(".blg-row-detail");
        Assert.Contains("top: 56px; height: calc(56px - var(--_row-gap, 0px));", panels[0].GetAttribute("style"));
        Assert.Contains("top: 224px; height: calc(112px - var(--_row-gap, 0px));", panels[1].GetAttribute("style"));

        await grid.ToggleRowDetailAsync(ana);
        Scheduler.Flush();
        Assert.Equal(["Detail of Marta"], Details(r));
        Assert.Contains("top: 168px;", r.Find(".blg-row-detail").GetAttribute("style"));
        await grid.CollapseAllRowDetailsAsync();
        Scheduler.Flush();
        Assert.Empty(Details(r));
    }

    [Fact]
    public void Expanding_one_row_collapses_the_others_when_asked_and_the_button_can_be_hidden()
    {
        using (var r = Render(Grid(DetailOptions(o => o.DetailExpandSingle = true))))
        {
            r.Click(r.FindAll(".blg-row-detail-toggle")[0]);
            Scheduler.Flush();
            r.Click(r.FindAll(".blg-row-detail-toggle")[2]);
            Scheduler.Flush();
            Assert.Equal(["Detail of Marta"], Details(r));
        }

        using var hidden = Render(Grid(DetailOptions(o => o.SuppressDetailToggle = true)));
        Assert.Empty(hidden.FindAll(".blg-row-detail-toggle"));
    }

    [Fact]
    public async Task Panels_stay_expanded_by_stable_key_when_the_data_is_replaced()
    {
        var grid = Grid(DetailOptions(o => o.RowKeySelector = p => p.Name), data: People.ToList());
        using var r = Render(grid);
        r.Click(r.FindAll(".blg-row-detail-toggle")[2]);
        Scheduler.Flush();
        Assert.Equal(["Detail of Marta"], Details(r));

        // New objects with the same keys, in another order: Marta is first and still expanded, with her new data.
        await grid.SetRowDataAsync([People[2] with { Age = 50 }, People[0] with { Age = 1 }]);
        Scheduler.Flush();
        Assert.Equal(["Marta", "Ana"], Names(r));
        Assert.Equal(["Detail of Marta"], Details(r));
        Assert.Contains("top: 56px;", r.Find(".blg-row-detail").GetAttribute("style"));

        // A row that leaves the data is forgotten.
        await grid.SetRowDataAsync([People[0]]);
        await grid.SetRowDataAsync(People.ToList());
        Scheduler.Flush();
        Assert.Empty(Details(r));
    }

    [Fact]
    public async Task Without_keys_the_same_objects_stay_expanded_and_new_ones_do_not()
    {
        var data = People.ToList();
        var grid = Grid(DetailOptions(), data: data);
        using var r = Render(grid);
        r.Click(r.FindAll(".blg-row-detail-toggle")[0]);
        Scheduler.Flush();
        await grid.SetRowDataAsync(data.AsEnumerable().Reverse().ToList());
        Scheduler.Flush();
        Assert.Equal(["Detail of Ana"], Details(r));
        Assert.Contains("top: 224px;", r.Find(".blg-row-detail").GetAttribute("style"));

        await grid.SetRowDataAsync(data.Select(p => p with { }).ToList());
        Scheduler.Flush();
        Assert.Empty(Details(r));
    }

    [Fact]
    public void A_page_keeps_its_rows_and_adds_the_space_of_its_panels()
    {
        var selections = new List<int>();
        var columns = Columns();
        columns[1].Aggregate = GridAggregate.Sum;
        var grid = Grid(DetailOptions(o =>
        {
            o.PaginationPageSize = 3;
            o.TotalsScope = GridTotalsScope.Page;
            o.CheckboxSelectionColumn = true;
            o.RowSelectionType = RowSelectionType.Multiple;
        }), columns);
        grid.OnSelectionChanged = rows => selections.Add(rows.Count);
        using var r = Render(grid);
        Assert.StartsWith("display: grid; grid-template-rows:repeat(3,56px);", r.Find(".blg-center-cols-container").GetAttribute("style"));
        r.Click(r.FindAll(".blg-row-detail-toggle")[1]);
        Scheduler.Flush();
        // Three data rows and three rows of space; the paginator and the page's totals count data rows only.
        Assert.Equal(["Ana", "Luis", "Marta"], Names(r));
        Assert.StartsWith("display: grid; grid-template-rows:repeat(6,56px);", r.Find(".blg-center-cols-container").GetAttribute("style"));
        Assert.Contains("1 - 3", r.Find(".dnet-paginator").Text);
        Assert.Equal("103", Totals(r)[2]);

        r.Click(r.FindAll(".dnet-paginator button")[2]);
        Scheduler.Flush();
        Assert.Equal(["Bruno"], Names(r));
        Assert.Empty(Details(r));
        r.Click(r.FindAll(".dnet-paginator button")[1]);
        Scheduler.Flush();
        Assert.Equal(["Detail of Luis"], Details(r));

        // Select-all selects the data rows, not the rows of space.
        r.Click(r.Find(".blg-header-container input[type=checkbox]"));
        Scheduler.Flush();
        Assert.Equal(4, selections[^1]);
        Assert.Equal(["Detail of Luis"], Details(r));
    }

    [Fact]
    public void The_button_is_in_the_first_zone_and_rows_inside_groups_expand()
    {
        var columns = Columns();
        columns[0].Pinned = Pinned.Left;
        columns[2].RowGroup = true;
        columns[2].RowGroupIndex = 0;
        using var r = Render(Grid(DetailOptions(o => o.EnableGrouping = true), columns));
        Assert.Equal(4, r.FindAll(".blg-pinned-left-cols-container .blg-row-detail-toggle").Count);
        Assert.Empty(r.FindAll(".blg-center-cols-container .blg-row-detail-toggle"));
        // Acme (Ana, Marta), Globex (Luis), Initech (Bruno): Marta is the third row.
        r.Click(r.FindAll(".blg-row-detail-toggle")[1]);
        Scheduler.Flush();
        Assert.Equal(["Detail of Marta"], Details(r));
        Assert.Contains("top: 168px; height: calc(168px - var(--_row-gap, 0px));", r.Find(".blg-row-detail").GetAttribute("style"));
        // Each zone holds the panel's space.
        Assert.Equal(3, r.FindAll(".blg-pinned-left-cols-container .blg-row-detail-space").Count);
        Assert.Equal(3, r.FindAll(".blg-center-cols-container .blg-row-detail-space").Count);

        // Collapsing the group takes the row and its panel away.
        r.Click(r.FindAll(".blg-center-cols-container .blg-tree-toggle")[0]);
        Scheduler.Flush();
        Assert.Empty(Details(r));
    }

    [Fact]
    public async Task A_virtualized_grid_counts_the_space_of_its_panels_and_places_them_in_the_window()
    {
        var data = Enumerable.Range(0, 200).Select(i => new Person("P" + i, i, "C" + (i % 3), new DateTime(2020, 1, 1).AddDays(i))).ToList();
        var grid = Grid(DetailOptions(o =>
        {
            o.UseVirtualization = true;
            o.Pagination = false;
            o.RowHeight = 40;
            o.DetailRowHeight = 100;
        }), data: data);
        var nodes = new List<RowNode<Person>>();
        grid.OnRowClicked = nodes.Add;
        using var r = Render(grid);
        Scheduler.Flush();
        Assert.StartsWith("200|40|", r.Find("dnet-blgrid-behaviors").GetAttribute("data-geometry"));
        r.Click(r.FindAll(".blg-center-cols-container [role=gridcell][aria-colindex='2']")[2]);
        Scheduler.Flush();
        await grid.ExpandRowDetailAsync(nodes[0]);
        Scheduler.Flush();
        // 100 px take three rows of 40.
        Assert.StartsWith("203|40|", r.Find("dnet-blgrid-behaviors").GetAttribute("data-geometry"));
        Assert.Equal(["Detail of P2"], Details(r));
        Assert.Contains("top: 120px; height: calc(120px - var(--_row-gap, 0px));", r.Find(".blg-row-detail").GetAttribute("style"));

        // The window starts at the fifth row (19 rows scrolled, less the overscan of 15): the panel's first row is above it.
        Behavior(r, "window|760|0|4000000|400");
        Assert.Equal(4, grid.GetDiagnostics().ItemsBefore);
        Assert.Contains("top: -40px; height: calc(120px - var(--_row-gap, 0px));", r.Find(".blg-row-detail").GetAttribute("style"));
        Assert.Equal(2, r.FindAll(".blg-center-cols-container .blg-row-detail-space").Count);

        // Scrolled past the panel, it is not mounted; back at the top, it is again.
        Behavior(r, "window|4000|0|4000000|400");
        Assert.Empty(r.FindAll(".blg-row-detail"));
        Behavior(r, "window|0|0|4000000|400");
        Assert.Equal(["Detail of P2"], Details(r));
        Assert.Contains("top: 120px; height: calc(120px - var(--_row-gap, 0px));", r.Find(".blg-row-detail").GetAttribute("style"));
    }
}
