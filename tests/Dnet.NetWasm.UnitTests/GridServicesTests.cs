using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The grid's model and algorithms: Dnet.Blazor's GridFilteringTests and GridVirtualizationTests (layout), plus cases from its source.</summary>
public class GridServicesTests
{
    private sealed record Person(string Name, int Age, string Company, string Joined, bool Active);

    private static readonly Person[] People =
    [
        new("Ana", 34, "Acme", "2021-03-04", true),
        new("Luis", 28, "Globex", "2019-11-20", false),
        new("Marta", 41, "Acme", "2020-01-15", true),
        new("Bruno", 28, "Initech", "2022-06-30", false),
    ];

    private static GridColumn<Person> Column(string field, CellDataType type, Func<Person, object> value) => new()
    {
        DataField = field, HeaderName = field, CellDataType = type, CellDataFn = cell => value(cell.RowData!),
    };

    private static readonly GridColumn<Person> NameColumn = Column("Name", CellDataType.Text, p => p.Name);
    private static readonly GridColumn<Person> AgeColumn = Column("Age", CellDataType.Number, p => p.Age);
    private static readonly GridColumn<Person> CompanyColumn = Column("Company", CellDataType.Text, p => p.Company);
    private static readonly GridColumn<Person> JoinedColumn = Column("Joined", CellDataType.Date, p => p.Joined);
    private static readonly GridColumn<Person> ActiveColumn = Column("Active", CellDataType.Boolean, p => p.Active);

    private static TreeRowNode<Person> Tree()
    {
        var id = 0;
        return new TreeRowNode<Person>
        {
            Data = new RowNode<Person> { IsGroup = true, Show = true, AdvShow = true, Expanded = true },
            Children = People.Select(p => new TreeRowNode<Person>
            {
                Data = new RowNode<Person> { RowNodeId = ++id, RowData = p, Show = true, AdvShow = true, Expanded = true },
                Children = [], ColumnName = "",
            }).ToList(),
        };
    }

    private static string[] Names(TreeRowNode<Person> tree) => tree.Children!.Select(c => c.Data!.RowData!.Name).ToArray();

    private static List<GridColumn<Person>> Columns() => [NameColumn, AgeColumn, CompanyColumn, JoinedColumn, ActiveColumn];

    [Fact]
    public void FilterBy_matches_text_without_normalizing_each_cell_value()
    {
        // Dnet.Blazor's GridFilteringTests: "ÁRB" matches "Árbol" case-insensitively, not "Río".
        var matching = new RowNode<Person> { RowData = People[0] with { Name = "Árbol" }, Show = true };
        var notMatching = new RowNode<Person> { RowData = People[0] with { Name = "Río" }, Show = true };
        var tree = new TreeRowNode<Person>
        {
            Data = new RowNode<Person> { IsGroup = true, Show = true },
            Children = [new() { Data = matching, Children = [] }, new() { Data = notMatching, Children = [] }],
        };
        new Filtering<Person>().FilterBy(tree, [new FilterModel { DataDield = "Name", Filter = "ÁRB" }], [NameColumn], new CellParams<Person>());
        Assert.True(matching.Show);
        Assert.False(notMatching.Show);
    }

    [Fact]
    public void Simple_filters_combine_and_dates_compare_by_the_column_format()
    {
        var tree = Tree();
        new Filtering<Person>().FilterBy(tree,
            [new FilterModel { DataDield = "Company", Filter = "acme" }, new FilterModel { DataDield = "Age", Filter = "4" }], Columns(), new CellParams<Person>());
        // "4" is contained in Ana's 34 and Marta's 41.
        Assert.Equal([true, false, true, false], tree.Children!.Select(c => c.Data!.Show));

        // A new filter resets the previous visibility; an unparsable date is ignored.
        new Filtering<Person>().FilterBy(tree, [new FilterModel { DataDield = "Joined", Filter = "2019-11-20" }], Columns(), new CellParams<Person>());
        Assert.Equal([false, true, false, false], tree.Children!.Select(c => c.Data!.Show));
        new Filtering<Person>().FilterBy(tree, [new FilterModel { DataDield = "Joined", Filter = "not a date" }], Columns(), new CellParams<Person>());
        Assert.All(tree.Children!, c => Assert.True(c.Data!.Show));
    }

