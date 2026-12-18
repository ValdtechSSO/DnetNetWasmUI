using System.Globalization;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// The sorting service keeps the arrays and the list of its previous sort for the next one, and the grouping service sizes each
/// group's list before filling it. These cases check that a service that has worked before gives what a new one gives, that a list
/// still in a tree is never written again, and that sorting and grouping again allocate what the change says they do.
/// </summary>
public class GridBufferReuseTests
{
    private sealed record Row(object? Value);

    private static GridColumn<Row> Column(CellDataType type, bool isDecimal = false) => new()
    {
        DataField = "Value", HeaderName = "Value", CellDataType = type, IsDecimalCellDataType = isDecimal, CellDataFn = c => c.RowData!.Value!,
    };

    private static TreeRowNode<Row> Tree(IEnumerable<object?> values)
    {
        var id = 0;
        return new TreeRowNode<Row>
        {
            Data = new RowNode<Row> { IsGroup = true, Show = true, AdvShow = true, Expanded = true },
            Children = values.Select(v => new TreeRowNode<Row>
            {
                Data = new RowNode<Row> { RowNodeId = ++id, RowData = new Row(v), Show = true, AdvShow = true, Expanded = true },
                Children = [], ColumnName = "",
            }).ToList(),
        };
    }

    // The same rows in the same order, in other nodes and another list: what a new service is given to sort.
    private static TreeRowNode<Row> Copy(TreeRowNode<Row> tree) => new()
    {
        Data = new RowNode<Row> { IsGroup = true, Show = true, AdvShow = true, Expanded = true },
        Children = tree.Children!.Select(c => new TreeRowNode<Row> { Data = c.Data, Children = [], ColumnName = "" }).ToList(),
    };

    private static RowNode<Row>[] Rows(TreeRowNode<Row> tree) => tree.Children!.Select(c => c.Data!).ToArray();

