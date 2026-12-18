using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// BlgGrid's column resizing beyond Dnet.Blazor's (ADR-0021): the handles of pinned and fixed columns, the columns' own bounds,
/// the widths the behaviour element reports and <c>OnColumnResized</c>. The pointer and the keys are the element's
/// (dnet-blgrid.js) and are covered by the browser tests; here its reports are dispatched as it does.
/// </summary>
public class GridColumnResizeTests
{
    private sealed record Person(string Name, int Age, string City, string Country);

    private static readonly Person[] People = [new("Ana", 34, "Madrid", "ES"), new("Luis", 28, "Lima", "PE")];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns() =>
    [
        new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 220, Pinned = Pinned.Left, CellDataFn = c => c.RowData!.Name },
        new() { ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataFn = c => c.RowData!.Age },
        new() { ColumnId = 3, ColumnOrder = 3, DataField = "City", HeaderName = "City", Width = 300, CanGrow = 0, CellDataFn = c => c.RowData!.City },
        new() { ColumnId = 4, ColumnOrder = 4, DataField = "Country", HeaderName = "Country", Width = 120, Pinned = Pinned.Right, CellDataFn = c => c.RowData!.Country },
    ];

    private static BlgGrid<Person> Grid(List<GridColumn<Person>> columns, GridOptions<Person>? options = null) => new()
    {
        GridData = new(People),
        GridColumns = new(columns),
        GridOptions = new(options ?? new GridOptions<Person> { UseVirtualization = false }),
    };

    private static TestRenderer Render<T>(BlgGrid<T> grid) => TestRenderer.Render(new Host(() => grid.Render()), new Services().AddDnet());

    private static void Report(TestRenderer r, string message)
    {
        r.Dispatch(r.Find("dnet-blgrid-behaviors"), new DomEvent("change", value: message));
        Scheduler.Flush();
    }

    private static string? Template(TestRenderer r, string selector)
    {
        var style = r.Find(selector).GetAttribute("style") ?? "";
        var at = style.IndexOf("grid-template-columns:", StringComparison.Ordinal);
        return at < 0 ? null : style[(at + "grid-template-columns:".Length)..].Split(';')[0].Trim();
    }

    private static string[] Handles(TestRenderer r) =>
        r.FindAll("[role=separator]").Select(h => h.GetAttribute("data-blg-column") ?? "").ToArray();

    [Fact]
    public void As_in_Dnet_Blazor_only_the_centre_columns_that_grow_have_a_handle_unless_the_column_or_the_grid_asks()
    {
        using (var r = Render(Grid(Columns())))
        {
            Assert.Equal(["Age"], Handles(r));
            var handle = r.Find("[role=separator]");
            Assert.Equal("vertical", handle.GetAttribute("aria-orientation"));
            Assert.Equal("Cambiar anchura de Age", handle.GetAttribute("aria-label"));
            Assert.Equal("0", handle.GetAttribute("tabindex"));
            Assert.Equal("100", handle.GetAttribute("aria-valuenow"));
            // A column declared narrower than the grid's minimum (200) can go back to its declared width.
            Assert.Equal("100", handle.GetAttribute("aria-valuemin"));
            Assert.Null(handle.GetAttribute("aria-valuemax"));
            Assert.Null(handle.GetAttribute("data-blg-resize"));
            Assert.Equal("cursor:col-resize; position:absolute; height:40px; user-select:none; width:7px; background-color:transparent; color: transparent; right: 0px; margin-right: -4px; touch-action: none",
                handle.GetAttribute("style"));
        }

        var columns = Columns();
        columns[0].Resizable = true;
        columns[2].Resizable = true;
        using (var r = Render(Grid(columns)))
        {
            Assert.Equal(["Name", "Age", "City"], Handles(r));
        }

        using (var r = Render(Grid(Columns(), new GridOptions<Person> { UseVirtualization = false, EnableColResize = true, ColumnMaxWidth = 500 })))
        {
            Assert.Equal(["Name", "Age", "City", "Country"], Handles(r));
            // The right zone is held by its right edge: its handle is on the column's left one.
            var right = r.Find(".blg-pinned-right-header [role=separator]");
            Assert.Equal("start", right.GetAttribute("data-blg-resize"));
            Assert.EndsWith("left: 0px; margin-left: -4px; touch-action: none", right.GetAttribute("style"));
            Assert.Equal("120", right.GetAttribute("aria-valuemin"));
            Assert.Equal("500", right.GetAttribute("aria-valuemax"));
            Assert.Equal("200", r.Find(".blg-pinned-left-header [role=separator]").GetAttribute("aria-valuemin"));
        }
    }

    [Fact]
    public void A_dragged_centre_column_keeps_the_width_it_is_given_and_the_app_is_told_once()
    {
        var resized = new List<ColumnResizedData<Person>>();
        var columns = Columns();
        var grid = Grid(columns);
        grid.OnColumnResized = resized.Add;
        using var r = Render(grid);
        Assert.Equal("minmax(100px, 1fr) 300px", Template(r, ".blg-header-container"));

        // The handle is pressed on a column drawn 340 pixels wide (it grows), then dragged.
        Report(r, "resize-start|340|Age");
        Assert.Equal("minmax(100px, 1fr) 300px", Template(r, ".blg-header-container"));
        Report(r, "resize|360|Age");
        Assert.Equal("360px 300px", Template(r, ".blg-header-container"));
        Assert.Equal("360px 300px", Template(r, ".blg-center-cols-container"));
        Assert.Equal("360", r.Find("[role=separator]").GetAttribute("aria-valuenow"));
        Report(r, "resize|180.4|Age");
        Assert.Equal("180px 300px", Template(r, ".blg-header-container"));
        Assert.Empty(resized);

        Report(r, "resize-end|Age");
        Assert.Equal("180px 300px", Template(r, ".blg-center-cols-container"));
        var data = Assert.Single(resized);
        Assert.Same(columns[1], data.Column);
        Assert.Equal("Age", data.DataField);
        Assert.Equal(180, data.Width);
        Assert.Equal(180, columns[1].Width);

        // A press and a release with no move in between is not a resize.
        Report(r, "resize-start|180|Age");
        Report(r, "resize-end|Age");
        Assert.Single(resized);
    }

    [Fact]
    public void A_width_stays_within_the_columns_bounds_and_the_grids()
    {
        var resized = new List<int>();
        var columns = Columns();
        columns[1].MinWidth = 60;
        columns[1].MaxWidth = 400;
        columns[2].Resizable = true;
        var grid = Grid(columns, new GridOptions<Person> { UseVirtualization = false, ColumnMinWidth = 150, ColumnMaxWidth = 350 });
        grid.OnColumnResized = data => resized.Add(data.Width);
        using var r = Render(grid);
        var handles = r.FindAll("[role=separator]");
        Assert.Equal("60|400", handles[0].GetAttribute("aria-valuemin") + "|" + handles[0].GetAttribute("aria-valuemax"));
        Assert.Equal("150|350", handles[1].GetAttribute("aria-valuemin") + "|" + handles[1].GetAttribute("aria-valuemax"));

        Report(r, "resize-start|100|Age");
        Report(r, "resize|10|Age");
        Assert.Equal("60px 300px", Template(r, ".blg-header-container"));
        Report(r, "resize|900|Age");
        Assert.Equal("400px 300px", Template(r, ".blg-header-container"));
        Report(r, "resize-end|Age");

        Report(r, "resize-start|300|City");
        Report(r, "resize|20|City");
        Assert.Equal("400px 150px", Template(r, ".blg-header-container"));
        Report(r, "resize|2000|City");
        Assert.Equal("400px 350px", Template(r, ".blg-header-container"));
        Report(r, "resize-end|City");
        Assert.Equal([400, 350], resized);
    }

    [Fact]
    public void A_pinned_column_resizes_its_zone_and_the_scrollbars_spacer()
    {
        var resized = new List<string>();
        var grid = Grid(Columns(), new GridOptions<Person> { UseVirtualization = false, EnableColResize = true });
        grid.OnColumnResized = data => resized.Add(data.DataField + "=" + data.Width);
        using var r = Render(grid);
        Assert.Equal("220px", Template(r, ".blg-pinned-left-header"));
        Assert.Equal("width: 220px; min-width: 220px; max-width: 220px;", r.Find(".blg-horizontal-left-spacer").GetAttribute("style"));

        Report(r, "resize-start|220|Name");
        Report(r, "resize|260|Name");
        Assert.Equal("260px", Template(r, ".blg-pinned-left-header"));
        Assert.Equal("260px", Template(r, ".blg-pinned-left-cols-container"));
        Assert.Equal("width: 260px; min-width: 260px; max-width: 260px;", r.Find(".blg-horizontal-left-spacer").GetAttribute("style"));
        Assert.Equal("260", r.Find(".blg-pinned-left-header [role=separator]").GetAttribute("aria-valuenow"));
        Report(r, "resize-end|Name");

        Report(r, "resize-start|120|Country");
        Report(r, "resize|170|Country");
        Report(r, "resize-end|Country");
        Assert.Equal("170px", Template(r, ".blg-pinned-right-header"));
        Assert.Equal("170px", Template(r, ".blg-pinned-right-cols-container"));
        Assert.Equal("width: 170px; min-width: 170px; max-width: 170px;", r.Find(".blg-horizontal-right-spacer").GetAttribute("style"));
        Assert.Equal(["Name=260", "Country=170"], resized);
        // The rows keep their cells.
        Assert.Equal(["Ana", "Luis"], r.FindAll(".blg-pinned-left-cols-container [role=gridcell]").Select(c => c.Text.Trim()).ToArray());
    }

    [Fact]
    public void An_arrow_key_on_a_handle_resizes_from_the_drawn_width_and_tells_the_app_each_time()
    {
        var resized = new List<int>();
        var grid = Grid(Columns());
        grid.OnColumnResized = data => resized.Add(data.Width);
        using var r = Render(grid);

        Report(r, "resize-by|340|10|Age");
        Assert.Equal("350px 300px", Template(r, ".blg-header-container"));
        Report(r, "resize-by|350|-50|Age");
        Assert.Equal("300px 300px", Template(r, ".blg-header-container"));
        // At a bound nothing changes, and nothing is raised.
        Report(r, "resize-by|100|-10|Age");
        Assert.Equal("100px 300px", Template(r, ".blg-header-container"));
        Report(r, "resize-by|100|-10|Age");
        Assert.Equal([350, 300, 100], resized);
    }

    [Fact]
    public void Reports_for_a_column_without_a_handle_or_with_no_width_are_ignored()
    {
        var resized = 0;
        var grid = Grid(Columns());
        grid.OnColumnResized = _ => resized++;
        using var r = Render(grid);
        Report(r, "resize-start|220|Name");
        Report(r, "resize|400|Name");
        Report(r, "resize-end|Name");
        Report(r, "resize-by|300|10|City");
        Report(r, "resize|abc|Age");
        Report(r, "resize|NaN|Age");
        Report(r, "resize|400|Missing");
        Report(r, "resize-end|Age");
        Assert.Equal("220px", Template(r, ".blg-pinned-left-header"));
        Assert.Equal("minmax(100px, 1fr) 300px", Template(r, ".blg-header-container"));
        Assert.Equal(0, resized);
        // Dnet.Blazor's MouseLeave is still there, and ends nothing.
        grid.MouseLeave();
    }

    [Fact]
    public void Other_columns_take_their_declared_widths_again()
    {
        var columns = new Signal<List<GridColumn<Person>>>(Columns());
        var grid = new BlgGrid<Person> { GridData = new(People), GridColumns = columns, GridOptions = new(new GridOptions<Person> { UseVirtualization = false }) };
        using var r = Render(grid);
        Report(r, "resize-start|340|Age");
        Report(r, "resize|500|Age");
        Report(r, "resize-end|Age");
        Assert.Equal("500px 300px", Template(r, ".blg-header-container"));

        columns.Value = Columns();
        Scheduler.Flush();
        Assert.Equal("minmax(100px, 1fr) 300px", Template(r, ".blg-header-container"));
        Assert.Equal("100", r.Find("[role=separator]").GetAttribute("aria-valuenow"));
    }

    [Fact]
    public void The_header_still_raises_OnMouseDown_when_a_handle_is_pressed()
    {
        Tuple<string, int>? pressed = null;
        var columns = Columns();
        var header = new BlgHeader<Person>
        {
            GridColumns = new(columns.FindAll(c => c.Pinned == Pinned.None)), GridOptions = new GridOptions<Person>(), Pinned = Pinned.None,
            OnMouseDown = data => pressed = data,
        };
        using var r = TestRenderer.Render(new Host(() => header.Render()), new Services().AddDnet());
        r.Dispatch(r.Find("[role=separator]"), new DomEvent("pointerdown", clientX: 412));
        Assert.Equal(new Tuple<string, int>("Age", 412), pressed);
    }
}