    [Fact]
    public void Advanced_filters_apply_operators_and_conditions_per_type()
    {
        var tree = Tree();
        var filter = new AdvancedFiltering<Person>();
        filter.FilterBy(tree, [new AdvancedFilterModel { Column = "Age", Type = CellDataType.Number, Operator = FilterOperator.GreaterThan, Value = "28" }], Columns(), new CellParams<Person>());
        Assert.Equal([true, false, true, false], tree.Children!.Select(c => c.Data!.AdvShow));

        filter.FilterBy(tree,
        [
            new AdvancedFilterModel
            {
                Column = "Name", Type = CellDataType.Text, Operator = FilterOperator.StartsWith, Value = "m",
                Condition = FilterCondition.Or, AdditionalOperator = FilterOperator.EndsWith, AdditionalValue = "NO",
            },
        ], Columns(), new CellParams<Person>());
        Assert.Equal([false, false, true, true], tree.Children!.Select(c => c.Data!.AdvShow));

        filter.FilterBy(tree,
        [
            new AdvancedFilterModel
            {
                Column = "Joined", Type = CellDataType.Date, Operator = FilterOperator.GreaterThan, Value = "2020-01-01",
                Condition = FilterCondition.And, AdditionalOperator = FilterOperator.LessThan, AdditionalValue = "2022-01-01",
            },
            new AdvancedFilterModel { Column = "Active", Type = CellDataType.Boolean, Operator = FilterOperator.Equals, Value = "true" },
        ], Columns(), new CellParams<Person>());
        Assert.Equal([true, false, true, false], tree.Children!.Select(c => c.Data!.AdvShow));

        // A filter without a value is not applied.
        filter.FilterBy(tree, [new AdvancedFilterModel { Column = "Name", Type = CellDataType.Text, Operator = FilterOperator.Equals, Value = "" }], Columns(), new CellParams<Person>());
        Assert.All(tree.Children!, c => Assert.True(c.Data!.AdvShow));
    }

    [Fact]
    public void Advanced_filter_models_are_created_only_for_filterable_typed_columns()
    {
        var columns = new List<GridColumn<Person>>
        {
            new() { DataField = "Name", CellDataType = CellDataType.Text, EnableAdvancedFilter = true },
            new() { DataField = "Age", CellDataType = CellDataType.Number, EnableAdvancedFilter = true },
            new() { DataField = "Photo", CellDataType = CellDataType.None, EnableAdvancedFilter = true },
            new() { DataField = "Company", CellDataType = CellDataType.Text },
        };
        new AdvancedFiltering<Person>().InitAdvancedFilterModels(columns, FilterOperator.StartsWith);
        Assert.Equal(FilterOperator.StartsWith, columns[0].AdvancedFilterModel.Operator);
        Assert.Equal("Name", columns[0].AdvancedFilterModel.Column);
        Assert.Equal(FilterOperator.None, columns[1].AdvancedFilterModel.Operator);
        Assert.Equal(CellDataType.Number, columns[1].AdvancedFilterModel.Type);
        Assert.Null(columns[2].AdvancedFilterModel.Column);
        Assert.Null(columns[3].AdvancedFilterModel.Column);
    }

    [Fact]
    public void Sorting_cycles_the_column_and_orders_by_its_type()
    {
        var sorting = new Sorting<Person>();
        var columns = Columns();
        sorting.UpdateOrder(columns, AgeColumn);
        Assert.Equal(SortOrder.Ascending, AgeColumn.SortStatus);
        Assert.All(columns.Where(c => c != AgeColumn), c => Assert.Equal(SortOrder.None, c.SortStatus));
        var tree = sorting.SortBy(Tree(), AgeColumn, new CellParams<Person>());
        Assert.Equal(28, tree.Children![0].Data!.RowData!.Age);
        Assert.Equal("Marta", Names(tree)[3]);

        sorting.UpdateOrder(columns, AgeColumn);
        Assert.Equal(SortOrder.Descending, AgeColumn.SortStatus);
        Assert.Equal(["Marta", "Ana"], Names(sorting.SortBy(Tree(), AgeColumn, new CellParams<Person>())).Take(2));
        sorting.UpdateOrder(columns, AgeColumn);
        Assert.Equal(SortOrder.None, AgeColumn.SortStatus);

        // Text uses the string comparison; dates are parsed.
        NameColumn.SortStatus = SortOrder.Ascending;
        Assert.Equal(["Ana", "Bruno", "Luis", "Marta"], Names(sorting.SortBy(Tree(), NameColumn, new CellParams<Person>())));
        JoinedColumn.SortStatus = SortOrder.Ascending;
        Assert.Equal(["Luis", "Marta", "Ana", "Bruno"], Names(sorting.SortBy(Tree(), JoinedColumn, new CellParams<Person>())));
        NameColumn.SortStatus = JoinedColumn.SortStatus = SortOrder.None;
    }

