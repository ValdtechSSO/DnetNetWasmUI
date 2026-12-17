using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// The Blazor sample's grid pages (Pages/BlGridPages): a DemoPage filling the content, with the grid in a sample-grid-host.
/// The data is loaded once and given to the grid as a new collection, as each page's OnInitializedAsync does.
/// </summary>
internal abstract class GridPage : Component
{
    protected abstract string PageId { get; }

    protected abstract string TitleKey { get; }

    protected abstract string DescriptionKey { get; }

    protected abstract GridOptions<SamplePerson> CreateOptions();

    protected abstract List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s);

    protected virtual GridColumn<SamplePerson>? CreateGroupColumn() => null;

    protected virtual List<SamplePerson> PrepareData(List<SamplePerson> persons) => persons;

    protected virtual void Configure(BlgGrid<SamplePerson> grid)
    {
    }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var options = CreateOptions();
        var columns = CreateColumns(s);
        GridSamples.TranslateHeadersOnLanguageChange(s, () => columns);
        var data = new Signal<IEnumerable<SamplePerson>>(new List<SamplePerson>());
        var disposed = false;
        OnCleanup(() => disposed = true);
        _ = Load();

        async System.Threading.Tasks.Task Load()
        {
            var persons = PrepareData(await SampleData.GetPersonsAsync());
            if (disposed) return;
            options.NumberOfRows = persons.Count;
            Scheduler.Batch(() => data.Value = persons);
        }

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(() => data.Value),
            GridColumns = new(columns),
            GridOptions = new(options),
        };
        if (CreateGroupColumn() is { } group) grid.GroupGridColumn = new(group);
        Configure(grid);
        return new DemoPage
        {
            Id = PageId,
            Fill = true,
            Title = () => s[TitleKey],
            Category = () => s["GridPages.ComponentsData"],
            Description = () => s[DescriptionKey],
            ChildContent = new Slot(() => Div(Class("sample-grid-host"), grid)),
        }.Render();
    }

    protected static GridColumn<SamplePerson> Column(int id, string header, string field, int width, Func<SamplePerson, object> value) => new()
    {
        ColumnId = id, HeaderName = header, DataField = field, Width = width, Height = 56, CanGrow = 1, CellDataFn = x => value(x.RowData!),
    };
}

/// <summary>/BlGrid — port of Pages/BlGridPages/BlGrid.razor: pinned columns, spans, templates, grouping, filters and maximize.</summary>
internal sealed class BlGridPage : GridPage
{
    protected override string PageId => "demo-blgrid";

    protected override string TitleKey => "GridPages.ComplexTitle";

    protected override string DescriptionKey => "GridPages.ComplexDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new()
    {
        HeaderHeight = 60,
        RowHeight = 56,
        PaginationPageSize = 100,
        SuppressRowClickSelection = false,
        RowMultiSelectWithClick = true,
        GridClass = "cvs-bl-grid",
        GroupDefaultExpanded = true,
        SuppressFilterRow = false,
        SuppressPaginationPanel = false,
        EnableAdvancedFilter = true,
        EnableGrouping = true,
        // The Blazor sample also sets EnableMaximize here; this page leaves the maximize button out.
        CheckboxSelectionColumn = true,
        DefaultAdvancedFilterOperator = FilterOperator.Contains,
        IsDebugMode = false,
        NullValueSortedToEnd = true,
        UseVirtualization = true,
        DisableRow = value => value.IsActive,
        RowSelectionType = RowSelectionType.Multiple,
    };

    protected override GridColumn<SamplePerson> CreateGroupColumn() => new() { Height = 56, Width = 200, CanGrow = 0 };

    // The sample repeats each person 0 to 5 times with random sales, ordered by id.
    protected override List<SamplePerson> PrepareData(List<SamplePerson> persons)
    {
        var random = new Random();
        var result = new List<SamplePerson>();
        foreach (var item in persons)
        {
            var count = random.Next(0, 6);
            for (var i = 0; i < count; i++)
            {
                item.Sales = Math.Round(new Random().NextDouble() * 50);
                result.Add(item);
            }
        }

        return result.OrderBy(p => p.PersonId, StringComparer.Ordinal).ToList();
    }

    private static uint ColumnSpanAge(CellParams<SamplePerson> cellParams) => cellParams.RowData!.Age switch
    {
        20 => 2,
        21 => 3,
        _ => 1,
    };

    private static uint RowSpanIsActive(CellParams<SamplePerson> cellParams)
    {
        var rowData = cellParams.RowData!;
        return (uint)cellParams.GridApi!.GetRenderedRowNodes().Count(p => p.RowData?.PersonId == rowData.PersonId);
    }

