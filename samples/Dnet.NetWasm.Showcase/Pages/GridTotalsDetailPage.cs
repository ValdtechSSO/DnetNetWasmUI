using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /TotalsAndDetailExample — not in the Blazor sample (ADR-0020, ADR-0021, ADR-0022): column aggregates in the totals row and
/// in group rows, a detail panel under each row, the paginator's page sizes, the loading state, every column resizable (the
/// pinned one within its own bounds), localized booleans, rows without an age sorted last and a column that takes the grid's
/// default width. The toolbar maximizes the grid through its two-way state and reads the grouped columns from the search model
/// (ADR-0023).
/// </summary>
internal sealed class GridTotalsDetailPage : Component
{
    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        var s = Inject<SampleLocalizer>();
        string T(string es, string en) => localizer.Culture.Language == "en" ? en : es;

        var options = new GridOptions<SamplePerson>
        {
            HeaderHeight = 60,
            RowHeight = 48,
            PaginationPageSize = 100,
            PaginationPageSizeOptions = [25, 50, 100],
            PaginationPageSizeLabel = "Rows per page",
            GridClass = "cvs-bl-grid",
            EnableGrouping = true,
            GroupDefaultExpanded = false,
            SuppressFilterRow = false,
            UseVirtualization = true,
            RowKeySelector = person => person.PersonId,
            TotalsLabel = "Total",
            DetailRowHeight = 144,
            EnableColResize = true,
            EnableMaximize = true,
            ColumnMinWidth = 100,
            ColumnWidth = 150,
            LocalizeBooleans = true,
            NullValueSortedToEnd = true,
            DetailTemplate = new Slot<RowNode<SamplePerson>>(row => Detail(row.RowData!, T)),
        };
        var columns = new List<GridColumn<SamplePerson>>
        {
            new()
            {
                ColumnId = 1, ColumnOrder = 1, HeaderName = s.Text("Name"), DataField = "Name", Width = 260, CanGrow = 1, Pinned = Pinned.Left,
                MinWidth = 180, MaxWidth = 420,
                CellDataFn = x => x.RowData!.Name, CellDataType = CellDataType.Text, Sortable = true, EnableSimpleFilter = true,
                Aggregate = GridAggregate.Count, AggregateLabel = "n",
            },
            new()
            {
                ColumnId = 2, ColumnOrder = 2, HeaderName = s.Text("Gender"), DataField = "Gender", Width = 140, CanGrow = 1,
                CellDataFn = x => x.RowData!.Gender, CellDataType = CellDataType.Text, ShowGroupingButtons = true, RowGroup = true, RowGroupIndex = 0,
            },
            new()
            {
                ColumnId = 3, ColumnOrder = 3, HeaderName = s.Text("Age"), DataField = "Age", Width = 120, CanGrow = 1,
                CellDataFn = x => x.RowData!.Age!, CellDataType = CellDataType.Number, AlingContent = AlingContent.End, Sortable = true,
                Aggregate = GridAggregate.Average, AggregateLabel = "x̄",
            },
            new()
            {
                ColumnId = 4, ColumnOrder = 4, HeaderName = "Balance", DataField = "Balance", Width = 160, CanGrow = 1,
                CellDataFn = x => Balance(x.RowData!), CellDataType = CellDataType.Number, IsDecimalCellDataType = true,
                AlingContent = AlingContent.End, Sortable = true,
                Aggregate = GridAggregate.Sum, AggregateLabel = "Σ",
                AggregateFormatFn = (value, _) => value is decimal total ? total.ToString("#,0.00", CultureInfo.InvariantCulture) : "",
            },
            new()
            {
                ColumnId = 5, ColumnOrder = 5, HeaderName = s.Text("Company"), DataField = "Company", Width = 180, CanGrow = 1,
                CellDataFn = x => x.RowData!.Company, CellDataType = CellDataType.Text, EnableSimpleFilter = true,
            },
            new()
            {
                ColumnId = 6, ColumnOrder = 6, HeaderName = "Registered", DataField = "Registered", Width = 160, CanGrow = 1,
                CellDataFn = x => x.RowData!.Registered, CellDataType = CellDataType.Date, Sortable = true,
                Aggregate = GridAggregate.Max, AggregateLabel = "max",
            },
            // No width of its own: the grid's ColumnWidth.
            new()
            {
                ColumnId = 7, ColumnOrder = 7, HeaderName = s.Text("IsActive"), DataField = "IsActive", CanGrow = 1,
                CellDataFn = x => x.RowData!.IsActive, CellDataType = CellDataType.Boolean, EnableSimpleFilter = true,
            },
        };
        GridSamples.TranslateHeadersOnLanguageChange(s, () => columns);

