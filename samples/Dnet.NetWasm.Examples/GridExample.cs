using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed class GridExample : Component
{
    // <snippet name="grid">
    public sealed class Person
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public string Company { get; set; } = "";
    }

    protected override Node Build()
    {
        var people = new List<Person>
        {
            new() { Name = "Ada Byron", Age = 36, Company = "Analytical" },
            new() { Name = "Grace Hopper", Age = 85, Company = "Navy" },
            new() { Name = "Alan Turing", Age = 41, Company = "Bletchley" },
        };

        // Accessors instead of reflection: each column reads its cell with CellDataFn.
        var columns = new List<GridColumn<Person>>
        {
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = "Name", DataField = "Name", Width = 200, CanGrow = 1, CellDataFn = p => p.RowData!.Name, CellDataType = CellDataType.Text, EnableAdvancedFilter = true },
            new() { ColumnId = 2, ColumnOrder = 2, HeaderName = "Age", DataField = "Age", Width = 100, CellDataFn = p => p.RowData!.Age, CellDataType = CellDataType.Number, AlingContent = AlingContent.Center },
            new() { ColumnId = 3, ColumnOrder = 3, HeaderName = "Company", DataField = "Company", Width = 200, CanGrow = 1, CellDataFn = p => p.RowData!.Company },
        };

        var options = new GridOptions<Person>
        {
            HeaderHeight = 56,
            RowHeight = 48,
            CheckboxSelectionColumn = true,
            RowSelectionType = RowSelectionType.Multiple,
            EnableAdvancedFilter = true,
        };

        return Div(Style("height: 420px"), new BlgGrid<Person>
        {
            GridData = people,
            GridColumns = columns,
            GridOptions = options,
        });
    }
    // </snippet>
}
