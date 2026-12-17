using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// A group row carries the row-end classes where a data row does, so a theme that draws rows as cards (ADR-0024) closes it at
/// the same places: with summaries, on its first and last cells; without them, on its one wide cell.
/// </summary>
public class GridGroupRowEndsTests
{
    private sealed record Person(string Name, int Age, string Team, string City);

    private static readonly Person[] People = [new("Ana", 34, "Red", "Lima"), new("Luis", 28, "Red", "Madrid"), new("Marta", 41, "Blue", "Lima")];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static List<GridColumn<Person>> Columns(bool aggregate, Pinned name = Pinned.None, Pinned city = Pinned.None) =>
    [
        new() { ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = "Name", Width = 200, Pinned = name, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Name },
        new() { ColumnId = 2, ColumnOrder = 2, DataField = "Team", HeaderName = "Team", Width = 120, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Team, RowGroup = true, RowGroupIndex = 0 },
        new() { ColumnId = 3, ColumnOrder = 3, DataField = "Age", HeaderName = "Age", Width = 100, CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Age, Aggregate = aggregate ? GridAggregate.Sum : GridAggregate.None },
        new() { ColumnId = 4, ColumnOrder = 4, DataField = "City", HeaderName = "City", Width = 120, Pinned = city, CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.City },
    ];

    private static TestRenderer Render(List<GridColumn<Person>> columns) => TestRenderer.Render(new Host(() => new BlgGrid<Person>
    {
        GridData = new(People), GridColumns = new(columns),
        GridOptions = new(new GridOptions<Person> { UseVirtualization = false, EnableGrouping = true, GroupDefaultExpanded = true }),
    }.Render()), new Services().AddDnet());

    // The cells of the first row (a group row) in a zone, as "start", "end", "start end" or "".
    private static string[] Ends(TestRenderer r, string zone) => r.FindAll(zone + " [data-blg-row-index='1']").Select(cell =>
    {
        var classes = (cell.GetAttribute("class") ?? "").Split(' ');
        return string.Join(" ", new[] { classes.Contains("blg-cell-row-start") ? "start" : null, classes.Contains("blg-cell-row-end") ? "end" : null }.Where(part => part is not null));
    }).ToArray();

    [Fact]
    public void With_summaries_the_groups_cell_opens_the_row_and_the_last_summary_cell_closes_it()
    {
        using var r = Render(Columns(aggregate: true));
        // The group's own cell, then a summary cell per column.
        Assert.Equal(["start", "", "", "", "end"], Ends(r, ".blg-center-cols-container"));
        Assert.Equal("Red", r.Find(".blg-center-cols-container [data-blg-row-index='1'] .blg-tree-group-content").Text.Trim());
        // A data row has them at the same places.
        var data = r.FindAll(".blg-center-cols-container [data-blg-row-index='2']");
        Assert.Contains("blg-cell-row-end", data[^1].GetAttribute("class"));
        Assert.DoesNotContain("blg-cell-row-end", data[1].GetAttribute("class"));
    }

    [Fact]
    public void With_pinned_zones_their_summary_cells_hold_the_groups_ends()
    {
        using var r = Render(Columns(aggregate: true, name: Pinned.Left, city: Pinned.Right));
        // Each zone marks its own first and last cell, as for a data row: the stylesheet draws the ends in the pinned zones.
        Assert.Equal(["start end"], Ends(r, ".blg-pinned-left-cols-container"));
        Assert.Equal(["start", "", "end"], Ends(r, ".blg-center-cols-container"));
        Assert.Equal(["start end"], Ends(r, ".blg-pinned-right-cols-container"));
        Assert.Contains("blg-cell-row-start blg-cell-row-end", r.Find(".blg-pinned-left-cols-container [data-blg-row-index='2']").GetAttribute("class"));
    }

    [Fact]
    public void Without_summaries_the_groups_wide_cell_is_the_whole_row_as_in_Dnet_Blazor()
    {
        using var r = Render(Columns(aggregate: false));
        Assert.Equal(["start end"], Ends(r, ".blg-center-cols-container"));
    }
}