        var data = new Signal<IEnumerable<SamplePerson>>(new List<SamplePerson>());
        var loading = new Signal<bool>(true);
        var resized = new Signal<string>("");
        var maximized = new Signal<bool>(false);
        var userToggles = new Signal<int>(0);
        var groups = new Signal<string>("");
        var disposed = false;
        OnCleanup(() => disposed = true);
        _ = Load(wait: false);

        // The grid shows its loading status until the rows arrive; Reload waits a moment so that it can be seen.
        async System.Threading.Tasks.Task Load(bool wait)
        {
            loading.Value = true;
            if (wait) await System.Threading.Tasks.Task.Delay(1200);
            var persons = await SampleData.GetPersonsAsync();
            if (disposed) return;
            options.NumberOfRows = persons.Count;
            Scheduler.Batch(() =>
            {
                data.Value = new List<SamplePerson>(persons);
                loading.Value = false;
            });
        }

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(() => data.Value),
            GridColumns = new(columns),
            GridOptions = new(options),
            GroupGridColumn = new(new GridColumn<SamplePerson> { Height = 48, Width = 180, CanGrow = 0 }),
            Loading = new(() => loading.Value),
            OnColumnResized = change => resized.Value = change.DataField + ": " + change.Width.ToString(CultureInfo.InvariantCulture) + "px",
            // The grid's button and Escape write the same signal the toolbar's button does; only they are counted.
            Maximized = maximized,
            MaximizedChanged = _ => userToggles.Value++,
        };
        return new DemoPage
        {
            Id = "demo-grid-totals-detail",
            Fill = true,
            Title = () => T("Totales y detalle de fila", "Totals and row detail"),
            Category = () => s["GridPages.ComponentsData"],
            Description = () => T(
                "Agregados por columna en la fila de totales y en las filas de grupo, y un panel de detalle bajo cada fila. Filtra o agrupa: los totales siguen a las filas filtradas. El paginador ofrece tamaños de página y el grid muestra su estado de carga al recargar. Todas las columnas se redimensionan, arrastrando su borde o con las flechas sobre él, y las flechas mueven el foco por las celdas de las tres zonas y las filas de grupo.",
                "Column aggregates in the totals row and in group rows, and a detail panel under each row. Filter or group: the totals follow the filtered rows. The paginator offers page sizes, and the grid shows its loading status on reload. Every column can be resized, by dragging its edge or with the arrow keys on it, and the arrow keys move the focus through the cells of the three zones and the group rows."),
            ChildContent = new Slot(() => Spread(
                Div(Id("totals-detail-toolbar"), Style("flex: 0 0 auto; padding-bottom: 8px; display: flex; align-items: center; gap: 12px;"),
                    new Components.Button.DnetButton
                    {
                        Size = Components.Button.DnetButtonSize.Small, ButtonType = "button", OnClick = () => _ = Load(wait: true),
                        ChildContent = new Slot(() => Text(() => T("Recargar", "Reload"))),
                    },
                    new Components.Button.DnetButton
                    {
                        Size = Components.Button.DnetButtonSize.Small, ButtonType = "button", OnClick = () => maximized.Value = true,
                        ChildContent = new Slot(() => Text(() => T("Maximizar", "Maximize"))),
                    },
                    new Components.Button.DnetButton
                    {
                        Size = Components.Button.DnetButtonSize.Small, ButtonType = "button",
                        OnClick = () => groups.Value = string.Join(", ", grid.GetSearchModel().GroupByColumns),
                        ChildContent = new Slot(() => Text(() => T("Ver agrupado", "Show groups"))),
                    },
                    // The grouped columns of the search model, when asked, and the user's own maximize and restore actions.
                    Span(Id("totals-detail-groups"), Text(() => groups.Value)),
                    Span(Id("totals-detail-maximized"), Text(() => (maximized.Value ? "max" : "normal") + " / " + userToggles.Value.ToString(CultureInfo.InvariantCulture))),
                    // The last column the user resized (OnColumnResized).
                    Span(Id("totals-detail-resized"), Attr("aria-live", "polite"), Text(() => resized.Value))),
                Div(Class("sample-grid-host"), grid))),
        }.Render();
    }

    // "$3,821.39" in the sample data.
    private static decimal Balance(SamplePerson person) =>
        decimal.TryParse(person.Balance.Replace("$", "").Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var balance) ? balance : 0m;

    private static Node Detail(SamplePerson person, Func<string, string, string> t) =>
        Div(Class("grid-detail-sample"), Style("display: grid; grid-template-columns: max-content 1fr; gap: 4px 16px; line-height: 1.4; white-space: normal;"),
            Strong(Text(() => t("Saludo", "Greeting"))), Span(person.Greeting),
            Strong(Text(() => t("Correo", "Email"))), Span(person.Email),
            Strong(Text(() => t("Teléfono", "Phone"))), Span(person.Phone),
            Strong(Text(() => t("Dirección", "Address"))), Span(person.Address),
            Strong(Text(() => t("Fruta favorita", "Favorite fruit"))), Span(person.FavoriteFruit));
}
