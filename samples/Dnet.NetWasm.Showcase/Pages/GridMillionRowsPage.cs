using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Enums;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/MillionRowsExample — Interactive 1,000,000 rows × 20 columns BlgGrid showcase.</summary>
internal sealed class GridMillionRowsPage : Component
{
    private const int RowCount = 1_000_000;
    private const string HostId = "million-rows-grid-host";

    private static readonly string[] FirstNames =
        ["Elena", "Mateo", "Sofia", "Lucas", "Valeria", "Daniel", "Camila", "Adrian", "Lucia", "Hugo",
         "Paula", "Martin", "Clara", "Diego", "Alba", "Pablo", "Nora", "Leo", "Julia", "Bruno"];

    private static readonly string[] LastNames =
        ["Garcia", "Silva", "Mendez", "Navarro", "Ortega", "Vargas", "Castro", "Rojas", "Paredes", "Serrano",
         "Molina", "Delgado", "Cortes", "Herrera", "Vega", "Ramos", "Flores", "Medina", "Cano", "Ibarra"];

    private static readonly string[] Departments =
        ["Engineering", "Finance", "Operations", "Sales", "Product", "Design", "Security", "Analytics", "Support", "Legal"];

    private static readonly string[] Roles =
        ["Principal", "Staff", "Senior", "Lead", "Manager", "Analyst", "Architect", "Specialist", "Director", "Engineer"];

    private static readonly string[] Cities =
        ["Madrid", "Barcelona", "London", "New York", "Austin", "Mexico City", "Bogota", "Santiago", "Lima", "Buenos Aires"];

    private static readonly string[] Countries =
        ["Spain", "Spain", "UK", "USA", "USA", "Mexico", "Colombia", "Chile", "Peru", "Argentina"];

    private static readonly string[] Statuses = ["Active", "Remote", "On Leave", "Contract"];

    private static readonly string[] Managers =
        ["A. Morales", "C. Ruiz", "E. Torres", "F. Romero", "G. Alonso", "I. Navarro",
         "J. Dominguez", "L. Suarez", "M. Gil", "P. Blanco", "R. Castro", "S. Marin"];

    private static readonly string[] Quarters = ["Q1", "Q2", "Q3", "Q4"];

    private static readonly double[] Ratings =
        [2.5, 2.6, 2.7, 2.8, 2.9, 3.0, 3.1, 3.2, 3.3, 3.4, 3.5, 3.6, 3.7,
         3.8, 3.9, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.7, 4.8, 4.9, 5.0];

    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        var s = Inject<SampleLocalizer>();

        bool IsEn() => localizer.Culture.Language == "en";
        string T(string es, string en) => IsEn() ? en : es;

        var buildAndMountMs = new Signal<double>(0);
        var mountedCells = new Signal<int>(0);
        var lastAction = new Signal<string>("—");

        var rows = GenerateRows();
        var columns = CreateColumns();

