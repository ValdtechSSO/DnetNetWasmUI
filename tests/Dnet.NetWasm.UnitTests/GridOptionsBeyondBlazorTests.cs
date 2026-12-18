using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// Options Dnet.Blazor declares and does not use, and a group checkbox's indeterminate state (ADR-0022): localized booleans,
/// the default column width, rows without a value sorted last, the filter fields' pause, and partly selected groups.
/// </summary>
public class GridOptionsBeyondBlazorTests
{
    private sealed record Person(string Name, int? Age, bool Active, string Team);

    private static readonly Person[] People =
    [
        new("Ana", 34, true, "Red"), new("Luis", null, false, "Red"), new("Marta", 28, true, "Blue"),
        new("Bruno", null, false, "Blue"), new("Eva", 52, true, "Blue"),
    ];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns() =>
    [
        new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 200, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Name, Sortable = true },
        new() { ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Age!, Sortable = true },
        new() { ColumnId = 3, ColumnOrder = 3, DataField = "Active", HeaderName = "Active", Width = 120, CellDataType = CellDataType.Boolean, CellDataFn = c => c.RowData!.Active, EnableSimpleFilter = true },
    ];

    private static BlgGrid<Person> Grid(GridOptions<Person> options, List<GridColumn<Person>>? columns = null) => new()
    {
        GridData = new(People),
        GridColumns = new(columns ?? Columns()),
        GridOptions = new(options),
    };

    private static TestRenderer Render<T>(BlgGrid<T> grid) => TestRenderer.Render(new Host(() => grid.Render()), new Services().AddDnet());

    private static string[] Column(TestRenderer r, int index) =>
        r.FindAll($".blg-center-cols-container [role=gridcell][aria-colindex='{index}']").Select(c => c.Text.Trim()).ToArray();

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }
    }

    // Booleans.

    [Fact]
    public void Booleans_show_True_and_False_as_in_Dnet_Blazor_unless_the_grid_localizes_them()
    {
        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false })))
        {
            Assert.Equal(["True", "False", "True", "False", "True"], Column(r, 3));
        }

        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, LocalizeBooleans = true })))
        {
            Assert.Equal(["Verdadero", "Falso", "Verdadero", "Falso", "Verdadero"], Column(r, 3));
            Assert.Equal("Verdadero", r.Find(".blg-center-cols-container [role=gridcell][aria-colindex='3']").GetAttribute("title"));
        }
    }

    [Fact]
    public async Task A_localized_boolean_columns_filter_takes_the_words_the_cells_show()
    {
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, SuppressFilterRow = false, LocalizeBooleans = true, FilterDebounceMilliseconds = 0 });
        using var r = Render(grid);
        var input = r.Find(".blg-filter-cell .blg-filter-field input");
        Assert.Equal("Filtrar Active", input.GetAttribute("aria-label"));

        r.Input(input, "verd");
        await Until(() => Column(r, 1).Length == 3);
        Assert.Equal(["Ana", "Marta", "Eva"], Column(r, 1));

        r.Input(input, "FAL");
        await Until(() => Column(r, 1).Length == 2);
        Assert.Equal(["Luis", "Bruno"], Column(r, 1));

        // A text in both words filters nothing; the values' own text still works.
        r.Input(input, "a");
        await Until(() => Column(r, 1).Length == 5);
        Assert.Equal(5, Column(r, 1).Length);
        r.Input(input, "true");
        await Until(() => Column(r, 1).Length == 3);
        Assert.Equal(["Ana", "Marta", "Eva"], Column(r, 1));
    }

    // The filter fields' pause.

    [Fact]
    public async Task The_filter_fields_wait_the_options_pause_before_filtering()
    {
        var columns = Columns();
        columns[0].EnableSimpleFilter = true;
        columns[2].EnableSimpleFilter = false;
        var slow = Grid(new GridOptions<Person> { UseVirtualization = false, SuppressFilterRow = false, FilterDebounceMilliseconds = 400 }, columns);
        using (var r = Render(slow))
        {
            r.Input(r.Find(".blg-filter-cell .blg-filter-field input"), "ar");
            Scheduler.Flush();
            await Task.Delay(120);
            Scheduler.Flush();
            Assert.Equal(5, Column(r, 1).Length);
            await Until(() => Column(r, 1).Length == 1);
            Assert.Equal(["Marta"], Column(r, 1));
        }

        columns = Columns();
        columns[0].EnableSimpleFilter = true;
        columns[2].EnableSimpleFilter = false;
        var immediate = Grid(new GridOptions<Person> { UseVirtualization = false, SuppressFilterRow = false, FilterDebounceMilliseconds = 0 }, columns);
        using (var r = Render(immediate))
        {
            r.Input(r.Find(".blg-filter-cell .blg-filter-field input"), "ar");
            var started = DateTime.UtcNow;
            await Until(() => Column(r, 1).Length == 1);
            Assert.Equal(["Marta"], Column(r, 1));
            Assert.True((DateTime.UtcNow - started).TotalMilliseconds < 300);
        }
    }

    // The default column width.

    [Fact]
    public void A_column_declared_without_a_width_takes_the_grids()
    {
        var columns = Columns();
        columns[1].Width = 0;
        columns[2].Width = 0;
        columns[2].Pinned = Pinned.Right;
        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false }, columns)))
        {
            Assert.EndsWith("grid-template-columns: minmax(200px, 1fr) minmax(200px, 1fr)", r.Find(".blg-header-container").GetAttribute("style"));
            Assert.EndsWith("grid-template-columns: 200px", r.Find(".blg-pinned-right-header").GetAttribute("style"));
            Assert.Equal("200", r.FindAll(".blg-header-container [role=separator]")[1].GetAttribute("aria-valuenow"));
        }

        columns = Columns();
        columns[1].Width = 0;
        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, ColumnWidth = 150 }, columns)))
        {
            Assert.EndsWith("grid-template-columns: minmax(200px, 1fr) minmax(150px, 1fr) minmax(120px, 1fr)", r.Find(".blg-header-container").GetAttribute("style"));
        }

        // No default: the column keeps no width, as in Dnet.Blazor.
        columns = Columns();
        columns[1].Width = 0;
        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, ColumnWidth = null }, columns)))
        {
            Assert.EndsWith("grid-template-columns: minmax(200px, 1fr) minmax(0px, 1fr) minmax(120px, 1fr)", r.Find(".blg-header-container").GetAttribute("style"));
        }
    }

    // Rows without a value.

    [Fact]
    public void Rows_without_a_value_come_first_ascending_as_in_Dnet_Blazor_and_last_when_the_option_is_set()
    {
        Assert.False(new GridOptions<Person>().NullValueSortedToEnd);
        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false })))
        {
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Luis", "Bruno", "Marta", "Ana", "Eva"], Column(r, 1));
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Eva", "Ana", "Marta"], Column(r, 1).Take(3));
            Assert.Equal(["", ""], Column(r, 2).Skip(3));
        }

        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, NullValueSortedToEnd = true })))
        {
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Marta", "Ana", "Eva", "Luis", "Bruno"], Column(r, 1));
            Assert.Equal(["28", "34", "52", "", ""], Column(r, 2));
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Eva", "Ana", "Marta"], Column(r, 1).Take(3));
            Assert.Equal(["", ""], Column(r, 2).Skip(3));
            // A column where every row has a value is sorted as before.
            r.Click(r.FindAll(".blg-header-sort-button")[0]);
            Scheduler.Flush();
            Assert.Equal(["Ana", "Bruno", "Eva", "Luis", "Marta"], Column(r, 1));
        }
    }

    [Fact]
    public void A_typed_column_s_rows_without_a_value_come_first_or_last_as_the_option_says()
    {
        // ADR-0031: the column sorts by IntegerDataFn, and a row has a value when that function gives one.
        var reads = 0;
        List<GridColumn<Person>> Typed()
        {
            var columns = Columns();
            columns[1].IntegerDataFn = p => { reads++; return p.Age; };
            return columns;
        }

        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false }, Typed())))
        {
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["", "", "28", "34", "52"], Column(r, 2));
            Assert.True(reads > 0);
        }

        using (var r = Render(Grid(new GridOptions<Person> { UseVirtualization = false, NullValueSortedToEnd = true }, Typed())))
        {
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Marta", "Ana", "Eva", "Luis", "Bruno"], Column(r, 1));
            Assert.Equal(["28", "34", "52", "", ""], Column(r, 2));
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Eva", "Ana", "Marta"], Column(r, 1).Take(3));
        }
    }

    [Fact]
    public async Task Rows_without_a_value_stay_last_inside_groups_and_after_the_data_changes()
    {
        var columns = Columns();
        columns.Add(new() { ColumnId = 4, ColumnOrder = 4, DataField = "Team", HeaderName = "Team", Width = 120, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Team, RowGroup = true, RowGroupIndex = 0 });
        var grouped = Grid(new GridOptions<Person> { UseVirtualization = false, NullValueSortedToEnd = true, EnableGrouping = true, GroupDefaultExpanded = true }, columns);
        using (var r = Render(grouped))
        {
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Ana", "Luis", "Marta", "Eva", "Bruno"], Column(r, 1));
        }

        // A row loses its value and another gets one: each goes to its place.
        var flat = Grid(new GridOptions<Person> { UseVirtualization = false, NullValueSortedToEnd = true, RowKeySelector = p => p.Name });
        using (var r = Render(flat))
        {
            r.Click(r.FindAll(".blg-header-sort-button")[1]);
            Scheduler.Flush();
            Assert.Equal(["Marta", "Ana", "Eva", "Luis", "Bruno"], Column(r, 1));
            await flat.UpdateRowsByKeyAsync([new Person("Marta", null, true, "Blue"), new Person("Bruno", 19, false, "Blue")]);
            Scheduler.Flush();
            Assert.Equal(["Bruno", "Ana", "Eva"], Column(r, 1).Take(3));
            Assert.Equal(["Luis", "Marta"], Column(r, 1).Skip(3).Order());
            Assert.Equal(["19", "34", "52", "", ""], Column(r, 2));
        }
    }

    // Partly selected groups.

    [Fact]
    public void A_groups_checkbox_is_indeterminate_while_only_some_of_its_rows_are_selected()
    {
        var columns = Columns();
        columns.Add(new() { ColumnId = 4, ColumnOrder = 4, DataField = "Team", HeaderName = "Team", Width = 120, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Team, RowGroup = true, RowGroupIndex = 0 });
        var grid = Grid(new GridOptions<Person>
        {
            UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple, EnableGrouping = true,
            GroupDefaultExpanded = true, SuppressRowClickSelection = true,
        }, columns);
        using var r = Render(grid);
        // Rows: 1 Red, 2 Ana, 3 Luis, 4 Blue, 5 Marta, 6 Bruno, 7 Eva.
        var boxes = r.FindAll(".blg-center-cols-container input[type=checkbox]");
        Assert.Equal(7, boxes.Count);
        Assert.All(boxes, box => Assert.Null(box.GetAttribute("style")));
        Assert.All(boxes, box => Assert.NotEqual("true", box.GetProperty("indeterminate")?.ToString()));

        void Toggle(int row)
        {
            var box = r.Find("[data-blg-row-index='" + row + "'] input[type=checkbox]");
            r.Dispatch(box, new DomEvent("change", isChecked: box.GetProperty("checked") is not true));
            Scheduler.Flush();
        }
        string State(int row)
        {
            var box = r.Find("[data-blg-row-index='" + row + "'] input[type=checkbox]");
            var mixed = box.GetProperty("indeterminate")?.ToString() == "true";
            Assert.Equal(mixed, box.GetAttribute("style") is not null);
            return mixed ? "mixed" : box.GetProperty("checked") is true ? "checked" : "empty";
        }

        Toggle(5);
        Assert.Equal("empty", State(1));
        Assert.Equal("mixed", State(4));
        Assert.Contains("background-size: 10px 2px", r.Find("[data-blg-row-index='4'] input[type=checkbox]").GetAttribute("style"));
        Toggle(6);
        Assert.Equal("mixed", State(4));
        // Every row of the group selected: Dnet.Blazor's cascade checks the group.
        Toggle(7);
        Assert.Equal("checked", State(4));
        // One row less: the group row keeps its own state, as in Dnet.Blazor, and shows that it is partial.
        Toggle(6);
        Assert.Equal("mixed", State(4));
        // The group's checkbox selects or clears all of its rows.
        Toggle(1);
        Assert.Equal("checked", State(1));
        Assert.Equal(["checked", "checked"], [State(2), State(3)]);
        Toggle(4);
        Assert.Equal("empty", State(4));
        Assert.Equal(["empty", "empty", "empty"], [State(5), State(6), State(7)]);
    }

    [Fact]
    public void Disabled_rows_and_single_selection_do_not_make_a_group_partial()
    {
        List<GridColumn<Person>> Grouped()
        {
            var columns = Columns();
            columns.Add(new() { ColumnId = 4, ColumnOrder = 4, DataField = "Team", HeaderName = "Team", Width = 120, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Team, RowGroup = true, RowGroupIndex = 0 });
            return columns;
        }

        var multiple = Grid(new GridOptions<Person>
        {
            UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple, EnableGrouping = true,
            GroupDefaultExpanded = true, DisableRow = p => p.Name == "Luis",
        }, Grouped());
        using (var r = Render(multiple))
        {
            // The header's checkbox leaves the disabled row out: its group is complete all the same.
            r.Click(r.Find(".blg-header-container input[type=checkbox]"));
            Scheduler.Flush();
            Assert.All(r.FindAll(".blg-center-cols-container input[type=checkbox]"), box => Assert.Null(box.GetAttribute("style")));
            Assert.True(r.Find("[data-blg-row-index='2'] input[type=checkbox]").GetProperty("checked") is true);
        }

        var single = Grid(new GridOptions<Person>
        {
            UseVirtualization = false, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Single, EnableGrouping = true, GroupDefaultExpanded = true,
        }, Grouped());
        using (var r = Render(single))
        {
            r.Dispatch(r.Find("[data-blg-row-index='5'] input[type=checkbox]"), new DomEvent("change", isChecked: true));
            Scheduler.Flush();
            Assert.All(r.FindAll(".blg-center-cols-container input[type=checkbox]"), box => Assert.Null(box.GetAttribute("style")));
        }
    }
}