    private static uint RowSpanEyeColor(CellParams<SamplePerson> cellParams) => cellParams.RowData!.EyeColor == "green" ? 2u : 1u;

    private static double? SalesSum(CellParams<SamplePerson> cellParams)
    {
        var rowData = cellParams.RowData!;
        return cellParams.GridApi!.GetRenderedRowNodes().Where(p => p.RowData?.PersonId == rowData.PersonId).Select(p => p.RowData!.Sales).Sum();
    }

    private static string Money(double? value) => "$" + (value?.ToString(CultureInfo.InvariantCulture) ?? "");

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        return
        [
            new() { ColumnId = 10, ColumnOrder = 10, HeaderName = s.Text("Id"), DataField = "Id", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.PersonId },
            new() { ColumnId = 8, ColumnOrder = 8, HeaderName = s.Text("Index"), DataField = "Index", Width = 100, Height = 56, CanGrow = 1, Sortable = true, CellDataType = CellDataType.Number, CellDataFn = c => c.RowData!.Index! },
            new()
            {
                ColumnId = 3, ColumnOrder = 3, HeaderName = s.Text("IsActive"), DataField = "IsActive", Width = 150, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.IsActive, CellDataType = CellDataType.Boolean, RowGroup = true, AlingContent = AlingContent.Center,
                ShowGroupingButtons = true, Sortable = true,
            },
            new()
            {
                ColumnId = 3, ColumnOrder = 3, HeaderName = s.Text("Amount"), DataField = "Amount", Width = 150, Height = 56, CanGrow = 1,
                CellDataFn = c => Money(SalesSum(c)), CellDataType = CellDataType.Boolean, RowGroup = true, AlingContent = AlingContent.Center,
                Pinned = Pinned.Left, RowSpanFn = RowSpanIsActive,
                CellStyleFn = c =>
                {
                    var sum = SalesSum(c);
                    if (sum <= 50) return "background-color:#d50000; color:#FFFFFF";
                    if (sum > 50 && sum < 100) return "background-color:orange; color:#FFFFFF";
                    if (sum >= 100) return "background-color:#004c40; color:#FFFFFF";
                    return "background-color:#FFFFFF";
                },
            },
            new()
            {
                ColumnId = 3, ColumnOrder = 3, HeaderName = s.Text("Sales"), DataField = "Sales", Width = 150, Height = 56, CanGrow = 1,
                CellDataFn = c => Money(c.RowData!.Sales), CellDataType = CellDataType.Boolean, RowGroup = true, AlingContent = AlingContent.Center,
                Pinned = Pinned.Left,
            },
            new()
            {
                ColumnId = 2, ColumnOrder = 2, HeaderName = s.Text("Balance"), DataField = "Balance", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.Balance, CellTemplate = GridSamples.CellPercentageComponent, Pinned = Pinned.Right,
                CellDataType = CellDataType.Text, IsDecimalCellDataType = true, Sortable = true,
            },
            new()
            {
                ColumnId = 6, ColumnOrder = 6, HeaderName = s.Text("Picture"), DataField = "Picture", Width = 150, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.Picture, CellTemplate = GridSamples.CellPhotoComponent,
            },
            new()
            {
                ColumnId = 5, ColumnOrder = 5, HeaderName = s.Text("Age"), DataField = "Age", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData?.Age!, CellDataType = CellDataType.Number, SortStatus = SortOrder.None, Sortable = true, RowGroup = true,
                ShowGroupingButtons = true, AlingContent = AlingContent.Center, ColumnSpanFn = ColumnSpanAge, EnableSimpleFilter = true,
            },
            new()
            {
                ColumnId = 9, ColumnOrder = 9, HeaderName = s.Text("EyeColor"), DataField = "EyeColor", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.EyeColor == "green" ? "The cutest eye color" : c.RowData.PersonId, CellDataType = CellDataType.Text,
                Sortable = true, RowGroup = true, ShowGroupingButtons = true, RowSpanFn = RowSpanEyeColor,
            },
            new()
            {
                ColumnId = 0, ColumnOrder = 0, HeaderName = s.Text("Name"), DataField = "Name", WrapHeaderText = true, Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.Name, Sortable = true, CellDataType = CellDataType.Text, Hide = false, EnableSimpleFilter = true,
                EnableAdvancedFilter = true,
            },
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = s.Text("Gender"), DataField = "Gender", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.Gender, CellDataType = CellDataType.Text },
            new() { ColumnId = 13, ColumnOrder = 13, HeaderName = s.Text("Company"), DataField = "Company", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.Company },
            new() { ColumnId = 7, ColumnOrder = 7, HeaderName = s.Text("Email"), DataField = "Email", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.Email },
            new() { ColumnId = 11, ColumnOrder = 11, HeaderName = s.Text("Phone"), DataField = "Phone", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.Phone },
            new() { ColumnId = 12, ColumnOrder = 12, HeaderName = s.Text("Address"), DataField = "Address", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.Address },
            new()
            {
                ColumnId = 4, ColumnOrder = 4, HeaderName = s.Text("Registered"), DataField = "Registered", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.Registered, CellDataType = CellDataType.Date, Sortable = true,
            },
            new()
            {
                ColumnId = 14, ColumnOrder = 14, HeaderName = s.Text("Latitude"), DataField = "Latitude", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.Latitude!, CellDataType = CellDataType.Number, IsDecimalCellDataType = true, Sortable = true,
            },
            new()
            {
                ColumnId = 15, ColumnOrder = 15, HeaderName = s.Text("Longitude"), DataField = "Longitude", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = c => c.RowData!.Longitude!, CellDataType = CellDataType.Number, IsDecimalCellDataType = true, Sortable = true,
            },
            new() { ColumnId = 16, ColumnOrder = 16, HeaderName = s.Text("Greeting"), DataField = "Greeting", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.Greeting },
            new() { ColumnId = 17, ColumnOrder = 17, HeaderName = s.Text("FavoriteFruit"), DataField = "FavoriteFruit", Width = width, Height = 56, CanGrow = 1, CellDataFn = c => c.RowData!.FavoriteFruit },
        ];
    }
}

