using System.Globalization;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// A column's typed functions (ADR-0031): <c>IntegerDataFn</c>, <c>DecimalDataFn</c>, <c>DateDataFn</c> and <c>BooleanDataFn</c>
/// give the grid the row's value without the object <c>CellDataFn</c> makes. These cases check that such a column sorts and
/// groups as one that returns the same values through <c>CellDataFn</c>, where the two agree; that it sorts by the value itself
/// where Dnet.Blazor's text of the value does not; that an update places the changed rows by the same keys; and that reading a
/// million values allocates nothing per row.
/// </summary>
public class GridTypedDataTests
{
    private sealed record Item(long? Whole, double? Amount, DateTime? When, bool? Flag);

    private enum Kind { Whole, Amount, When, Flag }

    private static GridColumn<Item> Column(Kind kind, bool typed)
    {
        var column = kind switch
        {
            Kind.Whole => new GridColumn<Item> { DataField = "Whole", CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Whole! },
            Kind.Amount => new GridColumn<Item>
            {
                DataField = "Amount", CellDataType = CellDataType.Number, IsDecimalCellDataType = true, CellDataFn = c => c.RowData!.Amount!,
            },
            Kind.When => new GridColumn<Item> { DataField = "When", CellDataType = CellDataType.Date, CellDataFn = c => c.RowData!.When! },
            _ => new GridColumn<Item> { DataField = "Flag", CellDataType = CellDataType.Boolean, CellDataFn = c => c.RowData!.Flag! },
        };
        if (!typed) return column;
        switch (kind)
        {
            case Kind.Whole: column.IntegerDataFn = item => item.Whole; break;
            case Kind.Amount: column.DecimalDataFn = item => item.Amount; break;
            case Kind.When: column.DateDataFn = item => item.When; break;
            default: column.BooleanDataFn = item => item.Flag; break;
        }

        return column;
    }

    private static TreeRowNode<Item> Tree(IEnumerable<Item> items)
    {
        var id = 0;
        return new TreeRowNode<Item>
        {
            Data = new RowNode<Item> { IsGroup = true, Show = true, AdvShow = true, Expanded = true },
            Children = items.Select(item => new TreeRowNode<Item>
            {
                Data = new RowNode<Item> { RowNodeId = ++id, RowData = item, Show = true, AdvShow = true, Expanded = true },
                Children = [], ColumnName = "",
            }).ToList(),
        };
    }

    private static Item[] Sorted(IEnumerable<Item> items, GridColumn<Item> column, SortOrder order)
    {
        column.SortStatus = order;
        return new Sorting<Item>().SortBy(Tree(items), column, new CellParams<Item>()).Children!.Select(c => c.Data!.RowData!).ToArray();
    }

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

    // Values both ways of reading order alike: integers, doubles with one decimal, dates to the second, booleans, and rows
    // without a value. Few distinct values, so the order of equal rows shows that the keys are the same.
    private static Item[] Items(int seed, int count)
    {
        var r = new Random(seed);
        return Enumerable.Range(0, count).Select(_ => new Item(
            r.Next(15) == 0 ? null : r.Next(-40, 40),
            r.Next(15) == 0 ? null : Math.Round(r.NextDouble() * 60 - 30, 1),
            r.Next(15) == 0 ? null : new DateTime(2024, 5, 1).AddSeconds(r.Next(0, 200) * 3600),
            r.Next(6) == 0 ? null : r.Next(2) == 0)).ToArray();
    }

