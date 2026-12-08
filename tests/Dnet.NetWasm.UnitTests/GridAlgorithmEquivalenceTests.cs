using System.Globalization;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// The filtering, sorting and grouping services skip work Dnet.Blazor does per row (texts of integers, lowered texts, a value cache).
/// These cases compare them with Dnet.Blazor's algorithm, written out here, on values where a shortcut could differ: non-ASCII text,
/// integers of every width, negative numbers in a culture that writes another minus sign, out-of-range longs, decimals and nulls.
/// </summary>
public class GridAlgorithmEquivalenceTests
{
    private sealed record Row(object? Value);

    private static readonly object?[] Values =
    [
        "Árbol", "árbol", "ARBOL", "arbol", "Straße", "STRASSE", "İstanbul", "istanbul", "Kelvin", "kelvin", "Río", "", null,
        0, 7, 12, 120, -12, -7, int.MaxValue, int.MinValue, (short)-3, (short)300, (byte)9, (sbyte)-9, (ushort)65000, 4000000000u, 15u,
        12L, -12L, 3000000000L, -3000000000L, 1.5m, -1.5m, 12m, 2.25, -0.5f, true, false, "12", "-12", "1,5", "1.5", "2024-05-01",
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
                if (!int.TryParse(cellData, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cellNumber) ||
                    !int.TryParse(filterValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var filterNumber))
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
        var numberValues = new[] { "12", "-12", "0", "-7", "300", "3000000000", "1.5", "abc" };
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

    // Dnet.Blazor's Sorting.SortByType with the text-parsing value functions.
    private static object?[] ReferenceSort<T>(object?[] values, int sortOrder, Func<object, T> parse, T defaultValue) where T : IComparable<T>
    {
        var items = values.Select((v, i) => new ReferenceSortItem<T>(v == null ? defaultValue : parse(v), i, sortOrder)).ToArray();
        Array.Sort(items);
        return items.Select(item => values[item.Position]).ToArray();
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
            var tree = new Sorting<Row>().SortBy(Tree(numbers), column, new CellParams<Row>());
            var actual = tree.Children!.Select(c => c.Data!.RowData!.Value).ToArray();
            var sortOrder = order == SortOrder.Descending ? -1 : 1;
            var expected = isDecimal ? ReferenceSort(numbers, sortOrder, ReferenceDecimal, decimal.MinValue) : ReferenceSort(numbers, sortOrder, ReferenceLong, long.MinValue);
            Assert.Equal(expected, actual);
        }
    });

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

    private sealed class Colliding(string value)
    {
        public string Value { get; } = value;

        public override int GetHashCode() => 42;

        public override bool Equals(object? obj) => ReferenceEquals(this, obj);
    }
}
