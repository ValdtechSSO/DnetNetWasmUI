using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>The Blazor sample's grid pages' shared parts: GridConfigurationService and the custom cell components.</summary>
internal static class GridSamples
{
    // The sample's IGridConfigurationService (Pages/BlGridPages/GridConfigurationService.cs).
    internal static GridOptions<SamplePerson> GetGridOptions() => new()
    {
        HeaderHeight = 60,
        RowHeight = 56,
        GridClass = "cvs-bl-grid",
        CheckboxSelectionColumn = true,
        SuppressRowClickSelection = true,
        RowMultiSelectWithClick = false,
        SuppressRowDeselection = false,
        RowSelectionType = RowSelectionType.Multiple,
        EnableGrouping = true,
        EnableAdvancedFilter = true,
        GroupDefaultExpanded = false,
        UseVirtualization = true,
    };

    internal static List<GridColumn<SamplePerson>> GetGridColumns(SampleLocalizer s)
    {
        const int height = 56;
        const int width = 100;
        return
        [
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = s.Text("Name"), DataField = "Name", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Name, EnableAdvancedFilter = true, CellDataType = CellDataType.Text },
            new() { ColumnId = 2, ColumnOrder = 2, HeaderName = s.Text("Gender"), DataField = "Gender", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Gender },
            new() { ColumnId = 3, ColumnOrder = 3, HeaderName = s.Text("IsActive"), DataField = "IsActive", Width = 150, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.IsActive, AlingContent = AlingContent.Center },
            new() { ColumnId = 4, ColumnOrder = 4, HeaderName = s.Text("Age"), DataField = "Age", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Age!, AlingContent = AlingContent.Center, CellDataType = CellDataType.Number },
            new() { ColumnId = 5, ColumnOrder = 5, HeaderName = s.Text("Company"), DataField = "Company", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Company },
            new() { ColumnId = 6, ColumnOrder = 6, HeaderName = s.Text("Email"), DataField = "Email", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Email },
            new() { ColumnId = 7, ColumnOrder = 7, HeaderName = s.Text("Phone"), DataField = "Phone", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Phone },
            new() { ColumnId = 8, ColumnOrder = 8, HeaderName = s.Text("Address"), DataField = "Address", Width = width, Height = height, CanGrow = 1, CellDataFn = x => x.RowData!.Address },
        ];
    }

    /// <summary>
    /// The pages' RefreshSampleLanguage: the headers are translated again when the language changes. Created before the grid, so
    /// it runs before the grid's header reads the new language.
    /// </summary>
    internal static void TranslateHeadersOnLanguageChange(SampleLocalizer s, Func<List<GridColumn<SamplePerson>>?> columns)
    {
        var first = true;
        new Effect(() =>
        {
            _ = s.Culture;
            if (first)
            {
                first = false;
                return;
            }

            var list = columns();
            if (list is null) return;
            foreach (var column in list) column.HeaderName = s.Text(column.HeaderName);
        });
    }

    /// <summary>Port of Shared/CustomComponents/CellTemplateComponent.razor: the active state in green or red.</summary>
    internal static Content CellTemplateComponent(SampleLocalizer s, RowNode<SamplePerson> rowNode) =>
        Span(Style(rowNode.RowData!.IsActive ? "color: green" : "color: red"), Text(() => s.Display(rowNode.RowData!.IsActive)));

    /// <summary>Port of Shared/CustomComponents/CellPhotoComponent.razor.</summary>
    internal static Component CellPhotoComponent(CellParams<SamplePerson> cellParams) => new CellPhoto();

    private sealed class CellPhoto : Component
    {
        protected override Node Build() =>
            Div(Style("display: flex; width: 100%; align-items: center; justify-content: center; height: 100%"),
                Span(Class("blg-no-pic blg-no-pic-grey")));
    }

    /// <summary>Port of Shared/CustomComponents/CellPercentageComponent.razor: the balance as a bar from 0 to 5000.</summary>
    internal static Component CellPercentageComponent(CellParams<SamplePerson> cellParams) => new CellPercentage { CellParams = cellParams };

    private sealed class CellPercentage : Component
    {
        public CellParams<SamplePerson> CellParams { get; set; } = null!;

        protected override Node Build()
        {
            var s = Inject<SampleLocalizer>();
            var balance = CellParams.RowData!.Balance;
            return Div(Style("display: flex; flex-direction: column; width: 100%"),
                Div(Style("display: flex;flex-direction: row;justify-content: space-between;height: 15px;align-items: center;font-size: 0.675rem;"),
                    Span("0"), Span("5000")),
                Div(Style("display: flex;height: 15px;font-size: 0.675rem;align-items: center;"),
                    Span(Style("width: " + BarWidth(balance) + "; background-color: " + BarColor(balance)
                            + "; height: 100%; color: #FFFFFF; display: flex; justify-content: flex-end; align-items: center; padding-right: 5px;"),
                        Text(() => s.Display(balance)))));
        }

        private static decimal Value(string balance)
        {
            decimal.TryParse(balance.Length > 0 ? balance.Substring(1) : balance, NumberStyles.Currency | NumberStyles.AllowThousands | NumberStyles.Float,
                CultureInfo.InvariantCulture, out var value);
            return value;
        }

        private static string BarColor(string balance)
        {
            var value = Value(balance);
            var color = "red";
            if (value >= 0 && value <= 1500) color = "red";
            if (value >= 1500 && value <= 2500) color = "orange";
            if (value >= 2500 && value <= 5000) color = "green";
            return color;
        }

        private static string BarWidth(string balance) => (250 * Value(balance) / 5000).ToString(CultureInfo.InvariantCulture) + "px";
    }
}
