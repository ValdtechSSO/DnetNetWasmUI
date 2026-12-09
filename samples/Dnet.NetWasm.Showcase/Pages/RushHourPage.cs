using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

internal sealed class RushHourPage : Component
{
    private static readonly string[] Names = ["Central", "Mercado", "Ópera", "Jardines", "Alameda", "Norte",
        "Museo", "Talleres", "Ribera", "Lonja", "Puerto", "Sol", "Archivo", "Mirador", "Colina", "Prado", "Teatro", "Feria"];

    private sealed record Station(int Id, string Name, string Line, int Passengers);
    private sealed record Snapshot(int Population, int Ana, int Destination, long Trips, long Diversions, int[] Loads, int Rate, int Fps);

    protected override Node Build()
    {
        var localizer = Inject<SampleLocalizer>();
        string T(string es, string en) => localizer.Culture.Language == "en" ? en : es;
        string Number(long n) => localizer.Culture.FormatInteger(n, grouped: true);
        var population = new Signal<int>(1000);
        var target = new Signal<int>(1000);
        var closed = new Signal<bool>(false);
        var paused = new Signal<bool>(false);
        var follow = new Signal<bool>(false);
        var station = new Signal<int>(0);
        var error = new Signal<string>("");
        var state = new Signal<Snapshot>(new(0, 11, 1, 0, 0, new int[18], 0, 0));
        void Configure() => RushHourBrowser.Configure(population.Peek(), target.Peek(), closed.Peek(), paused.Peek(), follow.Peek(), station.Peek());
        void SelectStation(int id)
        {
            station.Value = id;
            follow.Value = false;
            Configure();
        }

        GridColumn<Station> Column(int id, string name, Func<Station, object> read, CellDataType type, int width) => new()
        {
            ColumnId = id, ColumnOrder = id, DataField = id == 1 ? "Name" : id == 2 ? "Line" : "Passengers",
            HeaderName = name, CellDataFn = p => read(p.RowData!), CellDataType = type, Width = width,
            Sortable = true, EnableSimpleFilter = true
        };
        var grid = new BlgGrid<Station>
        {
            GridData = new(new List<Station>()),
            GridColumns = new(new List<GridColumn<Station>> {
                Column(1, T("Estación","Station"), r => r.Name, CellDataType.Text, 250),
                Column(2, T("Línea","Line"), r => r.Line, CellDataType.Text, 155),
                Column(3, T("Pasajeros","Passengers"), r => r.Passengers, CellDataType.Number, 200) }),
            GridOptions = new(new GridOptions<Station> { Pagination = false, SuppressPaginationPanel = true,
                EnableFilter = true, EnableSorting = true, SuppressFilterRow = false, RowKeySelector = r => r.Id,
                HeaderHeight = 38, RowHeight = 34, UseVirtualization = true }),
            OnRowClicked = row => { if (row.RowData is { } item) SelectStation(item.Id); }
        };
        JSSubscription? subscription = null;
        static int Read(string s) => int.Parse(s, CultureInfo.InvariantCulture);
        void Receive(string value)
        {
            if (value.StartsWith("error|", StringComparison.Ordinal)) { error.Value = value.Substring(6); return; }
            if (value.StartsWith("station|", StringComparison.Ordinal)) { SelectStation(Read(value.Substring(8))); return; }
            var parts = value.Split('|');
            var snapshot = new Snapshot(Read(parts[0]), Read(parts[1]), Read(parts[2]), long.Parse(parts[3], CultureInfo.InvariantCulture), long.Parse(parts[4], CultureInfo.InvariantCulture),
                Array.ConvertAll(parts[5].Split(','), Read), Read(parts[6]), Read(parts[7]));
            var rows = new List<Station>();
            var count = snapshot.Population < 10_000 ? 12 : 18;
            for (var i = 0; i < count; i++)
                rows.Add(new(i, Names[i], count == 18 && (i == 0 || i == 5) ? "L1 / L2" : i < 12 ? "L1" : "L2", snapshot.Loads[i]));
            Scheduler.Batch(() => state.Value = snapshot);
            _ = grid.SetRowDataAsync(rows);
        }
        OnMount(() => { subscription = RushHourBrowser.Start(string.Join("|", Names), Receive); Configure(); });
        OnCleanup(() => subscription?.Dispose());

        Node Choice(string label, int value, Signal<int> signal, bool isPopulation = false) =>
            Button(Type("button"), Attr("aria-pressed", () => signal.Value == value ? "true" : "false"),
                OnClick(() => {
                    if (isPopulation && value < 10_000 && station.Peek() >= 12) station.Value = 0;
                    signal.Value = value;
                    Configure();
                }), label);
        Node Metric(string label, string id, Func<string> value) =>
            Div(Class("rh-metric"), Span(label), El("strong", Id(id), Text(value)));
        int inspected() => follow.Value ? state.Value.Ana : station.Value;

        return Div(Id("rush-hour"), Class("rh-city"),
            Div(Class("rh-title"),
                Div(El("h1", Text(() => T("La ciudad en hora punta", "Rush Hour City"))),
                    El("p", Text(() => T("Abre la red, sigue a Ana y desvía el tráfico al cerrar Central.",
                        "Grow the network, follow Ana and reroute passengers by closing Central.")))),
                Button(Type("button"), Id("rh-pause"), Class("rh-button"), OnClick(() => { paused.Value = !paused.Peek(); Configure(); }),
                    Text(() => paused.Value ? T("Reanudar","Resume") : T("Pausar","Pause")))),
            Div(Class("rh-controls"),
                Div(Span(Class("rh-label"), Text(() => T("Pasajeros por escenario","Scenario population"))),
                    Div(Class("rh-choices"), Choice("1K", 1000, population, true), Choice("10K", 10_000, population, true),
                        Choice("100K", 100_000, population, true), Choice("1M", 1_000_000, population, true))),
                Div(Span(Class("rh-label"), Text(() => T("Objetivo de movimientos/s","Target moves/s"))),
                    Div(Class("rh-choices"), Choice("1K/s", 1000, target), Choice("50K/s", 50_000, target), Choice("1M/s", 1_000_000, target)))),
            Div(Class("rh-atlas"),
                Div(Class("rh-maphead"), Div(Span(Class("rh-symbol"), "M"), El("h2", Text(() => T("Plano de la red", "Network map")))),
                    Div(Button(Type("button"), Class("rh-button"), Id("rh-follow"), Attr("aria-pressed", () => follow.Value ? "true" : "false"),
                        OnClick(() => { follow.Value = !follow.Peek(); Configure(); }), Text(() => follow.Value ? T("Ver toda la red","Show network") : T("Seguir a Ana","Follow Ana"))),
                    Span(Class("rh-live"), Text(() => error.Value != "" ? T("Error del motor","Engine error") : state.Value.Population == 0 ?
                        T("Cargando…","Loading…") : paused.Value ? T("En pausa","Paused") : T("En directo","Live"))))),
                El("canvas", Id("rh-map"), Attr("role", "img"), Attr("aria-label", () => T("Plano del metro. Selecciona estaciones en la tabla inferior.",
                    "Metro map. Select stations in the table below."))),
                Div(Class("rh-mapfoot"), Div(Span(Class("rh-key l1"), "L1 · Circular"),
                    Span(Class(() => state.Value.Population >= 10_000 ? "rh-key l2" : "rh-hidden"), "L2 · Transversal")),
                    Span(Text(() => state.Value.Population >= 10_000 ? T("18 estaciones", "18 stations") : T("12 estaciones", "12 stations"))))),
            Div(Class("rh-incident"),
                Div(El("strong", Text(() => closed.Value ? T("Central cerrada", "Central closed") : T("Estación Central", "Central station"))),
                    Span(Text(() => closed.Value ? T("Los trenes pasan de largo. Desvíos: ", "Trains skip Central. Diversions: ") + Number(state.Value.Diversions)
                        : T("Cierra la estación para activar los desvíos.", "Close the station to trigger diversions.")))),
                Button(Type("button"), Id("rh-incident"), Class("rh-button"), Attr("aria-pressed", () => closed.Value ? "true" : "false"),
                    OnClick(() => { closed.Value = !closed.Peek(); Configure(); }), Text(() => closed.Value ? T("Reabrir Central","Reopen Central") : T("Cerrar Central","Close Central")))),
            Div(Class("rh-stats"),
                Metric(T("Pasajeros activos","Active passengers"), "rh-population", () => Number(state.Value.Population)),
                Metric(T("Viajes completados","Completed trips"), "rh-trips", () => Number(state.Value.Trips)),
                Metric(T("Movimientos/s","Moves/s"), "rh-rate", () => Number(state.Value.Rate)),
                Metric(T("Fotogramas/s","Frames/s"), "rh-fps", () => Number(state.Value.Fps))),
            Div(Class("rh-detail"),
                Div(Class("rh-board"), El("h2", Text(() => T("Estaciones", "Stations"))), Div(Id("rh-grid"), grid.Render())),
                El("aside", Class("rh-inspector"),
                    Span(Class("rh-label"), Text(() => follow.Value ? T("Pasajera en seguimiento","Passenger tracking") : T("Estación seleccionada","Selected station"))),
                    El("h2", Id("rh-station"), Text(() => (follow.Value ? "Ana · " : "") + Names[inspected()])),
                    El("p", Text(() => follow.Value ? T("Destino: ","Destination: ") + Names[state.Value.Destination] :
                        Number(state.Value.Loads[inspected()]) + T(" pasajeros en esta estación.", " passengers at this station."))),
                    El("p", Class("rh-note"), Text(() => T("Cada escenario inicia viajes nuevos. A partir de 10.000 pasajeros abre la segunda línea.",
                        "Each scenario starts fresh journeys. The second line opens at 10,000 passengers."))))),
            Div(Attr("role","alert"), Text(() => error.Value)));
    }
}