    [Theory]
    [InlineData("")]
    [InlineData("en-US")]
    public void A_typed_column_orders_the_rows_as_the_same_values_read_through_CellDataFn(string culture) => InCulture(culture, () =>
    {
        var items = Items(1, 3000);
        foreach (var kind in Enum.GetValues<Kind>())
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var expected = Sorted(items, Column(kind, typed: false), order);
            var actual = Sorted(items, Column(kind, typed: true), order);
            Assert.True(expected.SequenceEqual(actual, ReferenceEqualityComparer.Instance), $"{kind} {order}");
        }
    });

    [Fact]
    public void A_typed_column_sorts_by_the_value_where_the_values_text_does_not()
    {
        // Sweden writes -5 with another minus sign, which the invariant parse of Dnet.Blazor's sort does not read: the negative
        // numbers came first, in no order. A typed column sorts them by their value.
        InCulture("sv-SE", () =>
        {
            var numbers = new long?[] { 3, -5, null, 12, -40, 0, -1 }.Select(n => new Item(n, null, null, null)).ToArray();
            Assert.Equal([null, -40, -5, -1, 0, 3, 12], Sorted(numbers, Column(Kind.Whole, typed: true), SortOrder.Ascending).Select(i => i.Whole));
            Assert.Equal([12, 3, 0, -1, -5, -40, null], Sorted(numbers, Column(Kind.Whole, typed: true), SortOrder.Descending).Select(i => i.Whole));
        });

        // Spain writes 13/5/2024, which the invariant parse does not read either, and no text holds a fraction of a second.
        InCulture("es-ES", () =>
        {
            var start = new DateTime(2024, 5, 13, 10, 0, 0);
            var dates = new DateTime?[] { start.AddDays(20), start.AddTicks(2), null, start.AddTicks(1), start, start.AddDays(-400) }
                .Select(d => new Item(null, null, d, null)).ToArray();
            Assert.Equal([null, start.AddDays(-400), start, start.AddTicks(1), start.AddTicks(2), start.AddDays(20)],
                Sorted(dates, Column(Kind.When, typed: true), SortOrder.Ascending).Select(i => i.When));
        });

        // A double beyond decimal's range has no decimal to sort by, and one that is not a number has none at all: the first
        // sorts by its value, the second as a row without a value.
        var amounts = new double?[] { 1e30, 2.5, double.NaN, -1e40, null, double.PositiveInfinity, 1e-20, -0.5 }
            .Select(a => new Item(null, a, null, null)).ToArray();
        var ascending = Sorted(amounts, Column(Kind.Amount, typed: true), SortOrder.Ascending).Select(i => i.Amount).ToArray();
        Assert.Equal([-1e40, -0.5, 1e-20, 2.5, 1e30, double.PositiveInfinity], ascending.Skip(2));
        Assert.All(ascending.Take(2), a => Assert.True(a is null || double.IsNaN(a.Value)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("es-ES")]
    public void An_update_places_the_changed_rows_of_a_typed_column_where_a_full_sort_does(string culture) => InCulture(culture, () =>
    {
        var random = new Random(20261218);
        foreach (var kind in Enum.GetValues<Kind>())
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var items = Items(random.Next(), 400);
            var tree = Tree(items);
            var source = tree.Children!.ToList();
            var column = Column(kind, typed: true);
            column.SortStatus = order;
            var sorting = new Sorting<Item>();
            sorting.SortBy(tree, column, new CellParams<Item>());
            for (var batch = 0; batch < 4; batch++)
            {
                var replacements = Items(random.Next(), 15);
                var changed = new List<TreeRowNode<Item>>();
                var next = new List<Item>();
                for (var c = 0; c < replacements.Length; c++)
                {
                    var index = random.Next(items.Length);
                    if (changed.Contains(source[index])) continue;
                    items[index] = replacements[c];
                    changed.Add(source[index]);
                    next.Add(replacements[c]);
                }

                // With the old positions on even batches (the chunked merge), without on odd ones (the linear merge).
                var positions = batch % 2 == 0 ? sorting.CaptureOldPositions(tree, column, new CellParams<Item>(), changed) : null;
                if (batch % 2 == 0) Assert.NotNull(positions);
                for (var c = 0; c < changed.Count; c++) changed[c].Data!.RowData = next[c];
                Assert.True(sorting.TryResortChanged(tree, column, new CellParams<Item>(), changed, positions, null, null), $"{kind} {order} batch {batch}");

                // The same keys in the same order as a new sort of the same rows; rows with equal keys may be in another order.
                object? Key(Item item) => kind switch { Kind.Whole => item.Whole, Kind.Amount => item.Amount, Kind.When => item.When, _ => item.Flag == true };
                var expected = Sorted(items, Column(kind, typed: true), order).Select(Key);
                Assert.Equal(expected, tree.Children!.Select(c => Key(c.Data!.RowData!)));
                Assert.Equal(items.Length, tree.Children!.Select(c => c.Data!.RowNodeId).Distinct().Count());
            }
        }
    });

    private sealed record Plain(int Rank, double Sales, int Age);

    [Fact]
    public void A_typed_column_sorts_and_groups_a_row_s_number_without_an_object_for_it()
    {
        const int rows = 50_000;
        var data = Enumerable.Range(0, rows).Select(i => new Plain((int)((i * 7919L + 17) % rows), ((i * 7919L + 17) % rows) + 0.5, 18 + i % 75)).ToArray();
        TreeRowNode<Plain> NewTree() => new()
        {
            Data = new RowNode<Plain> { IsGroup = true },
            Children = data.Select(d => new TreeRowNode<Plain> { Data = new RowNode<Plain> { RowData = d }, Children = [], ColumnName = "" }).ToList(),
        };
        GridColumn<Plain> Rank(bool typed) => new()
        {
            DataField = "Rank", CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Rank, IntegerDataFn = typed ? p => p.Rank : null,
        };
        GridColumn<Plain> Sales(bool typed) => new()
        {
            DataField = "Sales", CellDataType = CellDataType.Number, IsDecimalCellDataType = true, CellDataFn = c => c.RowData!.Sales,
            DecimalDataFn = typed ? p => p.Sales : null,
        };
        GridColumn<Plain> Age(bool typed) => new() { DataField = "Age", CellDataFn = c => c.RowData!.Age, IntegerDataFn = typed ? p => p.Age : null };

        InCulture("", () =>
        {
            long SortsAllocate(bool typed)
            {
                var tree = NewTree();
                var service = new Sorting<Plain>();
                var cellParams = new CellParams<Plain>();
                var rank = Rank(typed);
                var sales = Sales(typed);
                long last = 0;
                // The first sorts make the service's buffers; the last two are measured.
                for (var i = 0; i < 6; i++)
                {
                    var column = i % 2 == 0 ? rank : sales;
                    rank.SortStatus = sales.SortStatus = SortOrder.None;
                    column.SortStatus = SortOrder.Ascending;
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    tree = service.SortBy(tree, column, cellParams);
                    if (i >= 4) last += GC.GetAllocatedBytesForCurrentThread() - before;
                }

                Assert.Equal(Enumerable.Range(0, 5).Select(i => i + 0.5), tree.Children!.Take(5).Select(c => c.Data!.RowData!.Sales));
                return last;
            }

            // Through CellDataFn each of the two sorts makes an object per row; the typed functions make none.
            Assert.True(SortsAllocate(typed: false) > 2 * rows * 16, "CellDataFn no longer boxes: this case measures nothing.");
            var typedSorts = SortsAllocate(typed: true);
            Assert.True(typedSorts < rows, $"two typed sorts allocated {typedSorts} bytes");

            long GroupingAllocates(bool typed)
            {
                var service = new Grouping<Plain>();
                long lastId = 0;
                var cellParams = new CellParams<Plain>();
                var column = Age(typed);
                service.AddGroupByColumn(NewTree(), column, [column], ref lastId, cellParams);
                var tree = NewTree();
                column = Age(typed);
                var before = GC.GetAllocatedBytesForCurrentThread();
                tree = service.AddGroupByColumn(tree, column, [column], ref lastId, cellParams);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.Equal(75, tree.Children!.Count);
                return allocated;
            }

            // The groups' lists hold a reference per row; the object per row is what the typed function saves.
            var untypedGrouping = GroupingAllocates(typed: false);
            var typedGrouping = GroupingAllocates(typed: true);
            Assert.True(typedGrouping < rows * (IntPtr.Size + 2), $"typed grouping allocated {typedGrouping} bytes");
            Assert.True(untypedGrouping - typedGrouping > rows * 16, $"grouping through CellDataFn allocated {untypedGrouping} bytes, typed {typedGrouping}");
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("es-ES")]
    [InlineData("sv-SE")]
    public void A_typed_column_makes_the_groups_of_the_same_values_read_through_CellDataFn(string culture) => InCulture(culture, () =>
    {
        // Values whose texts decide the groups: 0.0 and -0.0, a number that is none, dates that differ within a second (one
        // text, one group), negative numbers, and rows without a value.
        var r = new Random(9);
        var start = new DateTime(2024, 5, 13, 10, 0, 0);
        var amounts = new double?[] { 0.0, -0.0, double.NaN, 2.5, -2.5, 1e30, null, 0.1 + 0.2, 0.3 };
        var items = Enumerable.Range(0, 2500).Select(_ => new Item(
            r.Next(12) == 0 ? null : r.Next(-6, 6),
            amounts[r.Next(amounts.Length)],
            r.Next(12) == 0 ? null : start.AddSeconds(r.Next(4)).AddTicks(r.Next(3)),
            r.Next(5) == 0 ? null : r.Next(2) == 0)).ToArray();
        // One service for the typed groupings, as a grid has: what one notes does not reach the next.
        var service = new Grouping<Item>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            long expectedId = 100, actualId = 100;
            var untyped = Column(kind, typed: false);
            var typed = Column(kind, typed: true);
            var expected = new Grouping<Item>().AddGroupByColumn(Tree(items), untyped, [untyped], ref expectedId, new CellParams<Item>());
            var actual = service.AddGroupByColumn(Tree(items), typed, [typed], ref actualId, new CellParams<Item>());
            Assert.Equal(expected.Children!.Select(g => g.Value), actual.Children!.Select(g => g.Value));
            Assert.Equal(expectedId, actualId);
            for (var g = 0; g < expected.Children!.Count; g++)
            {
                Assert.True(expected.Children[g].Children!.Select(c => c.Data!.RowData!)
                    .SequenceEqual(actual.Children![g].Children!.Select(c => c.Data!.RowData!), ReferenceEqualityComparer.Instance), $"{kind} group {expected.Children[g].Value}");
            }

            // And the text an update compares to see whether a row changed groups is the group's.
            var cellParams = new CellParams<Item> { RowData = items[0] };
            Assert.Equal(untyped.GroupKey(cellParams), typed.GroupKey(cellParams));
        }
    });

    [Fact]
    public void A_copy_of_a_column_keeps_its_typed_functions_and_a_column_without_them_reads_CellDataFn()
    {
        foreach (var kind in Enum.GetValues<Kind>())
        {
            var column = Column(kind, typed: true);
            var copy = new GridColumn<Item>(column);
            Assert.Same(column.IntegerDataFn, copy.IntegerDataFn);
            Assert.Same(column.DecimalDataFn, copy.DecimalDataFn);
            Assert.Same(column.DateDataFn, copy.DateDataFn);
            Assert.Same(column.BooleanDataFn, copy.BooleanDataFn);
            Assert.True(copy.HasTypedData);
            Assert.False(Column(kind, typed: false).HasTypedData);
            // A row without data has no value, and the function is not called for it.
            Assert.False(copy.TypedHasValue(null));
        }
    }
}