    private static void InCulture(string name, Action test)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
        try
        {
            test();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static string Letters(Random r, int length, bool mixed)
    {
        var chars = new char[length];
        for (var i = 0; i < length; i++) chars[i] = (char)((mixed && r.Next(2) == 0 ? 'A' : 'a') + r.Next(26));
        return new string(chars);
    }

    // One generator per path of the sorts: integers, dates, booleans, doubles that sort as doubles, decimals that do not, and the
    // texts of each fast path (lowercase and mixed-case letters, a prefix with digits, few distinct texts, long ASCII texts) and of
    // none.
    private static readonly (string Name, CellDataType Type, bool IsDecimal, Func<Random, object?> Value)[] Kinds =
    [
        ("integers", CellDataType.Number, false, r => r.Next(20) == 0 ? null : r.Next(-500, 500)),
        ("dates", CellDataType.Date, false, r => r.Next(20) == 0 ? null : new DateTime(2024, 1, 1).AddHours(r.Next(2000))),
        ("booleans", CellDataType.Boolean, false, r => r.Next(10) == 0 ? null : r.Next(2) == 0),
        ("doubles", CellDataType.Number, true, r => r.Next(20) == 0 ? null : Math.Round(r.NextDouble() * 400 - 200, 1)),
        ("decimals", CellDataType.Number, true, r => r.Next(20) == 0 ? null : r.Next(3) == 0 ? "1,5" : r.Next(-50, 50) / 4m),
        ("lowercase", CellDataType.Text, false, r => Letters(r, r.Next(1, 9), mixed: false)),
        ("mixed case", CellDataType.Text, false, r => Letters(r, r.Next(1, 9), mixed: true)),
        ("prefix and digits", CellDataType.Text, false, r => "Item " + r.Next(100000).ToString(CultureInfo.InvariantCulture)),
        ("few texts", CellDataType.Text, false, r => new[] { "Árbol", "árbol", "Río", "Straße", "zeta", "" }[r.Next(6)]),
        ("long texts", CellDataType.Text, false, r => "customer " + Letters(r, 12, mixed: false) + " ltd"),
        ("any text", CellDataType.Text, false, r => r.Next(15) == 0 ? null : "ñ" + r.Next(1000).ToString(CultureInfo.InvariantCulture) + "é"),
    ];

    [Theory]
    [InlineData("")]
    [InlineData("es-ES")]
    public void A_service_that_has_sorted_before_orders_the_rows_as_a_new_one(string culture) => InCulture(culture, () =>
    {
        var random = new Random(7);
        var service = new Sorting<Row>();
        // Three trees of different sizes, sorted in turn by the same service: each sort finds the buffers of another kind and size.
        var trees = new[] { 600, 1500, 250 }.Select(size => Tree(Enumerable.Range(0, size).Select(_ => (object?)null))).ToArray();
        var kept = trees.Select(Rows).ToArray();
        for (var step = 0; step < 90; step++)
        {
            var t = random.Next(trees.Length);
            var kind = Kinds[random.Next(Kinds.Length)];
            var order = random.Next(2) == 0 ? SortOrder.Ascending : SortOrder.Descending;
            // Another kind of value in the same rows: half of the time the tree was last sorted by this service, half not.
            if (random.Next(2) == 0) trees[t] = Tree(trees[t].Children!.Select(_ => kind.Value(random)));
            else
            {
                var values = trees[t].Children!.Select(_ => kind.Value(random)).ToArray();
                for (var i = 0; i < values.Length; i++) trees[t].Children![i].Data!.RowData = new Row(values[i]);
            }

            // A new column each time: the same column sorted the other way round is reversed, not sorted, which another case covers.
            var column = Column(kind.Type, kind.IsDecimal);
            column.SortStatus = order;
            var expected = Rows(new Sorting<Row>().SortBy(Copy(trees[t]), column, new CellParams<Row>()));
            trees[t] = service.SortBy(trees[t], column, new CellParams<Row>());
            kept[t] = Rows(trees[t]);
            Assert.True(expected.SequenceEqual(kept[t], ReferenceEqualityComparer.Instance), $"step {step}: {kind.Name} {order}, {expected.Length} rows");
            // The lists the other trees hold are theirs: this sort wrote none of them.
            for (var other = 0; other < trees.Length; other++)
                Assert.True(kept[other].SequenceEqual(Rows(trees[other]), ReferenceEqualityComparer.Instance), $"step {step}: tree {other} changed");
        }
    });

    [Fact]
    public void Sorting_the_groups_of_a_tree_with_a_service_that_sorted_a_larger_one_orders_each_group_as_a_new_service()
    {
        var random = new Random(11);
        var service = new Sorting<Row>();
        var number = Column(CellDataType.Number);
        number.SortStatus = SortOrder.Ascending;
        // A large sort first, twice: the service is left with a list and buffers of 5,000 rows.
        var large = Tree(Enumerable.Range(0, 5000).Select(_ => (object?)random.Next(1000)));
        large = service.SortBy(large, number, new CellParams<Row>());
        var again = Column(CellDataType.Number);
        again.SortStatus = SortOrder.Descending;
        large = service.SortBy(large, again, new CellParams<Row>());
        var largeRows = Rows(large);

        var groups = new[] { 40, 3, 900, 1, 0, 17 }.Select(size => Tree(Enumerable.Range(0, size).Select(_ => (object?)random.Next(50)))).ToArray();
        foreach (var group in groups) group.Data!.IsGroup = true;
        var root = new TreeRowNode<Row> { Data = new RowNode<Row> { IsGroup = true }, Children = groups.ToList() };
        var expected = groups.Select(g => Rows(new Sorting<Row>().SortBy(Copy(g), number, new CellParams<Row>()))).ToArray();
        service.SortBy(root, number, new CellParams<Row>());
        for (var i = 0; i < groups.Length; i++)
        {
            Assert.True(expected[i].SequenceEqual(Rows(groups[i]), ReferenceEqualityComparer.Instance), $"group {i}");
            // A group of a few rows is not given the list of five thousand, which it would keep alive.
            Assert.True(groups[i].Children!.Capacity <= Math.Max(4, 2 * groups[i].Children!.Count), $"group {i} holds {groups[i].Children!.Capacity}");
        }

        Assert.True(largeRows.SequenceEqual(Rows(large), ReferenceEqualityComparer.Instance));
    }

    private sealed record Boxed(object Rank, object Sales);

    [Fact]
    public void Sorting_again_allocates_no_keys_positions_or_list()
    {
        // Values boxed once: what a sort allocates is then its own, not the column function's.
        const int rows = 50_000;
        var data = Enumerable.Range(0, rows).Select(i => new Boxed((int)((i * 7919L + 17) % rows), ((i * 7919L + 17) % rows) + 0.5)).ToArray();
        var rank = new GridColumn<Boxed> { DataField = "Rank", CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Rank };
        var sales = new GridColumn<Boxed>
        {
            DataField = "Sales", CellDataType = CellDataType.Number, IsDecimalCellDataType = true, CellDataFn = c => c.RowData!.Sales,
        };
        var tree = new TreeRowNode<Boxed>
        {
            Data = new RowNode<Boxed> { IsGroup = true },
            Children = data.Select(d => new TreeRowNode<Boxed> { Data = new RowNode<Boxed> { RowData = d }, Children = [], ColumnName = "" }).ToList(),
        };
        var service = new Sorting<Boxed>();
        var cellParams = new CellParams<Boxed>();
        InCulture("", () =>
        {
            long Sort(GridColumn<Boxed> column)
            {
                rank.SortStatus = sales.SortStatus = SortOrder.None;
                column.SortStatus = SortOrder.Ascending;
                var before = GC.GetAllocatedBytesForCurrentThread();
                tree = service.SortBy(tree, column, cellParams);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }

            // The first sorts make the buffers: keys of both kinds, the positions, the values and two lists.
            var first = Sort(rank) + Sort(sales) + Sort(rank) + Sort(sales);
            Assert.True(first > rows * 8, $"the first sorts allocated {first} bytes");
            for (var i = 0; i < 6; i++)
            {
                var allocated = Sort(i % 2 == 0 ? rank : sales);
                // Less than a byte per row; before, a sort of these rows allocated more than twenty.
                Assert.True(allocated < rows, $"sort {i} allocated {allocated} bytes");
            }

            Assert.Equal(Enumerable.Range(0, 5).Select(i => (object)(i + 0.5)), tree.Children!.Take(5).Select(c => c.Data!.RowData!.Sales));
        });
    }

    // Dnet.Blazor's grouping: one pass, a list per text of a value in a dictionary, in order of first appearance, and the rows
    // without a value last.
    private static (string? Key, RowNode<Row>[] Rows)[] ReferenceGroups(IEnumerable<RowNode<Row>> rows)
    {
        var groups = new Dictionary<string, List<RowNode<Row>>>();
        var order = new List<string>();
        var none = new List<RowNode<Row>>();
        foreach (var row in rows)
        {
            var value = row.RowData!.Value;
            if (value == null)
            {
                none.Add(row);
                continue;
            }

            var key = value.ToString()!;
            if (!groups.TryGetValue(key, out var group))
            {
                groups[key] = group = [];
                order.Add(key);
            }

            group.Add(row);
        }

        var result = order.Select(key => ((string?)key, groups[key].ToArray())).ToList();
        if (none.Count > 0) result.Add((null, none.ToArray()));
        return result.ToArray();
    }

    private static void AssertGroups((string? Key, RowNode<Row>[] Rows)[] expected, TreeRowNode<Row> tree)
    {
        Assert.Equal(expected.Select(g => g.Key), tree.Children!.Select(g => g.Value));
        for (var i = 0; i < expected.Length; i++)
        {
            var group = tree.Children![i];
            Assert.True(group.Data!.IsGroup);
            Assert.True(expected[i].Rows.SequenceEqual(Rows(group), ReferenceEqualityComparer.Instance), $"group {expected[i].Key}");
            // Each list is as long as its group.
            Assert.Equal(group.Children!.Count, group.Children.Capacity);
        }
    }

    // Values whose texts and equality differ: 0.0 and -0.0 are equal with two texts, as 1.0m and 1.00m; 1 and 1L are different with
    // one text, as true and "True"; and texts that are equal in other instances.
    private static object?[] GroupValues(Random r, int count) => Enumerable.Range(0, count).Select(_ => r.Next(24) switch
    {
        0 => null, 1 => 0.0, 2 => -0.0, 3 => 1.0m, 4 => 1.00m, 5 => 1, 6 => 1L, 7 => (short)1, 8 => true, 9 => "True", 10 => false,
        11 => 'a', 12 => "a", 13 => 2.5, 14 => (byte)7, 15 => 7u, 16 => -7, 17 => new DateTime(2024, 5, 1), 18 => DayOfWeek.Monday,
        19 => "Monday", 20 => new string("Team".ToCharArray()), 21 => "Team", 22 => "", _ => (object?)r.Next(5),
    }).ToArray();

    [Theory]
    [InlineData("")]
    [InlineData("es-ES")]
    [InlineData("sv-SE")]
    public void Grouping_makes_the_groups_of_one_pass_over_a_dictionary_of_lists(string culture) => InCulture(culture, () =>
    {
        var random = new Random(3);
        // One service for every tree: what a grouping notes does not reach the next one.
        var service = new Grouping<Row>();
        foreach (var size in new[] { 2000, 0, 1, 37, 5000, 12 })
        {
            var tree = Tree(GroupValues(random, size));
            var expected = ReferenceGroups(Rows(tree));
            var column = Column(CellDataType.Text);
            long lastId = 1000;
            tree = service.AddGroupByColumn(tree, column, [column], ref lastId, new CellParams<Row>());
            AssertGroups(expected, tree);
            Assert.Equal(Enumerable.Range(1001, expected.Length).Select(i => (long)i), tree.Children!.Select(g => g.Data!.RowNodeId));
        }
    });

    private sealed record Pair(object? First, object? Second);

    [Fact]
    public void Removing_the_first_of_two_groupings_groups_the_rows_again_as_one_pass_does()
    {
        var random = new Random(5);
        var first = new GridColumn<Pair> { DataField = "First", CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.First! };
        var second = new GridColumn<Pair> { DataField = "Second", CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Second! };
        var columns = new List<GridColumn<Pair>> { first, second };
        var tree = new TreeRowNode<Pair>
        {
            Data = new RowNode<Pair> { IsGroup = true },
            Children = Enumerable.Range(0, 3000).Select(i => new TreeRowNode<Pair>
            {
                Data = new RowNode<Pair> { RowNodeId = i + 1, RowData = new Pair("Team " + random.Next(4), random.Next(6) == 0 ? null : random.Next(7)) },
                Children = [], ColumnName = "",
            }).ToList(),
        };
        var service = new Grouping<Pair>();
        long lastId = 5000;
        var cellParams = new CellParams<Pair>();
        tree = service.AddGroupByColumn(tree, first, columns, ref lastId, cellParams);
        tree = service.AddGroupByColumn(tree, second, columns, ref lastId, cellParams);
        // The rows as the two levels list them: that is the order the remaining grouping reads them in.
        var rows = tree.Children!.SelectMany(a => a.Children!).SelectMany(b => b.Children!).Select(leaf => leaf.Data!).ToArray();
        var groups = new Dictionary<string, List<RowNode<Pair>>>();
        var order = new List<string>();
        var none = new List<RowNode<Pair>>();
        foreach (var row in rows)
        {
            if (row.RowData!.Second is not { } value) none.Add(row);
            else
            {
                var key = value.ToString()!;
                if (!groups.TryGetValue(key, out var group))
                {
                    groups[key] = group = [];
                    order.Add(key);
                }

                group.Add(row);
            }
        }

        tree = service.RemoveGroupByColumn(tree, first, columns, ref lastId, cellParams);
        Assert.Equal(order.Cast<string?>().Append(null), tree.Children!.Select(g => g.Value));
        for (var i = 0; i < order.Count; i++)
            Assert.True(groups[order[i]].SequenceEqual(tree.Children![i].Children!.Select(c => c.Data!), ReferenceEqualityComparer.Instance), order[i]);
        Assert.True(none.SequenceEqual(tree.Children![^1].Children!.Select(c => c.Data!), ReferenceEqualityComparer.Instance));
        // And without the last grouping the rows are one list again, made at its size.
        tree = service.RemoveGroupByColumn(tree, second, columns, ref lastId, cellParams);
        Assert.Equal(3000, tree.Children!.Count);
        Assert.Equal(3000, tree.Children.Capacity);
    }

    [Fact]
    public void Grouping_numbers_makes_a_text_per_value_and_lists_of_the_groups_sizes()
    {
        const int rows = 50_000;
        // Ten values, boxed once per row as a column function would.
        var values = Enumerable.Range(0, rows).Select(i => (object?)(i % 10)).ToArray();
        var column = Column(CellDataType.Number);
        var service = new Grouping<Row>();
        long lastId = 0;
        var cellParams = new CellParams<Row>();
        // The first grouping makes the service's buffer of a number per row.
        service.AddGroupByColumn(Tree(values), column, [column], ref lastId, cellParams);
        var tree = Tree(values);
        var before = GC.GetAllocatedBytesForCurrentThread();
        tree = service.AddGroupByColumn(tree, column, [column], ref lastId, cellParams);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(10, tree.Children!.Count);
        // The ten lists hold a reference per row and nothing else is made per row: before, a text per row and lists grown by
        // doubling took several times as much.
        Assert.True(allocated < rows * (IntPtr.Size + 2), $"grouping allocated {allocated} bytes");
    }
}
