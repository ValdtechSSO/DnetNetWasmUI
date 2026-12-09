using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Components.Grid;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /RushHour — a metro with up to 1,000,000 passengers. The C# engine (RushHour.Engine) moves them stop by stop along shortest
/// routes, in a dedicated Web Worker so the page keeps its frame rate, or on the page to show what that costs. The map
/// (rush-hour/city.mjs) draws the crowd flowing on each track, the trains, congestion and a day whose rush hours drive the demand.
/// </summary>
internal sealed class RushHourPage : Component
{
    private static readonly string[] Names = ["Central", "Mercado", "Ópera", "Jardines", "Alameda", "Norte",
        "Museo", "Talleres", "Ribera", "Lonja", "Puerto", "Sol", "Archivo", "Mirador", "Colina", "Prado", "Teatro", "Feria"];

    private sealed record Station(int Id, string Name, string Line, int Passengers);

    private sealed record Snapshot(int Population, int Ana, int Destination, long Trips, long Diversions, int[] Loads, int Rate, int Fps,
        double ComputeMs, double WorstFrameMs, double Hour, int PerDot, bool MainThread);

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
        var mainThread = new Signal<bool>(false);
        var station = new Signal<int>(0);
        var error = new Signal<string>("");
        var state = new Signal<Snapshot>(new(0, 11, 1, 0, 0, new int[18], 0, 0, 0, 0, 7, 1, false));
        void Configure() => RushHourBrowser.Configure(population.Peek(), target.Peek(), closed.Peek(), paused.Peek(), follow.Peek(),
            station.Peek(), mainThread.Peek());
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
            Sortable = true, EnableSimpleFilter = true,
        };
        var grid = new BlgGrid<Station>
        {
            GridData = new(new List<Station>()),
            GridColumns = new(new List<GridColumn<Station>>
            {
                Column(1, T("Estación", "Station"), r => r.Name, CellDataType.Text, 250),
                Column(2, T("Línea", "Line"), r => r.Line, CellDataType.Text, 155),
                Column(3, T("Pasajeros", "Passengers"), r => r.Passengers, CellDataType.Number, 200),
            }),
            GridOptions = new(new GridOptions<Station>
            {
                Pagination = false, SuppressPaginationPanel = true,
                EnableFilter = true, EnableSorting = true, SuppressFilterRow = false, RowKeySelector = r => r.Id,
                HeaderHeight = 38, RowHeight = 34, UseVirtualization = true,
            }),
            OnRowClicked = row => { if (row.RowData is { } item) SelectStation(item.Id); },
        };
        JSSubscription? subscription = null;
        static int Read(string s) => int.Parse(s, CultureInfo.InvariantCulture);
        static double ReadDouble(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        void Receive(string value)
        {
            if (value.StartsWith("error|", StringComparison.Ordinal)) { error.Value = value.Substring(6); return; }
            if (value.StartsWith("station|", StringComparison.Ordinal)) { SelectStation(Read(value.Substring(8))); return; }
            var parts = value.Split('|');
            var snapshot = new Snapshot(Read(parts[0]), Read(parts[1]), Read(parts[2]),
                long.Parse(parts[3], CultureInfo.InvariantCulture), long.Parse(parts[4], CultureInfo.InvariantCulture),
                Array.ConvertAll(parts[5].Split(','), Read), Read(parts[6]), Read(parts[7]),
                ReadDouble(parts[8]), ReadDouble(parts[9]), ReadDouble(parts[10]), Read(parts[11]), parts[12] == "1");
            var rows = new List<Station>();
            var count = snapshot.Population < 10_000 ? 12 : 18;
            for (var i = 0; i < count; i++)
                rows.Add(new(i, Names[i], count == 18 && (i == 0 || i == 5) ? "L1 / L2" : i < 12 ? "L1" : "L2", snapshot.Loads[i]));
            Scheduler.Batch(() => state.Value = snapshot);
            _ = grid.SetRowDataAsync(rows);
        }

        OnMount(() =>
        {
            var labels = string.Join("|", Names) + "|Web Worker|" + T("Hilo principal", "Main thread");
            subscription = RushHourBrowser.Start(labels, Receive);
            Configure();
        });
        OnCleanup(() => subscription?.Dispose());

        Node Choice(string label, int value, Signal<int> signal, bool isPopulation = false) =>
            Button(Type("button"), Attr("aria-pressed", () => signal.Value == value ? "true" : "false"),
                OnClick(() =>
                {
                    if (isPopulation && value < 10_000 && station.Peek() >= 12) station.Value = 0;
                    signal.Value = value;
                    Configure();
                }), label);
        Node EngineChoice(string id, Func<string> label, bool value) =>
            Button(Type("button"), Id(id), Attr("aria-pressed", () => mainThread.Value == value ? "true" : "false"),
                OnClick(() => { mainThread.Value = value; Configure(); }), Text(label));
        Node Metric(Func<string> label, string id, Func<string> value, Func<string>? note = null) =>
            Div(Class("rh-metric"), Span(Text(label)), El("strong", Id(id), Text(value)),
                note is null ? Spread() : El("small", Text(note)));
        Node Step(string number, Func<string> text) =>
            Li(Span(Class("rh-step"), number), Span(Text(text)));
        int Inspected() => follow.Value ? state.Value.Ana : station.Value;
        string Phase(double hour) => hour switch
        {
            < 5 => T("Madrugada: la red casi vacía", "Small hours: an almost empty network"),
            < 7 => T("Amanecer: la ciudad despierta", "Dawn: the city wakes up"),
            < 10 => T("Hora punta de mañana: todos van al centro", "Morning rush: everyone heads downtown"),
            < 17 => T("Día: viajes repartidos", "Daytime: trips everywhere"),
            < 20 => T("Hora punta de tarde: vuelta a casa", "Evening rush: everyone heads home"),
            _ => T("Noche: la demanda cae", "Night: demand drops"),
        };

        return Div(Id("rush-hour"), Class("rh-city"),
            Div(Class("rh-hero"),
                Div(Class("rh-title"),
                    Div(
                        Span(Class("rh-eyebrow"), Text(() => T("Demo · C# en un Web Worker", "Demo · C# in a Web Worker"))),
                        El("h1", Text(() => T("La ciudad en hora punta", "Rush Hour City"))),
                        El("p", Text(() => T(
                            "Un metro con hasta 1.000.000 de pasajeros. Cada uno tiene origen y destino y avanza estación a estación por la ruta más corta. El motor en C# hace hasta 50 millones de movimientos por segundo en un Web Worker, así la página sigue fluida.",
                            "A metro with up to 1,000,000 passengers. Each one has an origin and a destination and moves stop by stop along the shortest route. The C# engine makes up to 50 million moves a second in a Web Worker, so the page stays smooth.")))),
                    Div(Class("rh-title-actions"),
                        new DemoInsightButton { Insight = DemoInsights.RushHour }.Render(),
                        Button(Type("button"), Id("rh-pause"), Class("rh-button"), OnClick(() => { paused.Value = !paused.Peek(); Configure(); }),
                            Text(() => paused.Value ? T("Reanudar", "Resume") : T("Pausar", "Pause"))))),
                El("ol", Class("rh-steps"),
                    Step("1", () => T("Sube a 1M pasajeros y 50M/s.", "Go to 1M passengers and 50M/s.")),
                    Step("2", () => T("Cierra Central y mira cómo se desvía la multitud.", "Close Central and watch the crowd reroute.")),
                    Step("3", () => T("Pasa el motor al hilo principal y compara los fotogramas.", "Move the engine to the main thread and compare the frames.")))),
            Div(Class("rh-controls"),
                Div(Span(Class("rh-label"), Text(() => T("Pasajeros", "Scenario population"))),
                    Div(Class("rh-choices"), Choice("1K", 1000, population, true), Choice("10K", 10_000, population, true),
                        Choice("100K", 100_000, population, true), Choice("1M", 1_000_000, population, true))),
                Div(Span(Class("rh-label"), Text(() => T("Capacidad en hora punta", "Target moves/s"))),
                    Div(Class("rh-choices"), Choice("1K/s", 1000, target), Choice("50K/s", 50_000, target), Choice("1M/s", 1_000_000, target),
                        Choice("10M/s", 10_000_000, target), Choice("50M/s", 50_000_000, target))),
                Div(Span(Class("rh-label"), Text(() => T("Motor C#", "C# engine"))),
                    Div(Class("rh-choices rh-engine"),
                        EngineChoice("rh-engine-worker", () => "Web Worker", false),
                        EngineChoice("rh-engine-main", () => T("Hilo principal", "Main thread"), true)))),
            Div(Class("rh-atlas"),
                Div(Class("rh-maphead"),
                    Div(Span(Class("rh-symbol"), "M"), El("h2", Text(() => T("Plano de la red", "Network map"))),
                        Span(Id("rh-phase"), Class("rh-phase"), Text(() => Phase(state.Value.Hour)))),
                    Div(Button(Type("button"), Class("rh-button"), Id("rh-follow"), Attr("aria-pressed", () => follow.Value ? "true" : "false"),
                            OnClick(() => { follow.Value = !follow.Peek(); Configure(); }),
                            Text(() => follow.Value ? T("Ver toda la red", "Show network") : T("Seguir a Ana", "Follow Ana"))),
                        Span(Class(() => paused.Value || error.Value != "" ? "rh-live off" : "rh-live"),
                            Text(() => error.Value != "" ? T("Error del motor", "Engine error") : state.Value.Population == 0 ?
                                T("Cargando…", "Loading…") : paused.Value ? T("En pausa", "Paused") : T("En directo", "Live"))))),
                El("canvas", Id("rh-map"), Attr("role", "img"), Attr("aria-label", () => T(
                    "Plano del metro: pasajeros fluyendo por las vías, trenes y estaciones coloreadas por congestión. Selecciona estaciones en la tabla inferior.",
                    "Metro map: passengers flowing along the tracks, trains and stations coloured by congestion. Select stations in the table below."))),
                Div(Class("rh-mapfoot"),
                    Div(Span(Class("rh-key l1"), "L1 · Circular"),
                        Span(Class(() => state.Value.Population >= 10_000 ? "rh-key l2" : "rh-hidden"), "L2 · Transversal"),
                        Span(Class("rh-key dots"), Text(() => "≈ " + Number(state.Value.PerDot) + T(" pasajeros/s por punto", " passengers/s per dot"))),
                        Span(Class("rh-congestion"),
                            Span(Class("rh-dot ok")), Span(Class("rh-dot busy")), Span(Class("rh-dot full")),
                            Span(Text(() => T("congestión", "congestion"))))),
                    Span(Text(() => state.Value.Population >= 10_000 ? T("18 estaciones", "18 stations") : T("12 estaciones", "12 stations"))))),
            Div(Class(() => closed.Value ? "rh-incident active" : "rh-incident"),
                Div(El("strong", Text(() => closed.Value ? T("Central cerrada", "Central closed") : T("Estación Central", "Central station"))),
                    Span(Text(() => closed.Value ? T("Los trenes pasan de largo. Desvíos: ", "Trains skip Central. Diversions: ") + Number(state.Value.Diversions)
                        : T("Cierra la estación para activar los desvíos.", "Close the station to trigger diversions.")))),
                Button(Type("button"), Id("rh-incident"), Class("rh-button"), Attr("aria-pressed", () => closed.Value ? "true" : "false"),
                    OnClick(() => { closed.Value = !closed.Peek(); Configure(); }),
                    Text(() => closed.Value ? T("Reabrir Central", "Reopen Central") : T("Cerrar Central", "Close Central")))),
            Div(Class("rh-stats"),
                Metric(() => T("Pasajeros activos", "Active passengers"), "rh-population", () => Number(state.Value.Population)),
                Metric(() => T("Viajes completados", "Completed trips"), "rh-trips", () => Number(state.Value.Trips)),
                Metric(() => T("Movimientos/s", "Moves/s"), "rh-rate", () => Number(state.Value.Rate)),
                Metric(() => T("Fotogramas/s", "Frames/s"), "rh-fps", () => Number(state.Value.Fps)),
                Metric(() => T("Peor fotograma", "Worst frame"), "rh-worst",
                    () => state.Value.WorstFrameMs.ToString("0", CultureInfo.InvariantCulture) + " ms",
                    () => T("en el último segundo", "in the last second")),
                Metric(() => T("C# por tick", "C# per tick"), "rh-compute",
                    () => state.Value.ComputeMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms",
                    () => state.Value.MainThread ? T("en el hilo principal", "on the main thread") : T("en el worker", "in the worker"))),
            Div(Class("rh-perf"),
                Div(Class(() => state.Value.MainThread ? "rh-card main" : "rh-card"),
                    Div(Class("rh-card-head"),
                        El("h2", Text(() => T("Tiempo de cada fotograma", "Time per frame"))),
                        Span(Class("rh-card-tag"), Text(() => state.Value.MainThread ? T("C# en el hilo principal", "C# on the main thread") : T("C# en el worker", "C# in the worker")))),
                    El("canvas", Id("rh-frames"), Attr("aria-hidden", "true")),
                    El("p", Text(() => state.Value.MainThread
                        ? T("El motor comparte hilo con la interfaz: cada tick bloquea un fotograma y aparecen picos rojos.",
                            "The engine shares the thread with the UI: every tick blocks a frame and red spikes appear.")
                        : T("El motor calcula en paralelo: la página solo dibuja y los fotogramas se mantienen en verde.",
                            "The engine computes in parallel: the page only draws and the frames stay green.")))),
                Div(Class("rh-card"),
                    Div(Class("rh-card-head"),
                        El("h2", Text(() => T("Demanda del día", "Demand over the day"))),
                        Span(Class("rh-card-tag"), Text(() =>
                        {
                            var hour = state.Value.Hour;
                            var hh = (int)hour;
                            var mm = (int)((hour - hh) * 60);
                            return hh.ToString("00", CultureInfo.InvariantCulture) + ":" + mm.ToString("00", CultureInfo.InvariantCulture);
                        }))),
                    El("canvas", Id("rh-demand"), Attr("aria-hidden", "true")),
                    El("p", Text(() => T("Un día dura un minuto. Por la mañana la gente va al centro; por la tarde, a los barrios.",
                        "A day lasts a minute. In the morning people head downtown; in the evening, back to the neighbourhoods."))))),
            Div(Class("rh-detail"),
                Div(Class("rh-board"), El("h2", Text(() => T("Estaciones", "Stations"))), Div(Id("rh-grid"), grid.Render())),
                El("aside", Class("rh-inspector"),
                    Span(Class("rh-label"), Text(() => follow.Value ? T("Pasajera en seguimiento", "Passenger tracking") : T("Estación seleccionada", "Selected station"))),
                    El("h2", Id("rh-station"), Text(() => (follow.Value ? "Ana · " : "") + Names[Inspected()])),
                    El("p", Text(() => follow.Value ? T("Destino: ", "Destination: ") + Names[state.Value.Destination] :
                        Number(state.Value.Loads[Inspected()]) + T(" pasajeros en esta estación.", " passengers at this station."))),
                    El("p", Class("rh-note"), Text(() => T("Cada escenario inicia viajes nuevos. A partir de 10.000 pasajeros abre la segunda línea. Cambiar de motor también reinicia los viajes.",
                        "Each scenario starts fresh journeys. The second line opens at 10,000 passengers. Switching engines starts fresh journeys too."))))),
            Div(Attr("role", "alert"), Text(() => error.Value)));
    }
}
