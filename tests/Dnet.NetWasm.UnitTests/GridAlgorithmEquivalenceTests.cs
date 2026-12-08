using System.Globalization;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// The filtering, sorting and grouping services skip work Dnet.Blazor does per row (texts of numbers, lowered texts, a value cache).
/// These cases compare them with Dnet.Blazor's algorithm, written out here, on values where a shortcut could differ: non-ASCII text,
/// integers of every width, negative numbers in a culture that writes another minus sign, out-of-range longs, decimals, doubles at
/// the edges of decimal's range and nulls. The advanced number filter compares decimal numbers where Dnet.Blazor parsed integers
/// (compatibility.md): its reference here is that rule.
/// </summary>
public class GridAlgorithmEquivalenceTests
{
    private sealed record Row(object? Value);

    private static readonly object?[] Values =
    [
        "Árbol", "árbol", "ARBOL", "arbol", "Straße", "STRASSE", "İstanbul", "istanbul", "Kelvin", "kelvin", "Río", "", null,
        0, 7, 12, 120, -12, -7, int.MaxValue, int.MinValue, (short)-3, (short)300, (byte)9, (sbyte)-9, (ushort)65000, 4000000000u, 15u,
        12L, -12L, 3000000000L, -3000000000L, 1.5m, -1.5m, 12m, 2.25, -0.5f, true, false, "12", "-12", "1,5", "1.5", "2024-05-01",
        // Doubles and floats: decimal salaries, a sum that is not its terms' text, negative zero, the edges of the exact decimal range
        // (1e-10 to 2^96), values beyond it and values with no decimal.
        133805.55, 115000.5, 115000.0, 114999.99999999999, 0.1, 0.1 + 0.2, 0.3, -0.0, 1e-10, 9.999999999999999e-11, 1e-30,
        double.Epsilon, 7.922816251426433E+28, 7.922816251426434E+28, 1e30, double.MaxValue, double.NaN, double.PositiveInfinity,
        double.NegativeInfinity, 0.1f, 115000.5f, -2.5e-11f, float.NaN, 115000.50m, long.MaxValue, ulong.MaxValue, "115000.25", " 7 ",
    ];

    public static TheoryData<string> Cultures => new() { "", "en-US", "es-ES", "sv-SE" };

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

