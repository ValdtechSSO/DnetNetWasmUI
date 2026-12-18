using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>BlgGrid's loading state and page sizes, which Dnet.Blazor's grid does not have (ADR-0020).</summary>
public class GridLoadingAndPageSizeTests
{
    private sealed record Person(string Name, int Age);

    private static readonly Person[] People = [new("Ana", 34), new("Luis", 28), new("Marta", 41), new("Bruno", 28), new("Eva", 52)];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns() =>
    [
        new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 200, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Name },
        new() { ColumnId = 2, ColumnOrder = 2, DataField = "Age", HeaderName = "Age", Width = 100, CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Age },
    ];

    private static BlgGrid<Person> Grid(GridOptions<Person>? options = null, IEnumerable<Person>? data = null) => new()
    {
        GridData = new(data ?? People),
        GridColumns = new(Columns()),
        GridOptions = new(options ?? new GridOptions<Person> { UseVirtualization = false }),
    };

    private static TestRenderer Render<T>(BlgGrid<T> grid) => TestRenderer.Render(new Host(() => grid.Render()), new Services().AddDnet());

    private static string[] Names(TestRenderer r) =>
        r.FindAll(".blg-center-cols-container [role=gridcell][aria-colindex='1']").Select(c => c.Text.Trim()).ToArray();

    private static string[] Sizes(TestRenderer r) =>
        r.FindAll(".dnet-paginator-page-size button").Select(b => b.Text + (b.GetAttribute("aria-pressed") == "true" ? "*" : "")).ToArray();

    // Loading.

    [Fact]
    public void While_loading_the_grid_shows_the_status_is_busy_and_disables_the_paginator()
    {
        var loading = new Signal<bool>(false);
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, PaginationPageSize = 2, PaginationPageSizeOptions = [2, 4] });
        grid.Loading = loading;
        using var r = Render(grid);
        Assert.Empty(r.FindAll(".blg-grid-status"));
        Assert.Null(r.Find(".blg-center-cols-container").GetAttribute("aria-busy"));
        Assert.False(r.Find(".dnet-paginator-navigation-next").HasAttribute("disabled"));

        loading.Value = true;
        Scheduler.Flush();
        var status = r.Find(".blg-grid-status");
        Assert.Equal("blg-grid-status blg-grid-loading", status.GetAttribute("class"));
        Assert.Equal("status", status.GetAttribute("role"));
        Assert.Equal("polite", status.GetAttribute("aria-live"));
        Assert.Equal("Cargando…", status.Text.Trim());
        Assert.Equal("true", r.Find(".blg-center-cols-container").GetAttribute("aria-busy"));
        Assert.Null(r.Find(".blg-header-container").GetAttribute("aria-busy"));
        // The rows stay under the status; the paginator, its page sizes included, waits.
        Assert.Equal(["Ana", "Luis"], Names(r));
        Assert.All(r.FindAll(".dnet-paginator button"), b => Assert.True(b.HasAttribute("disabled")));
        Assert.True(r.Find(".dnet-paginator-page-input").HasAttribute("disabled"));
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        r.Click(r.FindAll(".dnet-paginator-page-size button")[1]);
        Scheduler.Flush();
        Assert.Equal(["Ana", "Luis"], Names(r));

        loading.Value = false;
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".blg-grid-status"));
        Assert.Null(r.Find(".blg-center-cols-container").GetAttribute("aria-busy"));
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(["Marta", "Bruno"], Names(r));
    }

    [Fact]
    public void The_loading_status_takes_the_place_of_the_empty_one_and_uses_the_template()
    {
        var loading = new Signal<bool>(true);
        var grid = Grid(new GridOptions<Person>
        {
            UseVirtualization = false,
            LoadingTemplate = new Slot(() => Strong(Class("busy"), "Fetching people")),
        }, data: []);
        grid.Loading = loading;
        using var r = Render(grid);
        Assert.Single(r.FindAll(".blg-grid-status"));
        Assert.Equal("Fetching people", r.Find(".blg-grid-loading strong.busy").Text);

        loading.Value = false;
        Scheduler.Flush();
        var status = Assert.Single(r.FindAll(".blg-grid-status"));
        Assert.Equal("blg-grid-status", status.GetAttribute("class"));
        Assert.Equal("No hay datos.", status.Text.Trim());
    }

    // Page size.

    [Fact]
    public void Without_page_size_options_the_paginator_is_Dnet_Blazors()
    {
        using var r = Render(Grid());
        Assert.Empty(r.FindAll(".dnet-paginator-page-size"));
        Assert.Null(r.Find(".dnet-paginator-page-input").GetAttribute("disabled"));
    }

    [Fact]
    public void The_paginators_page_sizes_change_the_rows_per_page_and_go_back_to_the_first_page()
    {
        var grid = Grid(new GridOptions<Person>
        {
            UseVirtualization = false, PaginationPageSize = 2, PaginationPageSizeOptions = [2, 4, 100], PaginationPageSizeLabel = "Rows per page",
        });
        using var r = Render(grid);
        Assert.Equal("Rows per page", r.Find(".dnet-paginator-page-size").GetAttribute("aria-label"));
        Assert.Equal(["2*", "4", "100"], Sizes(r));
        Assert.Equal(["Ana", "Luis"], Names(r));
        Assert.StartsWith("display: grid; grid-template-rows:repeat(2,56px);", r.Find(".blg-center-cols-container").GetAttribute("style"));
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Equal(["Marta", "Bruno"], Names(r));

        r.Click(r.FindAll(".dnet-paginator-page-size button")[1]);
        Scheduler.Flush();
        Assert.Equal(["2", "4*", "100"], Sizes(r));
        Assert.Equal(["Ana", "Luis", "Marta", "Bruno"], Names(r));
        Assert.Equal("1", r.Find(".dnet-paginator-page-input").Value);
        Assert.Equal("1 - 4 de 5", r.Find(".dnet-paginator-range-label").Text);
        Assert.Equal("de 2", r.FindAll(".dnet-paginator-page-container span")[1].Text);
        Assert.StartsWith("display: grid; grid-template-rows:repeat(4,56px);", r.Find(".blg-center-cols-container").GetAttribute("style"));

        r.Click(r.FindAll(".dnet-paginator-page-size button")[2]);
        Scheduler.Flush();
        Assert.Equal(5, Names(r).Length);
        Assert.Equal("1 - 5 de 5", r.Find(".dnet-paginator-range-label").Text);
    }

    [Fact]
    public async Task The_app_sets_the_page_size_and_the_page_and_the_size_stays_until_other_options_come()
    {
        var options = new Signal<GridOptions<Person>>(new GridOptions<Person> { UseVirtualization = false, PaginationPageSize = 2 });
        var grid = Grid();
        grid.GridOptions = options;
        using var r = Render(grid);
        await grid.GoToPageAsync(3);
        Scheduler.Flush();
        Assert.Equal(["Eva"], Names(r));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => grid.GoToPageAsync(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => grid.SetPageSizeAsync(0));

        await grid.SetPageSizeAsync(3);
        Scheduler.Flush();
        Assert.Equal(["Ana", "Luis", "Marta"], Names(r));
        Assert.Equal("1 - 3 de 5", r.Find(".dnet-paginator-range-label").Text);

        // New data keeps the size the app chose.
        await grid.SetRowDataAsync(People.Reverse().ToList());
        Scheduler.Flush();
        Assert.Equal(["Eva", "Bruno", "Marta"], Names(r));

        // Other options bring their own.
        options.Value = new GridOptions<Person> { UseVirtualization = false, PaginationPageSize = 4 };
        Scheduler.Flush();
        Assert.Equal(4, Names(r).Length);
    }

    [Fact]
    public async Task With_server_side_pagination_a_new_page_size_asks_the_app_for_the_first_page()
    {
        var asked = new List<string>();
        var grid = Grid(new GridOptions<Person>
        {
            UseVirtualization = false, EnableServerSidePagination = true, PaginationPageSize = 2, NumberOfRows = 5, PaginationPageSizeOptions = [2, 3],
        }, data: People.Take(2));
        grid.OnPaginationChanged = model => asked.Add(model.PaginationModel.CurrentPage + "/" + model.PaginationModel.PageSize);
        using var r = Render(grid);
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        r.Click(r.FindAll(".dnet-paginator-page-size button")[1]);
        Scheduler.Flush();
        Assert.Equal(["2/2", "1/3"], asked);
        await grid.SetRowDataAsync(People.Take(3).ToList(), totalItems: 5, currentPage: 1);
        Scheduler.Flush();
        Assert.Equal(["Ana", "Luis", "Marta"], Names(r));
        Assert.Equal("1 - 3 de 5", r.Find(".dnet-paginator-range-label").Text);
        Assert.Equal(["2", "3*"], Sizes(r));
    }
}
