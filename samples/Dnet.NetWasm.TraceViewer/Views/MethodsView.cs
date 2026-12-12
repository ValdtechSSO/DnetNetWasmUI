using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>Every method with time in the selection, in the library's grid: sortable, filterable and virtualized.</summary>
internal sealed class MethodsView : Component
{
    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();

        Content Share(double ms, double share) =>
            Span(Class("tv-cell-share"), Span(Class("tv-meter"), Span(Style(FormattableString.Invariant($"width:{share:0.##}%")))),
                Span(ms > 0 ? ui.Duration(ms) : "–"), Span(Class("tv-cell-percent"), ui.Number(share, 1) + " %"));

        var grid = new BlgGrid<MethodRow>
        {
            GridData = new(new List<MethodRow>(store.Hot.Peek())),
            GridColumns = new(new List<GridColumn<MethodRow>>
            {
                new()
                {
                    ColumnId = 1, ColumnOrder = 1, DataField = "Name", HeaderName = ui.T("Método", "Method"), Width = 340, CanGrow = 1,
                    CellDataFn = p => p.RowData!.Name, CellDataType = CellDataType.Text, Sortable = true, EnableSimpleFilter = true,
                    CellTemplateFn = p =>
                    {
                        var (scope, name) = Ui.Split(p.RowData!.Name);
                        return Span(Class("tv-method"), Attr("title", p.RowData.Name), Span(Class("tv-dot tv-dot-" + p.RowData.Category)),
                            Span(Class("tv-method-scope"), scope), name);
                    },
                },
                new()
                {
                    ColumnId = 2, ColumnOrder = 2, DataField = "Module", HeaderName = ui.T("Módulo", "Module"), Width = 190,
                    CellDataFn = p => p.RowData!.Module, CellDataType = CellDataType.Text, Sortable = true, EnableSimpleFilter = true,
                },
                new()
                {
                    ColumnId = 3, ColumnOrder = 3, DataField = "SelfMs", HeaderName = ui.T("Propio", "Self"), Width = 215,
                    CellDataFn = p => p.RowData!.SelfMs, CellDataType = CellDataType.Number, Sortable = true,
                    CellTemplateFn = p => Share(p.RowData!.SelfMs, p.RowData.SelfShare),
                },
                new()
                {
                    ColumnId = 4, ColumnOrder = 4, DataField = "TotalMs", HeaderName = "Total", Width = 215,
                    CellDataFn = p => p.RowData!.TotalMs, CellDataType = CellDataType.Number, Sortable = true,
                    CellTemplateFn = p => Share(p.RowData!.TotalMs, p.RowData.TotalShare),
                },
            }),
            GridOptions = new(new GridOptions<MethodRow>
            {
                Pagination = false, SuppressPaginationPanel = true, EnableFilter = true, EnableSorting = true, SuppressFilterRow = false,
                RowKeySelector = row => row.Id, HeaderHeight = 38, RowHeight = 30, UseVirtualization = true,
                AriaLabel = ui.T("Métodos de la selección", "Methods in the selection"),
            }),
            OnRowClicked = row =>
            {
                if (row.RowData is { } method) store.SelectedMethod.Value = method.Id;
            },
        };

        // A new selection replaces the rows. The first run is the data the grid was built with.
        var first = true;
        new Effect(() =>
        {
            var rows = store.Hot.Value;
            if (first)
            {
                first = false;
                return;
            }

            _ = grid.SetRowDataAsync(new List<MethodRow>(rows));
        });

        return Div(Class("tv-pane tv-methods-pane"), Id("tv-methods"), grid.Render());
    }
}