    [Fact]
    public void Grouping_nests_rows_by_column_value_and_removes_a_level()
    {
        var grouping = new Grouping<Person>();
        var columns = new List<GridColumn<Person>> { Column("Company", CellDataType.Text, p => p.Company), Column("Age", CellDataType.Number, p => p.Age) };
        long lastId = 10;
        var tree = grouping.AddGroupByColumn(Tree(), columns[0], columns, ref lastId, new CellParams<Person>());
        Assert.Equal(["Acme", "Globex", "Initech"], tree.Children!.Select(c => c.Value));
        Assert.All(tree.Children!, c => Assert.True(c.Data!.IsGroup));
        Assert.Equal([11L, 12L, 13L], tree.Children!.Select(c => c.Data!.RowNodeId));
        Assert.Equal(0, columns[0].RowGroupIndex);
        Assert.Equal(["Ana", "Marta"], tree.Children![0].Children!.Select(c => c.Data!.RowData!.Name));

        tree = grouping.AddGroupByColumn(tree, columns[1], columns, ref lastId, new CellParams<Person>());
        Assert.Equal(1, columns[1].RowGroupIndex);
        Assert.Equal(["34", "41"], tree.Children![0].Children!.Select(c => c.Value));

        // Removing the first level regroups the leaves by the next column.
        tree = grouping.RemoveGroupByColumn(tree, columns[0], columns, ref lastId, new CellParams<Person>());
        Assert.False(columns[0].RowGroup);
        Assert.Equal(0, columns[1].RowGroupIndex);
        // The new groups follow the leaves' order: Acme's Ana (34) and Marta (41), then Globex's and Initech's 28.
        Assert.Equal(["34", "41", "28"], tree.Children!.Select(c => c.Value));
        Assert.Equal(["Luis", "Bruno"], tree.Children![2].Children!.Select(c => c.Data!.RowData!.Name));

        tree = grouping.RemoveGroupByColumn(tree, columns[1], columns, ref lastId, new CellParams<Person>());
        Assert.Equal(4, tree.Children!.Count);
        Assert.All(tree.Children!, c => Assert.False(c.Data!.IsGroup));
    }