/// <summary>/FilteringExample — port of Pages/BlGridPages/FilteringExample.razor: a filter field per column.</summary>
internal sealed class FilteringExamplePage : GridPage
{
    protected override string PageId => "demo-grid-filtering";

    protected override string TitleKey => "GridPages.FilteringTitle";

    protected override string DescriptionKey => "GridPages.FilteringDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new()
    {
        HeaderHeight = 60, RowHeight = 56, GridClass = "cvs-bl-grid", SuppressFilterRow = false, EnableFilter = true, EnableAdvancedFilter = true,
    };

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        var isActive = Column(3, s.Text("IsActive"), "IsActive", 160, p => p.IsActive);
        isActive.CanGrow = 0;
        isActive.AlingContent = AlingContent.Center;
        isActive.CellDataType = CellDataType.Boolean;
        isActive.EnableSimpleFilter = true;
        var age = Column(5, s.Text("Age"), "Age", width, p => p.Age!);
        age.AlingContent = AlingContent.Center;
        age.CellDataType = CellDataType.Number;
        age.EnableSimpleFilter = true;
        var list = new List<GridColumn<SamplePerson>>
        {
            isActive,
            age,
            Column(0, s.Text("Name"), "Name", width, p => p.Name),
            Column(1, s.Text("Gender"), "Gender", width, p => p.Gender),
            Column(6, s.Text("Company"), "Company", width, p => p.Company),
            Column(7, s.Text("Email"), "Email", width, p => p.Email),
            Column(11, s.Text("Phone"), "Phone", width, p => p.Phone),
            Column(12, s.Text("Address"), "Address", width, p => p.Address),
        };
        foreach (var column in list.Skip(2))
        {
            column.CellDataType = CellDataType.Text;
            column.EnableSimpleFilter = true;
        }

        return list;
    }
}

/// <summary>/RowSelectionExample — port of Pages/BlGridPages/RowSelectionExample.razor: the configuration service's grid.</summary>
internal sealed class RowSelectionExamplePage : GridPage
{
    protected override string PageId => "demo-grid-row-selection";

    protected override string TitleKey => "GridPages.RowSelectionTitle";

    protected override string DescriptionKey => "GridPages.RowSelectionDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => GridSamples.GetGridOptions();

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s) => GridSamples.GetGridColumns(s);
}

/// <summary>/MultipleRowSelectionExample — port of Pages/BlGridPages/MultipleRowSelectionExample.razor: rows selected by clicks.</summary>
internal sealed class MultipleRowSelectionExamplePage : GridPage
{
    protected override string PageId => "demo-grid-multiple-selection";

    protected override string TitleKey => "GridPages.MultipleSelectionTitle";

