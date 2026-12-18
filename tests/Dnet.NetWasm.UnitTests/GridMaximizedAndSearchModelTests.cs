using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>BlgGrid's two-way maximized state and the grouped columns in its search model (ADR-0023).</summary>
public class GridMaximizedAndSearchModelTests
{
    private sealed record Person(string Name, int Age, string Team, string City);

    private static readonly Person[] People = [new("Ana", 34, "Red", "Lima"), new("Luis", 28, "Red", "Madrid"), new("Marta", 41, "Blue", "Lima")];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns(bool grouped = false) =>
    [
        new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 200, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Name, Sortable = true },
        new() { ColumnId = 2, ColumnOrder = 2, DataField = "Team", HeaderName = "Team", Width = 120, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Team, ShowGroupingButtons = true, RowGroup = grouped, RowGroupIndex = 0 },
        new() { ColumnId = 3, ColumnOrder = 3, DataField = "City", HeaderName = "City", Width = 120, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.City, ShowGroupingButtons = true },
    ];

    private static BlgGrid<Person> Grid(GridOptions<Person> options, List<GridColumn<Person>>? columns = null) => new()
    {
        GridData = new(People),
        GridColumns = new(columns ?? Columns()),
        GridOptions = new(options),
    };

    private static TestRenderer Render<T>(BlgGrid<T> grid) => TestRenderer.Render(new Host(() => grid.Render()), new Services().AddDnet());

    private static bool ShowsMaximized(TestRenderer r) => (r.Find(".blg-arcadia-theme").GetAttribute("class") ?? "").Contains("blg-grid-maximized");

    private static void Behavior(TestRenderer r, string message)
    {
        r.Dispatch(r.Find("dnet-blgrid-behaviors"), new DomEvent("change", value: message));
        Scheduler.Flush();
    }

    // Maximized.

    [Fact]
    public void The_users_changes_write_the_signal_and_raise_the_event_once_and_the_apps_do_not()
    {
        var maximized = new Signal<bool>(false);
        var changes = new List<bool>();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, EnableMaximize = true });
        grid.Maximized = maximized;
        grid.MaximizedChanged = changes.Add;
        using var r = Render(grid);
        Assert.False(ShowsMaximized(r));

        // The button.
        r.Click(r.Find(".blg-maximize-button"));
        Scheduler.Flush();
        Assert.True(maximized.Value);
        Assert.True(grid.IsMaximized);
        Assert.True(ShowsMaximized(r));
        Assert.Equal("Restaurar tabla", r.Find(".blg-maximize-button").GetAttribute("aria-label"));
        Assert.Single(r.FindAll(".blg-maximize-button .blg-icon-restore"));
        Assert.Equal([true], changes);

        // Escape, from the behaviour element; a second one changes nothing.
        Behavior(r, "restore");
        Assert.False(maximized.Value);
        Assert.False(ShowsMaximized(r));
        Behavior(r, "restore");
        Assert.Equal([true, false], changes);

        // The app's own writes are followed and not reported.
        maximized.Value = true;
        Scheduler.Flush();
        Assert.True(ShowsMaximized(r));
        Assert.True(grid.IsMaximized);
        Assert.Equal("Restaurar tabla", r.Find(".blg-maximize-button").GetAttribute("title"));
        grid.RestoreFromMaximized();
        Scheduler.Flush();
        Assert.False(maximized.Value);
        Assert.False(ShowsMaximized(r));
        grid.SetMaximized(true);
        Scheduler.Flush();
        Assert.True(maximized.Value);
        Assert.True(ShowsMaximized(r));
        Assert.Equal([true, false], changes);
    }

    [Fact]
    public void Without_a_signal_the_grid_starts_from_the_default_and_keeps_its_own_state()
    {
        var changes = new List<bool>();
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, EnableMaximize = true });
        grid.DefaultMaximized = true;
        grid.MaximizedChanged = changes.Add;
        Assert.True(grid.IsMaximized);
        using var r = Render(grid);
        Assert.True(ShowsMaximized(r));
        r.Click(r.Find(".blg-maximize-button"));
        Scheduler.Flush();
        Assert.False(ShowsMaximized(r));
        Assert.False(grid.IsMaximized);
        grid.SetMaximized(true);
        Scheduler.Flush();
        Assert.True(ShowsMaximized(r));
        Assert.Equal([false], changes);
    }

    [Fact]
    public void Without_EnableMaximize_the_state_does_not_show()
    {
        var maximized = new Signal<bool>(true);
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false });
        grid.Maximized = maximized;
        using var r = Render(grid);
        Assert.Equal("blg-arcadia-theme", r.Find(".blg-arcadia-theme").GetAttribute("class"));
        Assert.Empty(r.FindAll(".blg-maximize-button"));
    }

    // The search model.

    [Fact]
    public void The_search_model_lists_the_grouped_columns_in_order_as_they_change()
    {
        var grid = Grid(new GridOptions<Person> { UseVirtualization = false, EnableGrouping = true, GroupDefaultExpanded = true }, Columns(grouped: true));
        using var r = Render(grid);
        Assert.Equal(["Team"], grid.GetSearchModel().GroupByColumns);

        r.Click(r.Find(".blg-header-container [aria-label='Agrupar por City']"));
        Scheduler.Flush();
        var model = grid.GetSearchModel();
        Assert.Equal(["Team", "City"], model.GroupByColumns);
        var kept = model.GroupByColumns;

        r.Click(r.Find(".blg-header-container [aria-label='Quitar agrupación por Team']"));
        Scheduler.Flush();
        Assert.Equal(["City"], grid.GetSearchModel().GroupByColumns);
        // A list a handler kept is not changed under it.
        Assert.Equal(["Team", "City"], kept);

        r.Click(r.Find(".blg-header-container [aria-label='Quitar agrupación por City']"));
        Scheduler.Flush();
        Assert.Empty(grid.GetSearchModel().GroupByColumns);
    }

    [Fact]
    public void Server_side_events_receive_the_groups_with_the_rest_of_the_model()
    {
        var groups = new List<GroupModel>();
        var seenAtGroupChange = new List<string>();
        var sorted = new List<string>();
        BlgGrid<Person> grid = null!;
        grid = Grid(new GridOptions<Person>
        {
            UseVirtualization = false, EnableGrouping = true, EnableServerSideGrouping = true, EnableServerSideSorting = true,
        });
        grid.OnGroupingChanged = change =>
        {
            groups.Add(change);
            seenAtGroupChange.Add(string.Join(",", grid.GetSearchModel().GroupByColumns));
        };
        grid.OnSortingChanged = model => sorted.Add(string.Join(",", model.GroupByColumns) + "|" + model.SortModel.ColumnName);
        using var r = Render(grid);
        Assert.Empty(grid.GetSearchModel().GroupByColumns);

        r.Click(r.Find(".blg-header-container [aria-label='Agrupar por Team']"));
        Scheduler.Flush();
        r.Click(r.Find(".blg-header-container [aria-label='Agrupar por City']"));
        Scheduler.Flush();
        Assert.Equal(["Team", "City"], groups.Select(g => g.ColumnName));
        // When a group change is raised the model already has it.
        Assert.Equal(["Team", "Team,City"], seenAtGroupChange);

        r.Click(r.Find(".blg-header-sort-button"));
        Scheduler.Flush();
        Assert.Equal(["Team,City|Name"], sorted);
    }

    [Fact]
    public void The_groups_follow_other_columns()
    {
        var columns = new Signal<List<GridColumn<Person>>>(Columns(grouped: true));
        var grid = new BlgGrid<Person>
        {
            GridData = new(People), GridColumns = columns,
            GridOptions = new(new GridOptions<Person> { UseVirtualization = false, EnableGrouping = true }),
        };
        using var r = Render(grid);
        Assert.Equal(["Team"], grid.GetSearchModel().GroupByColumns);
        columns.Value = Columns();
        Scheduler.Flush();
        Assert.Empty(grid.GetSearchModel().GroupByColumns);
    }
}