    [Fact]
    public void Responsive_content_template_uses_loaded_values_and_respects_column_caps()
    {
        // Dnet.Blazor's GridVirtualizationTests.
        var columns = new List<GridColumn<Person>>
        {
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = "Name", DataField = "Name", Width = 100, CellDataFn = p => "Very long value" },
            new() { ColumnId = 2, ColumnOrder = 2, HeaderName = "Email", DataField = "Email", Width = 100, MaxWidth = 150, CellDataFn = p => "administrator@example.com" },
        };
        var layout = GridLayoutSnapshot<Person>.Create(columns, new GridOptions<Person>());
        var template = layout.GetResponsiveContentTemplateColumns([new RowNode<Person> { RowData = People[0] }], true, false, 0, 300, out var width);
        Assert.Equal("40px minmax(144px, 1fr) minmax(150px, 1fr)", template);
        Assert.Equal(334, width);
    }

    [Fact]
    public void Layout_snapshot_splits_pinned_columns_and_builds_templates()
    {
        var columns = new List<GridColumn<Person>>
        {
            new() { ColumnId = 1, ColumnOrder = 2, DataField = "B", Width = 150 },
            new() { ColumnId = 2, ColumnOrder = 1, DataField = "A", Width = 100, Pinned = Pinned.Left },
            new() { ColumnId = 3, ColumnOrder = 3, DataField = "C", Width = 120, CanGrow = 0 },
            new() { ColumnId = 4, ColumnOrder = 4, DataField = "D", Width = 90, Pinned = Pinned.Right },
            new() { ColumnId = 5, ColumnOrder = 5, DataField = "E", Width = 80, Hide = true },
        };
        var layout = GridLayoutSnapshot<Person>.Create(columns, new GridOptions<Person>());
        Assert.Equal(["B", "C"], layout.CenterColumns.Select(c => c.DataField));
        Assert.Equal("100px", layout.PinnedLeftTemplateColumns);
        Assert.Equal("90px", layout.PinnedRightTemplateColumns);
        Assert.Equal(100, layout.PinnedLeftWidth);
        Assert.Equal("40px 200px minmax(150px, 1fr) 120px", layout.GetCenterTemplateColumns(true, true, 200));
        Assert.Same(columns[4], layout.ColumnsByDataField["E"]);
        Assert.Same(columns[0], layout.ColumnsById[1]);
    }

    [Fact]
    public void Row_nodes_keep_selection_rules()
    {
        var row = new RowNode<Person> { RowData = People[0] };
        Assert.True(row.SelectThisNode(true));
        Assert.False(row.SelectThisNode(true));
        Assert.True(row.IsSelected());
        var locked = new RowNode<Person> { Selectable = false };
        Assert.False(locked.SelectThisNode(true));
        Assert.False(locked.ClickThisNode(true));
        Assert.True(locked.HoverThisNode(true));
        Assert.False(row.HasFocusElement);
        Assert.Equal(15, new GridOptions<Person>().OverscanCount);
    }

    [Fact]
    public void Row_node_state_that_groups_and_spans_set_keeps_its_values_and_resets_with_the_node()
    {
        // These values live in an object made when one is first set: defaults until then, any value after, defaults after a reset.
        var row = new RowNode<Person>();
        Assert.Null(row.GroupValue);
        Assert.Null(row.Level);
        Assert.False(row.LeafGroup);
        Assert.Equal(0, row.RowHeight);
        Assert.Null(row.RowSpanTargetCells);
        row.Level = null;
        row.LastChild = false;
        row.RowHeight = 0;
        Assert.Null(row.Level);

        var parent = new RowNode<Person> { IsGroup = true };
        var columns = new List<GridColumn<Person>> { NameColumn };
        var spans = new Dictionary<GridColumn<Person>, uint> { [NameColumn] = 2 };
        row.GroupValue = "Acme";
        row.RowDataValue = 3;
        row.GroupData = [People[0]];
        row.AggregatedData = [People[1]];
        row.Parent = parent;
        row.Level = 2;
        row.UiLevel = 1;
        row.RowGroupIndex = 0;
        row.LeafGroup = true;
        row.FirstChild = true;
        row.LastChild = true;
        row.ChildIndex = 4;
        row.RowGroupColumn = columns;
        row.RowGridColumn = NameColumn;
        row.KeyRowGroupColumn = "Name";
        row.ChildrenAfterGroup = [parent];
        row.ChildrenAfterFilter = [parent];
        row.ChildrenAfterSort = [parent];
        row.RowSpanSkippedCells = new() { [NameColumn] = true };
        row.RowSpanTargetCells = spans;
        row.AllChildrenCount = 7;
        row.RowHeight = 40;
        row.FirstSpanRow = spans;
        row.FirstSpanRowData = new() { [NameColumn] = "Ana" };
        Assert.Equal(("Acme", 3, 2, 1, 0, 4, 7, 40), (row.GroupValue, (int)row.RowDataValue!, row.Level, row.UiLevel, row.RowGroupIndex, row.ChildIndex, row.AllChildrenCount, row.RowHeight));
        Assert.True(row.LeafGroup && row.FirstChild && row.LastChild);
        Assert.Same(parent, row.Parent);
        Assert.Same(columns, row.RowGroupColumn);
        Assert.Same(NameColumn, row.RowGridColumn);
        Assert.Same(spans, row.RowSpanTargetCells);
        Assert.Same(spans, row.FirstSpanRow);
        Assert.Equal("Name", row.KeyRowGroupColumn);
        Assert.Equal([People[0]], row.GroupData);
        Assert.Equal([People[1]], row.AggregatedData);
        Assert.Single(row.ChildrenAfterGroup!);
        Assert.Single(row.ChildrenAfterFilter!);
        Assert.Single(row.ChildrenAfterSort!);
        Assert.True(row.RowSpanSkippedCells![NameColumn]);
        Assert.Equal("Ana", row.FirstSpanRowData![NameColumn]);
        row.Level = null;
        row.LastChild = false;
        Assert.Null(row.Level);
        Assert.False(row.LastChild);

        row.ResetForReuse(9, People[2]);
        Assert.Equal((9L, People[2]), (row.RowNodeId, row.RowData));
        Assert.Null(row.GroupValue);
        Assert.Null(row.RowDataValue);
        Assert.Null(row.GroupData);
        Assert.Null(row.Parent);
        Assert.Null(row.UiLevel);
        Assert.False(row.LeafGroup || row.FirstChild);
        Assert.Null(row.RowGroupColumn);
        Assert.Null(row.RowSpanSkippedCells);
        Assert.Null(row.RowSpanTargetCells);
        Assert.Null(row.FirstSpanRow);
        Assert.Null(row.AllChildrenCount);
        Assert.Equal(0, row.RowHeight);
    }
}