    protected override string DescriptionKey => "GridPages.MultipleSelectionDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new()
    {
        HeaderHeight = 60, RowHeight = 56, GridClass = "cvs-bl-grid", SuppressRowClickSelection = false, RowMultiSelectWithClick = true,
        RowSelectionType = RowSelectionType.Multiple,
    };

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        var isActive = Column(3, s.Text("IsActive"), "IsActive", 150, p => p.IsActive);
        isActive.AlingContent = AlingContent.Center;
        var age = Column(5, s.Text("Age"), "Age", width, p => p.Age!);
        age.AlingContent = AlingContent.Center;
        return
        [
            isActive, age,
            Column(0, s.Text("Name"), "Name", width, p => p.Name),
            Column(1, s.Text("Gender"), "Gender", width, p => p.Gender),
            Column(6, s.Text("Company"), "Company", width, p => p.Company),
            Column(7, s.Text("Email"), "Email", width, p => p.Email),
            Column(11, s.Text("Phone"), "Phone", width, p => p.Phone),
            Column(12, s.Text("Address"), "Address", width, p => p.Address),
        ];
    }
}

/// <summary>/AdvancedFilteringExample — port of Pages/BlGridPages/AdvancedFilteringExample.razor: the name column's advanced filter.</summary>
internal sealed class AdvancedFilteringExamplePage : GridPage
{
    protected override string PageId => "demo-grid-advanced-filter";

    protected override string TitleKey => "GridPages.AdvancedFilterTitle";

    protected override string DescriptionKey => "GridPages.AdvancedFilterDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new() { HeaderHeight = 60, RowHeight = 56, GridClass = "cvs-bl-grid", EnableAdvancedFilter = true };

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        var isActive = Column(3, s.Text("IsActive"), "IsActive", 150, p => p.IsActive);
        isActive.AlingContent = AlingContent.Center;
        var age = Column(5, s.Text("Age"), "Age", width, p => p.Age!);
        age.AlingContent = AlingContent.Center;
        age.CellDataType = CellDataType.Number;
        var name = Column(0, s.Text("Name"), "Name", width, p => p.Name);
        name.CellDataType = CellDataType.Text;
        name.EnableAdvancedFilter = true;
        var company = Column(6, s.Text("Company"), "Company", width, p => p.Company);
        company.CellDataType = CellDataType.Text;
        var email = Column(7, s.Text("Email"), "Email", width, p => p.Email);
        email.CellDataType = CellDataType.Text;
        var address = Column(12, s.Text("Address"), "Address", width, p => p.Address);
        address.CellDataType = CellDataType.Text;
        return [isActive, age, name, Column(1, s.Text("Gender"), "Gender", width, p => p.Gender), company, email, Column(11, s.Text("Phone"), "Phone", width, p => p.Phone), address];
    }
}

/// <summary>/GroupingExample — port of Pages/BlGridPages/GroupingExample.razor: grouped by age, then active state, at start.</summary>
internal sealed class GroupingExamplePage : GridPage
{
    protected override string PageId => "demo-grid-grouping";

    protected override string TitleKey => "GridPages.GroupingTitle";

    protected override string DescriptionKey => "GridPages.GroupingDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new()
    {
        HeaderHeight = 60, RowHeight = 56, PaginationPageSize = 100, GridClass = "cvs-bl-grid", EnableGrouping = true, GroupDefaultExpanded = true,
        NullValueSortedToEnd = true, UseVirtualization = true,
    };

    protected override GridColumn<SamplePerson> CreateGroupColumn() => new() { Height = 56, Width = 200, CanGrow = 0 };

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        return
        [
            new()
            {
                ColumnId = 3, ColumnOrder = 3, HeaderName = s.Text("IsActive"), DataField = "IsActive", Width = 150, Height = 56, CanGrow = 1,
                CellDataFn = x => x.RowData!.IsActive, CellDataType = CellDataType.Boolean, AlingContent = AlingContent.Center, RowGroupIndex = 1,
                RowGroup = true, ShowGroupingButtons = true, Hide = true,
            },
            new()
            {
                ColumnId = 5, ColumnOrder = 5, HeaderName = s.Text("Age"), DataField = "Age", Width = width, Height = 56, CanGrow = 1,
                CellDataFn = x => x.RowData!.Age!, CellDataType = CellDataType.Number, AlingContent = AlingContent.Center, RowGroupIndex = 0,
                RowGroup = true, ShowGroupingButtons = true, Hide = true,
            },
            new() { ColumnId = 0, ColumnOrder = 0, HeaderName = s.Text("Name"), DataField = "Name", Width = width, Height = 56, CanGrow = 1, CellDataFn = x => x.RowData!.Name },
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = s.Text("Gender"), DataField = "Gender", Width = width, Height = 56, CanGrow = 1, CellDataFn = x => x.RowData!.Gender, RowGroup = true },
            new() { ColumnId = 6, ColumnOrder = 6, HeaderName = s.Text("Company"), DataField = "Company", Width = width, Height = 56, CanGrow = 1, CellDataFn = x => x.RowData!.Company },
            new() { ColumnId = 7, ColumnOrder = 7, HeaderName = s.Text("Email"), DataField = "Email", Width = width, Height = 56, CanGrow = 1, CellDataFn = x => x.RowData!.Email },
            new() { ColumnId = 8, ColumnOrder = 8, HeaderName = s.Text("Phone"), DataField = "Phone", Width = width, Height = 56, CanGrow = 1, CellDataFn = x => x.RowData!.Phone },
            new() { ColumnId = 9, ColumnOrder = 9, HeaderName = s.Text("Address"), DataField = "Address", Width = width, Height = 56, CanGrow = 1, CellDataFn = x => x.RowData!.Address },
        ];
    }
}