    // Dnet.Blazor's AdvancedFiltering.EvaluateFilterPart.
    private static bool ReferencePart(object? cellValue, string filterValue, FilterOperator op, CellDataType type)
    {
        if (cellValue == null) return false;
        var cellData = cellValue.ToString();
        if (string.IsNullOrEmpty(cellData)) return false;
        switch (type)
        {
            case CellDataType.Text:
                var cell = cellData.ToLowerInvariant();
                var value = filterValue.ToLowerInvariant();
                return op switch
                {
                    FilterOperator.Contains => cell.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0,
                    FilterOperator.Equals => string.Equals(cell, value, StringComparison.OrdinalIgnoreCase),
                    FilterOperator.NotContains => cell.IndexOf(value, StringComparison.OrdinalIgnoreCase) < 0,
                    FilterOperator.NotEquals => !string.Equals(cell, value, StringComparison.OrdinalIgnoreCase),
                    FilterOperator.StartsWith => cell.StartsWith(value, StringComparison.OrdinalIgnoreCase),
                    FilterOperator.EndsWith => cell.EndsWith(value, StringComparison.OrdinalIgnoreCase),
                    _ => true,
                };
            case CellDataType.Number:
                // The port's rule: a number's invariant text read as a decimal, any other cell's text as an invariant integer or decimal.
                const NumberStyles styles = NumberStyles.Integer | NumberStyles.AllowDecimalPoint;
                var isNumber = cellValue is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;
                if (!(isNumber
                        ? decimal.TryParse(Convert.ToString(cellValue, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var cellNumber)
                        : decimal.TryParse(cellData, styles, CultureInfo.InvariantCulture, out cellNumber)) ||
                    !decimal.TryParse(filterValue, styles, CultureInfo.InvariantCulture, out var filterNumber))
                    return false;
                return op switch
                {
                    FilterOperator.Equals => cellNumber == filterNumber,
                    FilterOperator.NotEquals => cellNumber != filterNumber,
                    FilterOperator.GreaterThan => cellNumber > filterNumber,
                    FilterOperator.LessThan => cellNumber < filterNumber,
                    FilterOperator.GreaterThanOrEqual => cellNumber >= filterNumber,
                    FilterOperator.LessThanOrEqual => cellNumber <= filterNumber,
                    _ => true,
                };
            case CellDataType.Boolean:
                return cellData.IndexOf(filterValue, StringComparison.OrdinalIgnoreCase) >= 0;
            default:
                return true;
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Advanced_filters_select_the_rows_of_Dnet_Blazors_algorithm(string culture) => InCulture(culture, () =>
    {
        var textValues = new[] { "árb", "ÁRBOL", "strasse", "İ", "i", "k", "K", "río", "12", "-12", "x" };
        var numberValues = new[]
        {
            "12", "-12", "0", "-7", "300", "3000000000", "1.5", "abc", "115000", "115000.5", "115000.50", "0.3", "0.1",
            "0.10000000000000001", "0.30000000000000004", "12.0", "-0.5", "-0.000000000025", "0.0000000001", "1e3", "1,5",
            "79228162514264330000000000000", "18446744073709551615",
        };
        var operators = Enum.GetValues<FilterOperator>().Where(o => o != FilterOperator.None).ToArray();
        foreach (var (type, filterValues) in new[] { (CellDataType.Text, textValues), (CellDataType.Number, numberValues), (CellDataType.Boolean, new[] { "tr", "FALSE" }) })
        foreach (var op in operators)
        foreach (var filterValue in filterValues)
        foreach (var condition in new[] { FilterCondition.None, FilterCondition.And, FilterCondition.Or })
        {
            var column = Column(type);
            var tree = Tree(Values);
            var model = new AdvancedFilterModel
            {
                Column = "Value", Type = type, Operator = op, Value = filterValue, Condition = condition,
                AdditionalOperator = condition == FilterCondition.None ? FilterOperator.None : FilterOperator.NotEquals, AdditionalValue = "-7",
            };
            new AdvancedFiltering<Row>().FilterBy(tree, [model], [column], new CellParams<Row>());
            foreach (var child in tree.Children!)
            {
                var value = child.Data!.RowData!.Value;
                var first = ReferencePart(value, filterValue, op, type);
                var second = model.AdditionalOperator == FilterOperator.None || ReferencePart(value, "-7", FilterOperator.NotEquals, type);
                var expected = condition switch
                {
                    FilterCondition.None => first,
                    FilterCondition.And => first && second,
                    _ => first || second,
                };
                Assert.True(expected == child.Data.AdvShow, $"{type} {op} '{filterValue}' {condition} on {value ?? "null"} ({value?.GetType().Name}): expected {expected}");
            }
        }
    });

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Simple_filters_select_the_rows_of_Dnet_Blazors_algorithm(string culture) => InCulture(culture, () =>
    {
        foreach (var filterValue in new[] { "1", "12", "-12", "−12", "3000", "0", "5", "a" })
        {
            var tree = Tree(Values);
            new Filtering<Row>().FilterBy(tree, [new FilterModel { Filter = filterValue, DataDield = "Value", Type = CellDataType.Number }], [Column(CellDataType.Number)],
                new CellParams<Row>());
            foreach (var child in tree.Children!)
            {
                var value = child.Data!.RowData!.Value;
                // Dnet.Blazor's Filtering.EvaluateFilter: the cell's text contains the filter, ignoring case.
                var text = value?.ToString();
                var expected = !string.IsNullOrEmpty(text) && text!.IndexOf(filterValue, StringComparison.OrdinalIgnoreCase) >= 0;
                Assert.True(expected == child.Data.Show, $"'{filterValue}' on {value ?? "null"} ({value?.GetType().Name}): expected {expected}");
            }
        }
    });

    private readonly struct ReferenceSortItem<T>(T value, int position, int sortOrder) : IComparable<ReferenceSortItem<T>> where T : IComparable<T>
    {
        public T Value { get; } = value;

        public int Position { get; } = position;

        public int CompareTo(ReferenceSortItem<T> other) => Value.CompareTo(other.Value) * sortOrder;
    }

    // Dnet.Blazor's Sorting.SortByType with the text-parsing value functions: the positions it leaves the rows in. Equal values in
    // another order are another order of rows.
    private static int[] ReferencePositions<T>(object?[] values, int sortOrder, Func<object, T> parse, T defaultValue) where T : IComparable<T>
    {
        var items = values.Select((v, i) => new ReferenceSortItem<T>(v == null ? defaultValue : parse(v), i, sortOrder)).ToArray();
        Array.Sort(items);
        return items.Select(item => item.Position).ToArray();
    }

    private static int[] SortedPositions(object?[] values, GridColumn<Row> column)
    {
        var tree = Tree(values);
        var positions = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < tree.Children!.Count; i++) positions[tree.Children[i].Data!] = i;
        tree = new Sorting<Row>().SortBy(tree, column, new CellParams<Row>());
        return tree.Children!.Select(c => positions[c.Data!]).ToArray();
    }

    private static long ReferenceLong(object data) =>
        long.TryParse(data.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : long.MinValue;

    private static decimal ReferenceDecimal(object data)
    {
        var text = data.ToString();
        if (string.IsNullOrWhiteSpace(text)) return decimal.MinValue;
        return decimal.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : decimal.MinValue;
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Number_sorts_order_rows_as_Dnet_Blazors_algorithm(string culture) => InCulture(culture, () =>
    {
        var numbers = Values.Where(v => v is not string && v is not bool).ToArray();
        foreach (var isDecimal in new[] { false, true })
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var column = Column(CellDataType.Number, isDecimal);
            column.SortStatus = order;
            var sortOrder = order == SortOrder.Descending ? -1 : 1;
            var expected = isDecimal
                ? ReferencePositions(numbers, sortOrder, ReferenceDecimal, decimal.MinValue)
                : ReferencePositions(numbers, sortOrder, ReferenceLong, long.MinValue);
            Assert.Equal(expected, SortedPositions(numbers, column));
        }
    });

    // Many equal values: Array.Sort is unstable, so the order of equal rows shows whether each comparison had Dnet.Blazor's result.
    private static object?[] Salaries(int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, 20000).Select(i => (object?)(i % 97 == 0 ? null
            : i % 89 == 0 ? (i % 2 == 0 ? -0.0 : 0.0)
            : i % 3 == 0 ? Math.Round(random.NextDouble() * 2000 - 500, 1)
            : i % 3 == 1 ? 40000 + random.Next(0, 300) * 0.25
            : (1 + random.NextDouble()) * Math.Pow(10, random.Next(-10, 27)))).ToArray();
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Decimal_sorts_of_doubles_order_rows_as_Dnet_Blazors_algorithm(string culture) => InCulture(culture, () =>
    {
        // Doubles in decimal's exact range sort by the doubles where the culture's text parses; one double outside it, or a value of
        // another type, sorts the column by the decimals.
        foreach (var extra in new object?[] { null, 1e-30, 1e30, double.NaN, 3m, "7" })
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var values = Salaries(20261208).ToList();
            if (extra is not null) values.Insert(values.Count / 2, extra);
            var column = Column(CellDataType.Number, isDecimal: true);
            column.SortStatus = order;
            var expected = ReferencePositions(values.ToArray(), order == SortOrder.Descending ? -1 : 1, ReferenceDecimal, decimal.MinValue);
            Assert.Equal(expected, SortedPositions(values.ToArray(), column));
        }
    });

    private static DateTime ReferenceDate(object data)
    {
        var text = data.ToString();
        if (string.IsNullOrWhiteSpace(text)) return DateTime.MinValue;
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result) ? result : DateTime.MinValue;
    }

    private static bool ReferenceBoolean(object data)
    {
        var text = data.ToString();
        return !string.IsNullOrWhiteSpace(text) && bool.TryParse(text, out var result) && result;
    }

    // Random, sorted, reversed and organ-pipe orders of values with many equal keys: a step of the sort that differs from Dnet.Blazor's
    // leaves equal rows in another order.
    private static IEnumerable<object?[]> Orders(Func<Random, object?> value)
    {
        var random = new Random(20261209);
        var values = Enumerable.Range(0, 5000).Select(_ => value(random)).ToArray();
        yield return values;
        var keyed = values.Select((v, i) => (Key: v?.ToString() ?? "", Index: i)).OrderBy(e => e.Key, StringComparer.Ordinal).ThenBy(e => e.Index)
            .Select(e => values[e.Index]).ToArray();
        yield return keyed;
        yield return keyed.Reverse().ToArray();
        yield return keyed.Where((_, i) => i % 2 == 0).Concat(keyed.Where((_, i) => i % 2 == 1).Reverse()).ToArray();
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Every_sort_orders_equal_rows_as_Dnet_Blazors_algorithm(string culture) => InCulture(culture, () =>
    {
        var texts = new[] { "a", "A", "á", "b", "B", "ab", "Ab", "", "z", "Ñ", "n", "10", "9" };
        var cases = new (CellDataType Type, bool IsDecimal, Func<Random, object?> Value, Func<object?[], int, int[]> Expected)[]
        {
            (CellDataType.Number, false, r => r.Next(12) switch
                {
                    0 => null, 1 => (long)r.Next(-5, 5), 2 => r.Next(5).ToString(CultureInfo.InvariantCulture), 3 => 1.5, _ => r.Next(-20, 20),
                },
                (v, o) => ReferencePositions(v, o, ReferenceLong, long.MinValue)),
            (CellDataType.Number, true, r => r.Next(12) switch { 0 => null, 1 => r.Next(-5, 5) / 4m, 2 => "1,5", 3 => r.Next(5), _ => r.Next(-20, 20) / 2.0 },
                (v, o) => ReferencePositions(v, o, ReferenceDecimal, decimal.MinValue)),
            (CellDataType.Number, true, r => r.Next(12) == 0 ? null : r.Next(3) == 0 ? -0.0 : Math.Round(r.NextDouble() * 40 - 20, 1),
                (v, o) => ReferencePositions(v, o, ReferenceDecimal, decimal.MinValue)),
            (CellDataType.Text, false, r => r.Next(15) == 0 ? null : texts[r.Next(texts.Length)],
                (v, o) => ReferencePositions(v, o, d => d.ToString() ?? string.Empty, string.Empty)),
            (CellDataType.Date, false, r => r.Next(10) switch
                {
                    0 => null, 1 => "not a date", 2 => "2024-05-0" + r.Next(1, 4).ToString(CultureInfo.InvariantCulture),
                    _ => new DateTime(2024, 5, r.Next(1, 6), r.Next(2), 0, 0),
                },
                (v, o) => ReferencePositions(v, o, ReferenceDate, DateTime.MinValue)),
            (CellDataType.Boolean, false, r => r.Next(5) switch { 0 => null, 1 => "True", 2 => "x", 3 => false, _ => true },
                (v, o) => ReferencePositions(v, o, ReferenceBoolean, false)),
        };
        foreach (var (type, isDecimal, value, expected) in cases)
        foreach (var values in Orders(value))
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var column = Column(type, isDecimal);
            column.SortStatus = order;
            Assert.True(expected(values, order == SortOrder.Descending ? -1 : 1).SequenceEqual(SortedPositions(values, column)),
                $"{type} decimal={isDecimal} {order}");
        }
    });

    [Fact]
    public void An_advanced_number_filter_compares_decimal_salaries()
    {
        // The Infinite Table benchmark's filter, salary >= 115000: Dnet.Blazor's integer parse hid every decimal salary.
        var salaries = new object?[] { 133805.55, 114999.99, 115000.0, 124979.0, 115000.5m, "115000.25", 3000000000L, 114999, null };
        var tree = Tree(salaries);
        var model = new AdvancedFilterModel
        {
            Column = "Value", Type = CellDataType.Number, Operator = FilterOperator.GreaterThanOrEqual, Value = "115000",
            AdditionalOperator = FilterOperator.None,
        };
        new AdvancedFiltering<Row>().FilterBy(tree, [model], [Column(CellDataType.Number, isDecimal: true)], new CellParams<Row>());
        Assert.Equal([true, false, true, true, true, true, true, false, false], tree.Children!.Select(c => c.Data!.AdvShow));
        model.Value = "115000.5";
        new AdvancedFiltering<Row>().FilterBy(tree, [model], [Column(CellDataType.Number, isDecimal: true)], new CellParams<Row>());
        Assert.Equal([true, false, false, true, true, false, true, false, false], tree.Children!.Select(c => c.Data!.AdvShow));
    }

    [Fact]
    public void Grouping_makes_Dnet_Blazors_groups_in_order_of_first_appearance_with_the_empty_group_last()
    {
        var values = new object?[] { "b", 1, null, "a", "b", 1L, "1", null, "a" };
        var column = Column(CellDataType.Text);
        long lastId = 100;
        var tree = new Grouping<Row>().AddGroupByColumn(Tree(values), column, [column], ref lastId, new CellParams<Row>());
        Assert.Equal(["b", "1", "a", null], tree.Children!.Select(g => g.Value));
        Assert.Equal([2, 3, 2, 2], tree.Children!.Select(g => g.Children!.Count));
        Assert.All(tree.Children!, g => Assert.True(g.Data!.IsGroup));
        Assert.Equal([101L, 102L, 103L, 104L], tree.Children!.Select(g => g.Data!.RowNodeId));
    }

    [Fact]
    public void Grouping_reads_each_row_s_own_value_when_row_hash_codes_collide()
    {
        // Dnet.Blazor caches values by the row data's hash code: rows whose hash codes collide got the first one's group.
        var rows = new[] { new Colliding("x"), new Colliding("y"), new Colliding("x") };
        var column = new GridColumn<Colliding> { DataField = "Value", CellDataType = CellDataType.Text, CellDataFn = c => c.RowData!.Value };
        var tree = new TreeRowNode<Colliding>
        {
            Data = new RowNode<Colliding> { IsGroup = true, Expanded = true },
            Children = rows.Select(r => new TreeRowNode<Colliding> { Data = new RowNode<Colliding> { RowData = r }, Children = [], ColumnName = "" }).ToList(),
        };
        long lastId = 0;
        new Grouping<Colliding>().AddGroupByColumn(tree, column, [column], ref lastId, new CellParams<Colliding>());
        Assert.Equal(["x", "y"], tree.Children!.Select(g => g.Value));
        Assert.Equal([2, 1], tree.Children!.Select(g => g.Children!.Count));
    }

    private static GridColumn<Row> CountingColumn(string field, Func<Row, object?> value, Action read) => new()
    {
        DataField = field, HeaderName = field, CellDataType = CellDataType.Text, CellDataFn = c => { read(); return value(c.RowData!)!; },
    };

    private static bool[] Shown(TreeRowNode<Row> tree) => tree.Children!.Select(c => c.Data!.Show).ToArray();

    [Fact]
    public void Typing_more_of_a_filter_tests_only_the_rows_that_passed_and_gives_the_full_pass_result()
    {
        var values = Enumerable.Range(0, 2000).Select(i => (object?)((i % 7) switch
        {
            0 => "Match " + i,
            1 => "MATCHING " + i,
            2 => "Árbol " + i,
            3 => null,
            4 => "",
            5 => "match" + (i % 13),
            _ => "Person " + i,
        })).ToArray();
        var reads = 0;
        var column = CountingColumn("Value", r => r.Value, () => reads++);
        var other = CountingColumn("Other", r => r.Value is string s && s.Length > 0 ? s[^1].ToString() : null, () => reads++);
        var columns = new List<GridColumn<Row>> { column, other };
        var tree = Tree(values);
        var filtering = new Filtering<Row>();

        bool[] Apply(params (string Field, string Filter)[] filters)
        {
            reads = 0;
            filtering.FilterBy(tree, filters.Select(f => new FilterModel { Filter = f.Filter, DataDield = f.Field, Type = CellDataType.Text }).ToList(),
                columns, new CellParams<Row>());
            return Shown(tree);
        }

        bool[] Fresh(params (string Field, string Filter)[] filters)
        {
            var fresh = Tree(values);
            new Filtering<Row>().FilterBy(fresh, filters.Select(f => new FilterModel { Filter = f.Filter, DataDield = f.Field, Type = CellDataType.Text }).ToList(),
                columns, new CellParams<Row>());
            return Shown(fresh);
        }

        Assert.Equal(Fresh(("Value", "ma")), Apply(("Value", "ma")));
        Assert.Equal(values.Length, reads);
        var passed = Shown(tree).Count(shown => shown);

        // More text in the same column: the kept texts of the rows that passed are searched, and no row is read again.
        Assert.Equal(Fresh(("Value", "MATCH")), Apply(("Value", "MATCH")));
        Assert.Equal(0, reads);
        Assert.Equal(Fresh(("Value", "MATCHI")), Apply(("Value", "MATCHI")));
        Assert.Equal(0, reads);
        Assert.Equal(Fresh(("Value", "MATCH")), Apply(("Value", "MATCH")));
        Assert.True(reads >= values.Length);
        passed = Shown(tree).Count(shown => shown);

        // Another column's filter is stricter too: each remaining row is read once per filter, the others not at all.
        Assert.Equal(Fresh(("Value", "match"), ("Other", "1")), Apply(("Value", "match"), ("Other", "1")));
        Assert.InRange(reads, passed, 2 * passed);

        // Less text is not stricter: every row is tested again.
        Assert.Equal(Fresh(("Value", "mat")), Apply(("Value", "mat")));
        Assert.True(reads >= values.Length);

        // Another text that does not contain the last one is not stricter either.
        Assert.Equal(Fresh(("Value", "árbol")), Apply(("Value", "árbol")));
        Assert.True(reads >= values.Length);

        // No filter shows every row, and the next filter tests every row.
        Assert.All(Apply(), Assert.True);
        Assert.Equal(Fresh(("Value", "match 1")), Apply(("Value", "match 1")));
        Assert.True(reads >= values.Length);
    }

    [Fact]
    public void A_filter_after_grouping_or_on_another_tree_tests_every_row()
    {
        var values = Enumerable.Range(0, 300).Select(i => (object?)((i % 3) switch { 0 => "Match " + i, 1 => "Other " + i, _ => "Matching " + i })).ToArray();
        var reads = 0;
        var column = CountingColumn("Value", r => r.Value, () => reads++);
        var columns = new List<GridColumn<Row>> { column };
        var filtering = new Filtering<Row>();
        List<FilterModel> Filter(string text) => [new FilterModel { Filter = text, DataDield = "Value", Type = CellDataType.Text }];

        var tree = Tree(values);
        filtering.FilterBy(tree, Filter("match"), columns, new CellParams<Row>());
        var other = Tree(values);
        reads = 0;
        filtering.FilterBy(other, Filter("matchi"), columns, new CellParams<Row>());
        Assert.Equal(values.Length, reads);

        // Grouped rows: groups are filtered recursively and get their state; nothing is remembered.
        var grouping = CountingColumn("Group", r => ((string)r.Value!)[..5], () => { });
        long lastId = 1000;
        new Grouping<Row>().AddGroupByColumn(other, grouping, [grouping], ref lastId, new CellParams<Row>());
        reads = 0;
        filtering.FilterBy(other, Filter("matchin"), columns, new CellParams<Row>());
        Assert.Equal(values.Length, reads);
        Assert.Equal(["Match", "Other"], other.Children!.Select(g => g.Value));
        // "Match…" keeps its "Matching…" rows; no "Other…" row matches.
        Assert.Equal([true, false], other.Children!.Select(g => g.Data!.Show));
        Assert.Equal(values.Length / 3, other.Children![0].Children!.Count(c => c.Data!.Show));
        reads = 0;
        filtering.FilterBy(other, Filter("matching"), columns, new CellParams<Row>());
        Assert.Equal(values.Length, reads);
    }

    [Fact]
    public void The_ascii_search_finds_what_IndexOf_ignoring_case_finds()
    {
        const string alphabet = "aAbBzZ09 @`[{^_-.mMsSkKiI\u00e9\u0130\u0131\u017f\u212a\u00df";
        var random = new Random(20261208);
        string Text(int max)
        {
            var chars = new char[random.Next(0, max)];
            for (var i = 0; i < chars.Length; i++) chars[i] = alphabet[random.Next(alphabet.Length)];
            return new string(chars);
        }

        for (var n = 0; n < 20000; n++)
        {
            var text = n % 3 == 0 ? Text(12).Replace('\u00e9', 'e') : Text(12);
            var value = Text(4);
            if (value.Length == 0) continue;
            var expected = text.IndexOf(value, StringComparison.OrdinalIgnoreCase);
            Assert.True(expected == TextSearch.IndexOfIgnoreCase(text, value, TextSearch.AsciiUpper(value)), $"'{text}' / '{value}'");
        }

        Assert.Equal(6, TextSearch.IndexOfIgnoreCase("Person Match 9", "MATCH", TextSearch.AsciiUpper("MATCH")) - 1);
        Assert.Null(TextSearch.AsciiUpper("\u00c1rbol"));
        Assert.Equal("MATCH 9@`", TextSearch.AsciiUpper("Match 9@`"));
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Incremental_sort_and_filter_match_full_pass_across_batches(string culture) => InCulture(culture, () =>
    {
        var texts = new[] { "alpha", "Beta", "gamma", "delta", "área", "Zeta", "", "10", "2" };
        var cases = new (CellDataType Type, bool IsDecimal, SortOrder Order, Func<Random, object?> Value, bool ExpectIncremental)[]
        {
            (CellDataType.Number, true, SortOrder.Ascending, r => r.Next(12) == 0 ? null : Math.Round(r.NextDouble() * 400 - 200, 2), true),
            (CellDataType.Number, true, SortOrder.Descending, r => r.Next(12) == 0 ? null : Math.Round(r.NextDouble() * 400 - 200, 2), true),
            (CellDataType.Number, true, SortOrder.Ascending, r => r.Next(10) == 0 ? null : r.Next(-100, 100) / 4m, true),
            (CellDataType.Number, false, SortOrder.Descending, r => r.Next(10) == 0 ? null : r.Next(-50, 50), true),
            (CellDataType.Text, false, SortOrder.Ascending, r => r.Next(10) == 0 ? null : texts[r.Next(texts.Length)], true),
            (CellDataType.Text, false, SortOrder.Descending, r => r.Next(10) == 0 ? null : texts[r.Next(texts.Length)], true),
            (CellDataType.Date, false, SortOrder.Ascending, r => r.Next(8) == 0 ? null : new DateTime(2024, 5, r.Next(1, 20), r.Next(24), 0, 0), true),
            (CellDataType.Boolean, false, SortOrder.Descending, r => r.Next(4) == 0 ? null : r.Next(2) == 0, true),
        };

        var rng = new Random(20261210);
        foreach (var (type, isDecimal, order, value, expectIncremental) in cases)
        {
            var values = Enumerable.Range(0, 400).Select(_ => value(rng)).ToArray();
            var tree = Tree(values);
            var source = tree.Children!.ToList();
            var column = Column(type, isDecimal);
            column.SortStatus = order;
            var sorting = new Sorting<Row>();
            sorting.SortBy(tree, column, new CellParams<Row>());

            for (var batch = 0; batch < 3; batch++)
            {
                var changed = new List<TreeRowNode<Row>>();
                var nextValues = new List<object?>();
                for (var c = 0; c < 15; c++)
                {
                    var idx = rng.Next(values.Length);
                    if (changed.Contains(source[idx])) continue;
                    var nextVal = value(rng);
                    values[idx] = nextVal;
                    changed.Add(source[idx]);
                    nextValues.Add(nextVal);
                }

                // Exercise the chunked Span.CopyTo path (with CaptureOldPositions + synced rowNodes) on even batches
                // and the linear fallback path on odd batches.
                var useChunked = batch % 2 == 0;
                var removePositions = useChunked ? sorting.CaptureOldPositions(tree, column, new CellParams<Row>(), changed) : null;
                var oldRows = tree.Children!.Select(n => n.Data!).ToList();
                var nextRows = useChunked ? new List<RowNode<Row>>(oldRows.Count) : null;
                for (var c = 0; c < changed.Count; c++) changed[c].Data!.RowData = new Row(nextValues[c]);

                var handled = sorting.TryResortChanged(tree, column, new CellParams<Row>(), changed, removePositions,
                    useChunked ? oldRows : null, nextRows);
                Assert.Equal(expectIncremental, handled);
                if (!handled) continue;
                if (useChunked) Assert.True(nextRows!.SequenceEqual(tree.Children!.Select(n => n.Data!)));

                var fresh = Tree(values);
                new Sorting<Row>().SortBy(fresh, column, new CellParams<Row>());
                object KeyOf(object? v) => (type, isDecimal) switch
                {
                    (CellDataType.Number, true) => v is null ? decimal.MinValue : ReferenceDecimal(v),
                    (CellDataType.Number, false) => v is null ? long.MinValue : ReferenceLong(v),
                    (CellDataType.Date, _) => v is null ? DateTime.MinValue : ReferenceDate(v),
                    (CellDataType.Boolean, _) => v is not null && ReferenceBoolean(v),
                    _ => v?.ToString() ?? "",
                };
                var actualKeys = tree.Children!.Select(n => KeyOf(n.Data!.RowData!.Value)).ToArray();
                var expectedKeys = fresh.Children!.Select(n => KeyOf(n.Data!.RowData!.Value)).ToArray();
                Assert.Equal(expectedKeys, actualKeys);
                Assert.Equal(values.Length, tree.Children!.Select(n => n.Data!.RowNodeId).Distinct().Count());
            }
        }

        // Simple and advanced filter incremental updates match full FilterBy.
        var filterValues = Enumerable.Range(0, 300).Select(i => (object?)(i % 3 == 0 ? "Alpha " + i : "Beta " + i)).ToArray();
        var filterTree = Tree(filterValues);
        var filterSource = filterTree.Children!.ToList();
        var textCol = Column(CellDataType.Text);
        var filtering = new Filtering<Row>();
        var filters = new List<FilterModel> { new() { Filter = "alp", DataDield = "Value", Type = CellDataType.Text } };
        filtering.FilterBy(filterTree, filters, [textCol], new CellParams<Row>());
        var changedLeaves = new List<TreeRowNode<Row>>();
        for (var i = 0; i < 20; i++)
        {
            filterValues[i] = i % 2 == 0 ? "Gamma " + i : "Alpine " + i;
            filterSource[i].Data!.RowData = new Row(filterValues[i]);
            changedLeaves.Add(filterSource[i]);
        }
        Assert.True(filtering.TryUpdateNodes(filterTree, changedLeaves, filters, [textCol], new CellParams<Row>(), out var simpleChanged));
        Assert.True(simpleChanged);
        var freshFilterTree = Tree(filterValues);
        new Filtering<Row>().FilterBy(freshFilterTree, filters, [textCol], new CellParams<Row>());
        Assert.Equal(
            freshFilterTree.Children!.Select(c => c.Data!.Show).ToArray(),
            filterTree.Children!.Select(c => c.Data!.Show).ToArray());

        var advValues = Enumerable.Range(0, 300).Select(i => (object?)(i * 1.5)).ToArray();
        var advTree = Tree(advValues);
        var advSource = advTree.Children!.ToList();
        var numCol = Column(CellDataType.Number, isDecimal: true);
        var advFiltering = new AdvancedFiltering<Row>();
        var advFilters = new List<AdvancedFilterModel> { new() { Column = "Value", Type = CellDataType.Number, Operator = FilterOperator.GreaterThanOrEqual, Value = "150.5" } };
        advFiltering.FilterBy(advTree, advFilters, [numCol], new CellParams<Row>());
        var advChangedLeaves = new List<TreeRowNode<Row>>();
        for (var i = 0; i < 25; i++)
        {
            advValues[i] = i % 2 == 0 ? 500.25 : 10.75;
            advSource[i].Data!.RowData = new Row(advValues[i]);
            advChangedLeaves.Add(advSource[i]);
        }
        Assert.True(advFiltering.TryUpdateNodes(advTree, advChangedLeaves, advFilters, [numCol], new CellParams<Row>(), out var advChanged));
        Assert.True(advChanged);
        var freshAdvTree = Tree(advValues);
        new AdvancedFiltering<Row>().FilterBy(freshAdvTree, advFilters, [numCol], new CellParams<Row>());
        Assert.Equal(
            freshAdvTree.Children!.Select(c => c.Data!.AdvShow).ToArray(),
            advTree.Children!.Select(c => c.Data!.AdvShow).ToArray());
    });

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Text_fast_paths_order_rows_as_Dnet_Blazors_algorithm(string culture) => InCulture(culture, () =>
    {
        var rng = new Random(20261211);
        // 1. Fixed prefix + digits (variable digit lengths, null, empty, prefix-only, max 15 digits).
        var empCodes = new List<object?> { "EMP-1", null, "", "EMP-", "EMP-0", "EMP-00", "EMP-10", "EMP-2", "EMP-999999999999999", "EMP-100000000000000" };
        for (var i = 0; i < 400; i++) empCodes.Add("EMP-" + rng.Next(1, 20000));
        // 2. Fallback: > 15 digits after prefix.
        var tooLongDigits = empCodes.Concat(["EMP-1234567890123456"]).ToArray();
        // 3. Fallback: mixed prefixes after probe window.
        var mixedLate = empCodes.Concat(["ORD-1"]).ToArray();
        // 4. Low-cardinality Unicode / diacritics / composed vs decomposed culture-equal strings (> 256 rows).
        var labels = new[]
        {
            "", "Engineering", "engineering", "Sales", "Árbol", "arbol", "a\u0301rbol", "\u00e1rbol",
            "ångström", "Zürich", "chico", "lluvia", "ñandú", "EMP-1", "10", "2"
        };
        var lowCardinality = Enumerable.Range(0, 600)
            .Select(i => (object?)(i % 37 == 0 ? null : labels[rng.Next(labels.Length)]))
            .ToArray();
        // 5. Lowercase a-z (<= 12 chars, variable lengths, duplicates, null, empty, Spanish/Swedish digraphs).
        const string lowerAlpha = "abcdefghijklmnopqrstuvwxyz";
        var lowerAscii = new List<object?> { "", null, "a", "aa", "ab", "b", "ch", "cz", "d", "dz", "e", "ij", "j", "ll", "m", "v", "w", "y", "z", "abcdefghijkl", "zzzzzzzzzzzz" };
        for (var i = 0; i < 400; i++)
        {
            var len = rng.Next(1, 13);
            var chars = new char[len];
            for (var c = 0; c < len; c++) chars[c] = lowerAlpha[rng.Next(26)];
            lowerAscii.Add(new string(chars));
        }
        // 6. Mixed-case A-Za-z (<= 10 chars, primary-before-tertiary & case ties) + late uppercase after probe window.
        const string mixedAlpha = "aAbBcCdDeEfFgGhHiIjJkKlLmMnNoOpPqQrRsStTuUvVwWxXyYzZ";
        var mixedAscii = new List<object?> { "", null, "a", "A", "aa", "aA", "Aa", "AA", "aB", "Ab", "aC", "Ac", "ch", "Ch", "CH", "d", "D", "v", "V", "w", "W", "AbCdEfGhIj" };
        for (var i = 0; i < 400; i++)
        {
            var len = rng.Next(1, 11);
            var chars = new char[len];
            for (var c = 0; c < len; c++) chars[c] = mixedAlpha[rng.Next(mixedAlpha.Length)];
            mixedAscii.Add(new string(chars));
        }
        var lateUpper = lowerAscii.Where(x => x is null || ((string)x).Length <= 10).Concat(["LateUpper"]).ToArray();
        var tooLongAscii = lowerAscii.Concat(["abcdefghijklm"]).ToArray();

        foreach (var dataset in new[] { empCodes.ToArray(), tooLongDigits, mixedLate, lowCardinality, lowerAscii.ToArray(), mixedAscii.ToArray(), lateUpper, tooLongAscii })
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var column = Column(CellDataType.Text);
            column.SortStatus = order;
            var expected = ReferencePositions(dataset, order == SortOrder.Descending ? -1 : 1, static d => d.ToString() ?? string.Empty, string.Empty);
            Assert.Equal(expected, SortedPositions(dataset, column));
        }

        // 7. Long ASCII strings (> 12 chars lowercase with shared 12-char prefixes, and general printable ASCII emails/addresses).
        var longLower = new List<object?>
        {
            "", null, "abcdefghijkl", "abcdefghijkla", "abcdefghijklz", "abcdefghijklm", "abcdefghijklma", "abcdefghijklmb",
            "sharedprefixalpha", "sharedprefixbeta", "sharedprefix", "sharedprefixalpha"
        };
        for (var i = 0; i < 300; i++)
        {
            var prefix = i % 5 == 0 ? "sharedprefix" : "unique" + (char)('a' + (i % 26)) + "prefix";
            var tailLen = rng.Next(1, 16);
            var chars = new char[tailLen];
            for (var c = 0; c < tailLen; c++) chars[c] = lowerAlpha[rng.Next(26)];
            longLower.Add(prefix + new string(chars));
        }

        var longEmails = new List<object?>
        {
            "", null, "user@example.com", "user@example.com.es", "user@example.org", "Admin.1@Test-Domain.io", "admin.1@test-domain.io"
        };
        for (var i = 0; i < 300; i++)
        {
            longEmails.Add($"user.{i % 40:D2}.{rng.Next(1000, 9999)}@dept-{i % 7}.example.com");
        }

        foreach (var dataset in new[] { longLower.ToArray(), longEmails.ToArray() })
        foreach (var order in new[] { SortOrder.Ascending, SortOrder.Descending })
        {
            var column = Column(CellDataType.Text);
            column.SortStatus = order;
            var expectedKeys = ReferencePositions(dataset, order == SortOrder.Descending ? -1 : 1, static d => d.ToString() ?? string.Empty, string.Empty)
                .Select(p => dataset[p]?.ToString() ?? string.Empty).ToArray();
            var actualKeys = SortedPositions(dataset, column).Select(p => dataset[p]?.ToString() ?? string.Empty).ToArray();
            Assert.Equal(expectedKeys, actualKeys);
        }
    });

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Toggle_sort_direction_flips_cached_order_and_keeps_incremental_updates_exact(string culture) => InCulture(culture, () =>
    {
        var rng = new Random(20261212);
        var labels = new[] { "Engineering", "Sales", "Árbol", "Zürich", "", "alpha", "Alpha" };
        var cases = new (CellDataType Type, bool IsDecimal, Func<int, object?> Value, Func<Random, object?> Update)[]
        {
            (CellDataType.Number, true, i => i % 19 == 0 ? null : Math.Round(rng.NextDouble() * 500 - 250, 2), r => r.Next(8) == 0 ? null : Math.Round(r.NextDouble() * 500 - 250, 2)),
            (CellDataType.Number, true, i => i % 17 == 0 ? null : (decimal)(rng.Next(-200, 200) / 4m), r => r.Next(8) == 0 ? null : (decimal)(r.Next(-200, 200) / 4m)),
            (CellDataType.Number, false, i => i % 13 == 0 ? null : rng.Next(-100, 100), r => r.Next(8) == 0 ? null : r.Next(-100, 100)),
            (CellDataType.Text, false, i => i % 23 == 0 ? null : "EMP-" + rng.Next(1, 5000), r => r.Next(8) == 0 ? null : "EMP-" + r.Next(1, 5000)),
            (CellDataType.Text, false, i => i % 29 == 0 ? null : labels[rng.Next(labels.Length)], r => r.Next(8) == 0 ? null : labels[r.Next(labels.Length)]),
            (CellDataType.Text, false, i => i % 31 == 0 ? null : $"{labels[rng.Next(labels.Length)]}-{i}-{rng.Next(999)}", r => r.Next(8) == 0 ? null : $"Updated-{r.Next(9999)}"),
        };

        foreach (var (type, isDecimal, value, update) in cases)
        {
            var values = Enumerable.Range(0, 400).Select(value).ToArray();
            var tree = Tree(values);
            var source = tree.Children!.ToList();
            var column = Column(type, isDecimal);
            var sorting = new Sorting<Row>();

            object KeyOf(object? v) => (type, isDecimal) switch
            {
                (CellDataType.Number, true) => v is null ? decimal.MinValue : ReferenceDecimal(v),
                (CellDataType.Number, false) => v is null ? long.MinValue : ReferenceLong(v),
                _ => v?.ToString() ?? string.Empty,
            };

            void AssertMatchesFresh()
            {
                var fresh = Tree(values);
                new Sorting<Row>().SortBy(fresh, column, new CellParams<Row>());
                Assert.Equal(
                    fresh.Children!.Select(n => KeyOf(n.Data!.RowData!.Value)).ToArray(),
                    tree.Children!.Select(n => KeyOf(n.Data!.RowData!.Value)).ToArray());
                Assert.Equal(values.Length, tree.Children!.Select(n => n.Data!.RowNodeId).Distinct().Count());
            }

            // Asc -> flip Desc -> flip Asc -> flip Desc -> incremental update -> flip Asc.
            column.SortStatus = SortOrder.Ascending;
            sorting.SortBy(tree, column, new CellParams<Row>());
            AssertMatchesFresh();

            column.SortStatus = SortOrder.Descending;
            sorting.SortBy(tree, column, new CellParams<Row>());
            AssertMatchesFresh();

            column.SortStatus = SortOrder.Ascending;
            sorting.SortBy(tree, column, new CellParams<Row>());
            AssertMatchesFresh();

            column.SortStatus = SortOrder.Descending;
            sorting.SortBy(tree, column, new CellParams<Row>());
            AssertMatchesFresh();

            var changed = new List<TreeRowNode<Row>>();
            for (var i = 0; i < 12; i++)
            {
                var idx = rng.Next(values.Length);
                if (changed.Contains(source[idx])) continue;
                changed.Add(source[idx]);
            }

            var removePositions = sorting.CaptureOldPositions(tree, column, new CellParams<Row>(), changed);
            var oldRows = tree.Children!.Select(n => n.Data!).ToList();
            var nextRows = new List<RowNode<Row>>(oldRows.Count);
            foreach (var node in changed)
            {
                var nextVal = update(rng);
                values[source.IndexOf(node)] = nextVal;
                node.Data!.RowData = new Row(nextVal);
            }

            Assert.True(sorting.TryResortChanged(tree, column, new CellParams<Row>(), changed, removePositions, oldRows, nextRows));
            AssertMatchesFresh();

            column.SortStatus = SortOrder.Ascending;
            sorting.SortBy(tree, column, new CellParams<Row>());
            AssertMatchesFresh();
        }
    });

    private sealed class Colliding(string value)
    {
        public string Value { get; } = value;

        public override int GetHashCode() => 42;

        public override bool Equals(object? obj) => ReferenceEquals(this, obj);
    }
}
