using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// Fixed-height, unpaged client-side grid for reproducible browser measurements. With <paramref name="typed"/> the number
/// columns the benchmark sorts and groups by also have a typed function (ADR-0031).
/// </summary>
internal sealed class GridPerformancePage(int count, bool wide = false, bool typed = false) : Component
{
    protected override Node Build()
    {
        var people = new List<SamplePerson>(count);
        for (var i = 0; i < count; i++)
        {
            // 7919 is coprime to every supported count, so Rank is a permutation.
            var rank = (int)((i * 7919L + 17) % count);
            var person = new SamplePerson
            {
                Index = rank,
                Name = (i % 10 == 9 ? "Match " : "Person ") + i.ToString(CultureInfo.InvariantCulture),
                Company = "Team " + (i % 10).ToString(CultureInfo.InvariantCulture),
            };
            if (wide) PopulateWideFields(person, i, rank);
            people.Add(person);
        }

        var columns = new List<GridColumn<SamplePerson>>
        {
            new() { ColumnId = 1, ColumnOrder = 1, HeaderName = "Name", DataField = "Name", Width = 200, Height = 40,
                CellDataFn = p => p.RowData!.Name, CellDataType = CellDataType.Text, EnableSimpleFilter = true },
            new() { ColumnId = 2, ColumnOrder = 2, HeaderName = "Rank", DataField = "Index", Width = 160, Height = 40,
                CellDataFn = p => p.RowData!.Index!, CellDataType = CellDataType.Number, Sortable = true,
                IntegerDataFn = typed ? p => p.Index : null },
            new() { ColumnId = 3, ColumnOrder = 3, HeaderName = "Company", DataField = "Company", Width = 200, Height = 40,
                CellDataFn = p => p.RowData!.Company, ShowGroupingButtons = true },
        };
        if (wide) AddWideColumns(columns, typed);

        var grid = new BlgGrid<SamplePerson>
        {
            GridData = new(people),
            GridOptions = new(new GridOptions<SamplePerson>
            {
                RowHeight = 40, HeaderHeight = 48, Pagination = false, SuppressPaginationPanel = true,
                UseVirtualization = true, EnableFilter = true, SuppressFilterRow = false,
                EnableSorting = true, EnableGrouping = true, GroupDefaultExpanded = false,
            }),
            GroupGridColumn = new(new GridColumn<SamplePerson> { Width = 160, Height = 40 }),
            GridColumns = new(columns),
        };
        var view = Div(Style("height: 560px"), grid);
        if (!wide) return view;
        // The wide fixtures also measure an update: 1,000 of the rows, the first ones, are replaced by copies with another greeting
        // and lower sales, below every other row's and the previous update's: in a view sorted by sales they move to the top.
        var updates = 0;
        // And what a run of operations in one page leaves in the managed heap: each click writes the reading's number, the
        // heap's bytes and the collections so far.
        var readings = 0;
        var heap = new Signal<string>("Heap");
        return Div(view,
            Button(Type("button"), Attr("data-grid-perf", "update"), OnClick(() => _ = UpdateRows()), "Update 1,000 rows"),
            Button(Type("button"), Attr("data-grid-perf", "heap"), OnClick(() => heap.Value = string.Create(CultureInfo.InvariantCulture,
                $"{++readings} {GC.GetTotalMemory(false)} {GC.CollectionCount(0)}")), Text(() => heap.Value)));

        async Task UpdateRows()
        {
            updates++;
            var next = new List<SamplePerson>(people);
            for (var i = 0; i < Math.Min(1_000, next.Count); i++)
            {
                var copy = next[i].Copy();
                copy.Greeting = "Updated";
                copy.Sales = -(i + 1) - 1_000 * (updates - 1);
                next[i] = copy;
            }

            people = next;
            await grid.SetRowDataAsync(next);
        }
    }

    private static void PopulateWideFields(SamplePerson p, int i, int rank)
    {
        var id = i.ToString(CultureInfo.InvariantCulture);
        p.PersonId = id;
        p.LastName = "Surname " + (i % 1000).ToString(CultureInfo.InvariantCulture);
        p.Email = "person" + id + "@example.test";
        p.Phone = "555-" + id;
        p.Age = 18 + i % 75;
        p.Balance = (i % 10000).ToString(CultureInfo.InvariantCulture);
        p.Address = id + " Example Street";
        p.IsActive = i % 2 == 0;
        p.EyeColor = i % 3 == 0 ? "Green" : "Brown";
        p.Gender = i % 2 == 0 ? "F" : "M";
        p.Registered = i % 2 == 0 ? "2025-01-01" : "2026-01-01";
        p.Latitude = i % 180 - 90;
        p.Longitude = i % 360 - 180;
        p.Greeting = i % 2 == 0 ? "Hello" : "Hola";
        p.FavoriteFruit = i % 3 == 0 ? "Pear" : "Apple";
        // Distinct decimal values: a sort by sales has one order.
        p.Sales = rank + 0.5;
        p.Picture = i % 2 == 0 ? "avatar-a" : "avatar-b";
    }

    private static void AddWideColumns(List<GridColumn<SamplePerson>> columns, bool typed)
    {
        void Add(string field, Func<SamplePerson, object> read, bool decimalSort = false, bool groups = false,
            Func<SamplePerson, long?>? integer = null, Func<SamplePerson, double?>? number = null)
        {
            var id = columns.Count + 1;
            columns.Add(new() { ColumnId = id, ColumnOrder = id, HeaderName = field, DataField = field,
                Width = 160, Height = 40, CellDataFn = p => read(p.RowData!), ShowGroupingButtons = groups,
                IntegerDataFn = typed ? integer : null, DecimalDataFn = typed ? number : null,
                CellDataType = decimalSort ? CellDataType.Number : CellDataType.None, IsDecimalCellDataType = decimalSort, Sortable = decimalSort });
        }

        Add(nameof(SamplePerson.PersonId), p => p.PersonId);
        Add(nameof(SamplePerson.LastName), p => p.LastName);
        Add(nameof(SamplePerson.Email), p => p.Email);
        Add(nameof(SamplePerson.Phone), p => p.Phone);
        // An integer column that groups: 75 ages.
        Add(nameof(SamplePerson.Age), p => p.Age!, groups: true, integer: p => p.Age);
        Add(nameof(SamplePerson.Balance), p => p.Balance);
        Add(nameof(SamplePerson.Address), p => p.Address);
        Add(nameof(SamplePerson.IsActive), p => p.IsActive);
        Add(nameof(SamplePerson.EyeColor), p => p.EyeColor);
        Add(nameof(SamplePerson.Gender), p => p.Gender);
        Add(nameof(SamplePerson.Registered), p => p.Registered);
        Add(nameof(SamplePerson.Latitude), p => p.Latitude!);
        Add(nameof(SamplePerson.Longitude), p => p.Longitude!);
        Add(nameof(SamplePerson.Greeting), p => p.Greeting);
        Add(nameof(SamplePerson.FavoriteFruit), p => p.FavoriteFruit);
        Add(nameof(SamplePerson.Sales), p => p.Sales!, decimalSort: true, number: p => p.Sales);
        Add(nameof(SamplePerson.Picture), p => p.Picture);
    }
}