/// <summary>/CellTemplatesExample — port of Pages/BlGridPages/CellTemplatesExample.razor: a template function and a component template.</summary>
internal sealed class CellTemplatesExamplePage : GridPage
{
    protected override string PageId => "demo-grid-cell-templates";

    protected override string TitleKey => "GridPages.CellTemplatesTitle";

    protected override string DescriptionKey => "GridPages.CellTemplatesDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new() { HeaderHeight = 60, RowHeight = 56, GridClass = "cvs-bl-grid" };

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        var isActive = Column(3, s.Text("IsActive"), "IsActive", 150, p => p.IsActive);
        isActive.AlingContent = AlingContent.Center;
        isActive.CellTemplateFn = x => GridSamples.CellTemplateComponent(s, x.RowNode!);
        var age = Column(5, s.Text("Age"), "Age", width, p => p.Age!);
        age.AlingContent = AlingContent.Center;
        var balance = Column(2, s.Text("Balance"), "Balance", width, p => p.Balance);
        balance.CellTemplate = GridSamples.CellPercentageComponent;
        return
        [
            isActive, age,
            Column(0, s.Text("Name"), "Name", width, p => p.Name),
            Column(1, s.Text("Gender"), "Gender", width, p => p.Gender),
            Column(6, s.Text("Company"), "Company", width, p => p.Company),
            Column(7, s.Text("Email"), "Email", width, p => p.Email),
            Column(11, s.Text("Phone"), "Phone", width, p => p.Phone),
            balance,
        ];
    }
}

/// <summary>/SortingExample — port of Pages/BlGridPages/SortingExample.razor: sorted by age at start.</summary>
internal sealed class SortingExamplePage : GridPage
{
    protected override string PageId => "demo-grid-sorting";

    protected override string TitleKey => "GridPages.SortingTitle";

    protected override string DescriptionKey => "GridPages.SortingDescription";

    protected override GridOptions<SamplePerson> CreateOptions() => new() { HeaderHeight = 60, RowHeight = 56, GridClass = "cvs-bl-grid", EnableSorting = true };

    protected override List<GridColumn<SamplePerson>> CreateColumns(SampleLocalizer s)
    {
        const int width = 200;
        var isActive = Column(3, s.Text("IsActive"), "IsActive", 150, p => p.IsActive);
        isActive.AlingContent = AlingContent.Center;
        var age = Column(5, s.Text("Age"), "Age", width, p => p.Age!);
        age.SortStatus = SortOrder.Ascending;
        age.CellDataType = CellDataType.Number;
        age.Sortable = true;
        age.AlingContent = AlingContent.Center;
        var name = Column(0, s.Text("Name"), "Name", width, p => p.Name);
        name.CellDataType = CellDataType.Text;
        name.Sortable = true;
        var company = Column(6, s.Text("Company"), "Company", width, p => p.Company);
        company.CellDataType = CellDataType.Text;
        company.Sortable = true;
        var email = Column(7, s.Text("Email"), "Email", width, p => p.Email);
        email.CellDataType = CellDataType.Text;
        email.Sortable = true;
        var index = Column(8, s.Text("Index"), "Index", 100, p => p.Index!);
        index.Sortable = true;
        index.CellDataType = CellDataType.Number;
        return [isActive, age, name, Column(1, s.Text("Gender"), "Gender", width, p => p.Gender), company, email, index, Column(12, s.Text("Address"), "Address", width, p => p.Address)];
    }
}
