using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace GridComparison;

public static partial class Program
{
    // Field order is BENCH_COLUMNS. The JS bridge sends the upstream rows before the mount timer.
    private static readonly List<Row> Rows = new(1_000_000);
    private static readonly Dictionary<string, string> Labels = new();
    private static bool updateByKey;
    private static BlgGrid<Row> grid = null!;
    private static readonly string[] Fields = "id code salary firstName lastName department team country city age bonus rating startYear level project status priority score hours region".Split(' ');
    private static readonly string[] Headers = "Id|Code|Salary|First Name|Last Name|Department|Team|Country|City|Age|Bonus|Rating|Start Year|Level|Project|Status|Priority|Score|Hours|Region".Split('|');
    private sealed record Row(int Id, string Code, double Salary, string FirstName, string LastName,
        string Department, string Team, string Country, string City, int Age, double Bonus, double Rating,
        int StartYear, string Level, string Project, string Status, string Priority, int Score, double Hours, string Region)
    {
        public object Read(int i) => i switch {
            0 => Id, 1 => Code, 2 => Salary, 3 => FirstName, 4 => LastName, 5 => Department,
            6 => Team, 7 => Country, 8 => City, 9 => Age, 10 => Bonus, 11 => Rating, 12 => StartYear,
            13 => Level, 14 => Project, 15 => Status, 16 => Priority, 17 => Score, 18 => Hours, 19 => Region,
            _ => throw new ArgumentOutOfRangeException(nameof(i))
        };
    }

    public static void Main() { }
    private static string Label(string s) => Labels.TryGetValue(s, out var label) ? label : Labels[s] = s;
    private static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);
    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    [JSExport("append")]
    public static void Append(string block)
    {
        foreach (var line in block.Split('\n'))
        {
            var f = line.Split('\t');
            Rows.Add(new Row(Int(f[0]), f[1], Number(f[2]), Label(f[3]), Label(f[4]), Label(f[5]), Label(f[6]),
                Label(f[7]), Label(f[8]), Int(f[9]), Number(f[10]), Number(f[11]), Int(f[12]), Label(f[13]),
                Label(f[14]), Label(f[15]), Label(f[16]), Int(f[17]), Number(f[18]), Label(f[19])));
        }
    }

    [JSExport("checksum")]
    public static string Checksum()
    {
        uint hash = 0x811c9dc5;
        foreach (var row in Rows)
            for (var i = 0; i < Fields.Length; i++)
                foreach (var c in Convert.ToString(row.Read(i), CultureInfo.InvariantCulture)!)
                    hash = unchecked((hash ^ c) * 0x01000193);
        return Rows.Count.ToString(CultureInfo.InvariantCulture) + ":" + hash.ToString("x", CultureInfo.InvariantCulture);
    }

    [JSExport("mount")]
    public static void Mount(string view, bool keyed)
    {
        updateByKey = keyed;
        var grouped = view == "grouped";
        var columns = new List<GridColumn<Row>>();
        for (var i = 0; i < Fields.Length; i++)
        {
            var field = i;
            var col = new GridColumn<Row> {
                ColumnId = i + 1, ColumnOrder = i + 1, DataField = Fields[i], HeaderName = Headers[i],
                Width = 150, Height = 40, CanGrow = 0, Sortable = true,
                IsDecimalCellDataType = i is 2 or 10 or 11 or 18,
                CellDataType = i is 0 or 2 or 9 or 10 or 11 or 12 or 17 or 18 ? CellDataType.Number : CellDataType.Text,
                CellDataFn = p => p.RowData!.Read(field)
            };
            if (grouped && i == 5) { col.RowGroup = true; col.RowGroupIndex = 0; }
            if (grouped && i == 2) col.GroupSum = r => (decimal)r.Salary;
            if (i == 2 && view == "sorted") col.SortStatus = SortOrder.Descending;
            if (i == 2 && view == "filtered")
            {
                col.EnableAdvancedFilter = true;
                col.AdvancedFilterModel = new() { Column = "salary", Value = "115000", Type = CellDataType.Number, Operator = FilterOperator.GreaterThanOrEqual };
            }
            columns.Add(col);
        }
        grid = new BlgGrid<Row> {
            GridData = new(Rows), GridColumns = new(columns),
            GridOptions = new(new GridOptions<Row> { RowHeight = 40, HeaderHeight = 40, Pagination = false,
                EnableGrouping = grouped, GroupDefaultExpanded = false, RowKeySelector = grouped || keyed ? r => r.Id : null,
                SuppressPaginationPanel = true, UseVirtualization = true, SuppressFilterRow = true, EnableSorting = true })
        };
        BrowserApp.Start(grid, new Services().AddDnet(), "#netwasm-grid");
    }

    [JSExport("update")]
    public static void Update(string block)
    {
        var replacements = updateByKey ? new List<Row>() : null;
        foreach (var line in block.Split('\n'))
        {
            var f = line.Split('\t');
            var index = Int(f[0]) - 1;
            var updated = Rows[index] with { Salary = Number(f[1]), Bonus = Number(f[2]), Hours = Number(f[3]), Score = Int(f[4]) };
            if (replacements is null) Rows[index] = updated;
            else replacements.Add(updated);
        }
        if (replacements != null) grid.UpdateRowsByKeyAsync(replacements).GetAwaiter().GetResult();
        else grid.SetRowDataAsync(Rows).GetAwaiter().GetResult();
    }
}
