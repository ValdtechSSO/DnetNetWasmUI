using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// The header's select-all checkbox leaves the grid's rows as they are. Dnet.Blazor replaces them with the selected (or the
/// unselected) nodes of the tree, its root included, so the pages after it are cut a row off and lose the disabled rows.
/// </summary>
public class GridSelectAllPagingTests
{
    private sealed record Person(string Name, int Age, bool Locked = false);

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns() =>
    [
        new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 200, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Name },
        new() { ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Age },
    ];

    private static BlgGrid<Person> Grid(Person[] people, Func<Person, bool>? disable = null) => new()
    {
        GridData = new(people),
        GridColumns = new(Columns()),
        GridOptions = new(new GridOptions<Person>
        {
            UseVirtualization = false, PaginationPageSize = 2, CheckboxSelectionColumn = true, RowSelectionType = RowSelectionType.Multiple, DisableRow = disable,
        }),
    };

    private static TestRenderer Render<T>(BlgGrid<T> grid) => TestRenderer.Render(new Host(() => grid.Render()), new Services().AddDnet());

    private static string[] Names(TestRenderer r) =>
        r.FindAll(".blg-center-cols-container [role=gridcell][aria-colindex='1']").Select(c => c.Text.Trim()).ToArray();

    private static void Click(TestRenderer r, string selector)
    {
        r.Click(r.Find(selector));
        Scheduler.Flush();
    }

    [Fact]
    public void After_select_all_the_next_pages_show_the_same_rows_as_before()
    {
        Person[] people = [new("Ana", 34), new("Luis", 28), new("Marta", 41), new("Bruno", 28), new("Eva", 52)];
        List<RowNode<Person>>? selection = null;
        var grid = Grid(people);
        grid.OnSelectionChanged = rows => selection = rows;
        using var r = Render(grid);
        Click(r, ".blg-header-container input[type=checkbox]");
        Assert.Equal(["Ana", "Luis", "Marta", "Bruno", "Eva"], selection!.Select(n => n.RowData!.Name));
        Assert.Equal(["Ana", "Luis"], Names(r));
        Assert.Equal("1 - 2 de 5", r.Find(".dnet-paginator-range-label").Text.Trim());

        Click(r, ".dnet-paginator-navigation-next");
        Assert.Equal(["Marta", "Bruno"], Names(r));
        Click(r, ".dnet-paginator-navigation-next");
        Assert.Equal(["Eva"], Names(r));
        Assert.Equal("5 - 5 de 5", r.Find(".dnet-paginator-range-label").Text.Trim());
        Assert.Equal(5, grid.GetSelectedNodes().Count(n => n.RowData is not null));

        // The same after clearing the selection from the header.
        Click(r, ".blg-header-container input[type=checkbox]");
        Assert.Empty(selection!);
        Click(r, ".dnet-paginator-navigation-previous");
        Assert.Equal(["Marta", "Bruno"], Names(r));
        Click(r, ".dnet-paginator-navigation-previous");
        Assert.Equal(["Ana", "Luis"], Names(r));
        Assert.Empty(grid.GetSelectedNodes());
    }

    [Fact]
    public void A_row_that_cannot_be_selected_stays_on_its_page_after_select_all()
    {
        Person[] people = [new("Ana", 34), new("Luis", 28, Locked: true), new("Marta", 41), new("Bruno", 28), new("Eva", 52)];
        List<RowNode<Person>>? selection = null;
        var grid = Grid(people, p => p.Locked);
        grid.OnSelectionChanged = rows => selection = rows;
        using var r = Render(grid);
        Click(r, ".blg-header-container input[type=checkbox]");
        Assert.Equal(["Ana", "Marta", "Bruno", "Eva"], selection!.Select(n => n.RowData!.Name));
        Click(r, ".dnet-paginator-navigation-next");
        Assert.Equal(["Marta", "Bruno"], Names(r));
        Click(r, ".dnet-paginator-navigation-previous");
        Assert.Equal(["Ana", "Luis"], Names(r));
        Assert.Equal("1 - 2 de 5", r.Find(".dnet-paginator-range-label").Text.Trim());
    }
}