        var options = new GridOptions<SamplePerson>
        {
            RowHeight = 40,
            HeaderHeight = 48,
            Pagination = false,
            SuppressPaginationPanel = true,
            UseVirtualization = true,
            EnableFilter = true,
            EnableAdvancedFilter = true,
            SuppressFilterRow = false,
            EnableSorting = true,
            EnableGrouping = true,
            GroupDefaultExpanded = false,
            EnableMaximize = true,
            DefaultAdvancedFilterOperator = FilterOperator.Contains,
            RowSelectionType = RowSelectionType.Multiple,
            RowKeySelector = static r => r.Index!,
            NumberOfRows = RowCount,
        };

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(rows),
            GridColumns = new(columns),
            GridOptions = new(options),
            GroupGridColumn = new(new GridColumn<SamplePerson> { Width = 180, Height = 40 }),
        };

        var sw = Stopwatch.StartNew();
        OnMount(() =>
        {
            sw.Stop();
            Scheduler.Batch(() =>
            {
                buildAndMountMs.Value = sw.Elapsed.TotalMilliseconds;
                mountedCells.Value = grid.GetDiagnostics().MountedCellCount;
                lastAction.Value = T("Listo", "Ready");
            });
        });

        async Task UpdateBatchAsync()
        {
            var start = BrowserPreferences.GetGridVisibleStart(HostId);
            var opSw = Stopwatch.StartNew();
            var next = new List<SamplePerson>(rows);
            var end = Math.Min(rows.Count, start + 1_000);
            for (var i = start; i < end; i++)
            {
                var copy = next[i].Copy();
                copy.Sales = Math.Round((copy.Sales ?? 0) + 125.50, 2);
                copy.IntMetricA += 250;
                copy.MetricA = Math.Min(5.0, Math.Round(copy.MetricA + 0.05, 2));
                copy.IntMetricC += 1;
                next[i] = copy;
            }

            rows = next;
            await grid.SetRowDataAsync(next);
            opSw.Stop();
            Scheduler.Batch(() =>
            {
                mountedCells.Value = grid.GetDiagnostics().MountedCellCount;
                lastAction.Value = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1:0.0} ms)",
                    T("1.000 filas actualizadas", "1,000 rows updated"),
                    opSw.Elapsed.TotalMilliseconds);
            });
        }

        void Jump(double ratio, string esLabel, string enLabel)
        {
            var opSw = Stopwatch.StartNew();
            BrowserPreferences.ScrollGridToRatio(HostId, ratio);
            opSw.Stop();
            Scheduler.Batch(() =>
            {
                mountedCells.Value = grid.GetDiagnostics().MountedCellCount;
                lastAction.Value = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1:0.0} ms)",
                    T(esLabel, enLabel),
                    opSw.Elapsed.TotalMilliseconds);
            });
        }

        var content = Div(Class("grid-perf-shell"),
            Div(Class("grid-perf-metrics"),
                Kpi(() => T("Filas × Columnas", "Rows × Columns"), () => localizer.Culture.FormatInteger(RowCount) + " × 20"),
                Kpi(() => T("Celdas totales", "Total cells"), () => localizer.Culture.FormatInteger(RowCount * 20)),
                Kpi(() => T("Celdas DOM montadas", "Mounted DOM cells"), () => localizer.Culture.FormatInteger(mountedCells.Value)),
                Kpi(() => T("Carga inicial", "Initial mount"), () => buildAndMountMs.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms"),
                Kpi(() => T("Última acción", "Last action"), () => lastAction.Value)),
            Div(Class("grid-perf-toolbar"),
                Div(Class("grid-perf-group"),
                    Button(Type("button"), Id("million-update-1k"), Class("grid-perf-btn active"),
                        OnClick(() => _ = UpdateBatchAsync()),
                        Text(() => T("Actualizar 1.000 filas", "Update 1,000 rows"))),
                    Button(Type("button"), Id("million-jump-top"), Class("grid-perf-btn"),
                        OnClick(() => Jump(0.0, "Ir a fila #1", "Jump to row #1")),
                        Text(() => T("Ir a #1", "Jump #1"))),
                    Button(Type("button"), Id("million-jump-mid"), Class("grid-perf-btn"),
                        OnClick(() => Jump(0.5, "Ir a fila #500.000", "Jump to row #500,000")),
                        Text(() => T("Ir a #500.000", "Jump #500,000"))),
                    Button(Type("button"), Id("million-jump-end"), Class("grid-perf-btn"),
                        OnClick(() => Jump(1.0, "Ir a fila #1.000.000", "Jump to row #1,000,000")),
                        Text(() => T("Ir a #1.000.000", "Jump #1,000,000"))))),
            Div(Id(HostId), Class("grid-perf-host"), grid));

        return new DemoPage
        {
            Id = "demo-million-rows",
            Fill = true,
            Title = () => T("1.000.000 de filas × 20 columnas", "1,000,000 Rows × 20 Columns"),
            Category = () => s["GridPages.ComponentsData"],
            Description = () => T(
                "Un millón de registros reales (20 millones de celdas) virtualizados en cliente con ordenación, filtrado simple y avanzado, agrupación y actualizaciones incrementales instantáneas.",
                "One million live client-side records (20 million cells) virtualized with instant sorting, simple & advanced filtering, grouping, and incremental updates."),
            ChildContent = new Slot(() => content),
        }.Render();
    }

    private static Node Kpi(Func<string> label, Func<string> value) =>
        Div(Class("grid-perf-kpi"),
            Span(Class("grid-perf-kpi-label"), Text(label)),
            Span(Class("grid-perf-kpi-value"), Text(value)));

    private static List<SamplePerson> GenerateRows()
    {
        var list = new List<SamplePerson>(RowCount);
        Span<char> codeBuf = stackalloc char[10];
        codeBuf[0] = 'E';
        codeBuf[1] = 'M';
        codeBuf[2] = 'P';
        codeBuf[3] = '-';

        Span<char> emailBuf = stackalloc char[24];
        "emp-000000@datalnet.demo".AsSpan().CopyTo(emailBuf);

        for (var i = 0; i < RowCount; i++)
        {
            var id = i + 1;
            string code;
            string email;
            if (id < 1_000_000)
            {
                var n = id;
                var d9 = (char)('0' + n % 10); n /= 10;
                var d8 = (char)('0' + n % 10); n /= 10;
                var d7 = (char)('0' + n % 10); n /= 10;
                var d6 = (char)('0' + n % 10); n /= 10;
                var d5 = (char)('0' + n % 10); n /= 10;
                var d4 = (char)('0' + n % 10);
                codeBuf[4] = d4; codeBuf[5] = d5; codeBuf[6] = d6; codeBuf[7] = d7; codeBuf[8] = d8; codeBuf[9] = d9;
                emailBuf[4] = d4; emailBuf[5] = d5; emailBuf[6] = d6; emailBuf[7] = d7; emailBuf[8] = d8; emailBuf[9] = d9;
                code = new string(codeBuf);
                email = new string(emailBuf);
            }
            else
            {
                var idText = id.ToString(CultureInfo.InvariantCulture);
                code = "EMP-" + idText;
                email = "emp-" + idText + "@datalnet.demo";
            }

            var cityIdx = (int)((i * 31L + 7) % Cities.Length);
            var salaryRaw = 42_000 + (int)((i * 7919L + 13) % 135_000);
            list.Add(new SamplePerson
            {
                Index = id,
                PersonId = code,
                Email = email,
                Name = FirstNames[i % FirstNames.Length],
                LastName = LastNames[(i / 7) % LastNames.Length],
                Company = Departments[i % Departments.Length],
                Greeting = Roles[(i / 3) % Roles.Length],
                Address = Cities[cityIdx],
                Gender = Countries[cityIdx],
                Sales = Math.Round(salaryRaw + ((i % 97) * 0.01), 2),
                IntMetricA = 2_000 + (int)((i * 997L) % 18_000),
                Age = 22 + (i % 43),
                IntMetricB = 1 + (i % 24),
                MetricA = Ratings[i % Ratings.Length],
                EyeColor = Statuses[i % Statuses.Length],
                IntMetricC = 1 + (i % 14),
                IntMetricD = 140 + (i % 45),
                Picture = Managers[i % Managers.Length],
                LongMetric = 2012 + (i % 15),
                FavoriteFruit = Quarters[i % Quarters.Length],
            });
        }

        return list;
    }

    private static List<GridColumn<SamplePerson>> CreateColumns()
    {
        var cols = new List<GridColumn<SamplePerson>>(20);
        void Add(string header, string field, int width, Func<SamplePerson, object> read,
            CellDataType type = CellDataType.Text, bool sortable = true, bool filter = true,
            bool group = false, bool isDecimal = false)
        {
            var id = cols.Count + 1;
            cols.Add(new GridColumn<SamplePerson>
            {
                ColumnId = id,
                ColumnOrder = id,
                HeaderName = header,
                DataField = field,
                Width = width,
                Height = 40,
                CellDataFn = p => read(p.RowData!),
                CellDataType = type,
                IsDecimalCellDataType = isDecimal,
                Sortable = sortable,
                EnableSimpleFilter = filter,
                EnableAdvancedFilter = filter,
                ShowGroupingButtons = group,
            });
        }

        Add("#", "Id", 100, static r => r.Index!, CellDataType.Number);
        Add("Code", "Code", 130, static r => r.PersonId, CellDataType.Text);
        Add("First Name", "FirstName", 130, static r => r.Name, CellDataType.Text);
        Add("Last Name", "LastName", 130, static r => r.LastName, CellDataType.Text);
        Add("Department", "Department", 140, static r => r.Company, CellDataType.Text, group: true);
        Add("Role", "Role", 130, static r => r.Greeting, CellDataType.Text, group: true);
        Add("City", "City", 135, static r => r.Address, CellDataType.Text);
        Add("Country", "Country", 120, static r => r.Gender, CellDataType.Text, group: true);
        Add("Salary", "Salary", 130, static r => r.Sales!, CellDataType.Number, isDecimal: true);
        Add("Bonus", "Bonus", 110, static r => r.IntMetricA, CellDataType.Number);
        Add("Age", "Age", 85, static r => r.Age!, CellDataType.Number);
        Add("Experience", "Experience", 110, static r => r.IntMetricB, CellDataType.Number);
        Add("Rating", "Rating", 95, static r => r.MetricA, CellDataType.Number, isDecimal: true);
        Add("Status", "Status", 110, static r => r.EyeColor, CellDataType.Text, group: true);
        Add("Projects", "Projects", 100, static r => r.IntMetricC, CellDataType.Number);
        Add("Hours/mo", "Hours", 105, static r => r.IntMetricD, CellDataType.Number);
        Add("Manager", "Manager", 135, static r => r.Picture, CellDataType.Text);
        Add("Email", "Email", 210, static r => r.Email, CellDataType.Text);
        Add("Hire Year", "HireYear", 105, static r => r.LongMetric, CellDataType.Number);
        Add("Quarter", "Quarter", 95, static r => r.FavoriteFruit, CellDataType.Text);
        return cols;
    }
}
