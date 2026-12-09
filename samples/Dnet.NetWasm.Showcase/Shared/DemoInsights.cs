using System;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>One point that sets a demo apart.</summary>
internal sealed record DemoHighlight(string Icon, string Title, string Text);

/// <summary>What a demo shows and why it matters next to a usual implementation; texts in the current language.</summary>
internal sealed record DemoInsight(string Title, string Lead, DemoHighlight[] Highlights, string Typical, string Here, string[] WatchFor, string[] Stack);

/// <summary>
/// "What makes it special": a button for a demo's header that opens the library's floating panel against the right edge, at full
/// height and without a backdrop, so the demo keeps running beside the explanation. Escape or the close button closes it.
/// </summary>
internal sealed class DemoInsightButton : Component
{
    private const string PanelId = "demo-insight-panel";

    /// <summary>The demo's explanation, built with the current language's text.</summary>
    public required Func<Func<string, string, string>, DemoInsight> Insight { get; init; }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var panels = Inject<IFloatingPanelService>();
        string T(string es, string en) => s.Culture.Language == "en" ? en : es;
        var open = new Signal<bool>(false);
        OverlayReference? reference = null;
        var disposed = false;

        void Closed(OverlayResult _)
        {
            if (reference is not null) reference.Close -= Closed;
            reference = null;
            if (!disposed) open.Value = false;
        }

        void Close() => panels.Close(new OverlayResult
        {
            OverlayReferenceId = reference?.GetOverlayReferenceId() ?? 0,
            CloseReason = CloseReason.Cancel,
        });

        void Toggle()
        {
            if (reference?.IsAttached == true)
            {
                Close();
                return;
            }

            reference = panels.Show(r => Panel(Insight(T), T, Close), new FloatingPanelConfig
            {
                Postion = FloatingPanelPostion.TopRight,
                Width = 430,
                Height = null,
                OffsetTop = 16,
                OffsetRight = 16,
                HasBackdrop = false,
                CloseOnOutsidePointer = false,
                CloseOnEscape = true,
                Role = "dialog",
                AriaLabelledBy = "demo-insight-title",
                TrapFocus = false,
                RestoreFocus = true,
                InitialFocusSelector = ".demo-insight-close",
                FloatingPanelClass = "demo-insight-floating",
                PanelStyle = "max-width:calc(100vw - 32px);max-height:calc(100dvh - 32px);margin-top:16px;",
            });
            reference.Close += Closed;
            open.Value = true;
        }

        OnCleanup(() =>
        {
            disposed = true;
            if (reference is null) return;
            reference.Close -= Closed;
            reference.Dispose();
        });

        return new DnetButton
        {
            Size = DnetButtonSize.Small,
            Variant = new(() => open.Value ? DnetButtonVariant.Filled : DnetButtonVariant.Outlined),
            OnClick = Toggle,
            Attributes =
            [
                Id("demo-insight-open"), Class("demo-insight-trigger"), Attr("aria-haspopup", "dialog"),
                Attr("aria-expanded", () => open.Value ? "true" : "false"), Attr("aria-controls", () => open.Value ? PanelId : null),
            ],
            ChildContent = new Slot(() => Span(Class("demo-insight-trigger-label"),
                Span(Class("demo-insight-spark"), Attr("aria-hidden", "true"), "✦"),
                Text(() => T("Lo que la hace especial", "What makes it special")))),
        }.Render();
    }

    private static Node Panel(DemoInsight insight, Func<string, string, string> T, Action close)
    {
        Node Highlight(DemoHighlight h) =>
            Li(Class("demo-insight-highlight"),
                Span(Class("demo-insight-icon"), Attr("aria-hidden", "true"), h.Icon),
                Div(Strong(h.Title), P(h.Text)));

        var highlights = new Content[insight.Highlights.Length];
        for (var i = 0; i < highlights.Length; i++) highlights[i] = Highlight(insight.Highlights[i]);
        var watch = new Content[insight.WatchFor.Length];
        for (var i = 0; i < watch.Length; i++) watch[i] = Li(insight.WatchFor[i]);
        var stack = new Content[insight.Stack.Length];
        for (var i = 0; i < stack.Length; i++) stack[i] = Span(Class("demo-insight-chip"), insight.Stack[i]);

        return Div(Id(PanelId), Class("demo-insight"),
            Header(Class("demo-insight-head"),
                Div(
                    P(Class("demo-insight-eyebrow"), T("Por qué importa", "Why it matters")),
                    H2(Id("demo-insight-title"), insight.Title)),
                Button(Type("button"), Class("demo-insight-close"), Attr("aria-label", T("Cerrar", "Close")), OnClick(close), "×")),
            Div(Class("demo-insight-body"),
                P(Class("demo-insight-lead"), insight.Lead),
                Section(Class("demo-insight-section"),
                    H3(T("Lo excepcional", "What sets it apart")),
                    Ul(Class("demo-insight-highlights"), Spread(highlights))),
                Section(Class("demo-insight-section"),
                    H3(T("Frente a una implementación normal", "Next to a usual implementation")),
                    Div(Class("demo-insight-compare"),
                        Div(Class("demo-insight-typical"), Span(Class("demo-insight-tag"), T("Lo habitual", "Usually")), P(insight.Typical)),
                        Div(Class("demo-insight-here"), Span(Class("demo-insight-tag"), T("Aquí", "Here")), P(insight.Here)))),
                Section(Class("demo-insight-section"),
                    H3(T("Qué mirar en la demo", "What to look at")),
                    El("ol", Class("demo-insight-watch"), Spread(watch))),
                Div(Class("demo-insight-stack"), Spread(stack))));
    }
}

/// <summary>The explanations of the Demos pages. Figures are the ones the pages measure and the README's 1M-row benchmark.</summary>
internal static class DemoInsights
{
    private static readonly string[] CoreStack = ["C# AOT → WebAssembly", "NetWasm.UI", "Dnet.NetWasm"];

    public static DemoInsight AirTraffic(Func<string, string, string> T) => new(
        T("Torre de control global", "Global Air Traffic Control"),
        T("Hasta 100.000 vuelos simulados, comprobados entre sí y dibujados en cada fotograma, con un grid de 100.000 filas que se mueve con ellos. Todo en C#, en el mismo hilo que la interfaz.",
          "Up to 100,000 flights simulated, checked against each other and drawn every frame, with a 100,000-row grid that moves with them. All in C#, on the same thread as the UI."),
        [
            new("⚙", T("Cálculo de verdad en el navegador", "Real computation in the browser"),
                T("Física con datos en arrays contiguos y sin asignaciones por fotograma, rutas de círculo máximo precalculadas y un spatial hash O(n) que hace unos 20 millones de comprobaciones de pares por segundo.",
                  "Physics on contiguous arrays with no per-frame allocation, precomputed great-circle routes and an O(n) spatial hash doing about 20 million pair checks a second.")),
            new("⇄", T("Cero copias hacia el radar", "Zero copies to the radar"),
                T("Las 100.000 posiciones llegan a WebGL como vistas sobre la memoria del WebAssembly: una copia nativa por fotograma, nada por vuelo, sin JSON ni objetos intermedios.",
                  "The 100,000 positions reach WebGL as views onto WebAssembly memory: one native copy per frame, nothing per flight, no JSON or intermediate objects.")),
            new("▦", T("Un grid de 100.000 filas vivo", "A live 100,000-row grid"),
                T("BlgGrid virtualizado: solo se reescriben las filas visibles y una franja rotativa (unas 50.000 filas por segundo), y el orden, los chips y la búsqueda siguen funcionando mientras todo cambia.",
                  "A virtualized BlgGrid: only the visible rows and a rotating band are rewritten (about 50,000 rows a second), and sorting, chips and search keep working while everything changes.")),
            new("◎", T("Selección en los dos sentidos", "Two-way selection"),
                T("Un clic en el radar lleva a la fila entre 100.000; un clic en la fila hace que el radar siga al avión. Un único estado, compartido por señales.",
                  "A click on the radar finds the row among 100,000; a click on the row makes the radar track the plane. One state, shared through signals.")),
        ],
        T("En JavaScript, 100.000 entidades con física y detección de conflictos suelen bloquear el hilo o exigir Web Workers, memoria compartida y serialización; y un grid que cambia en cada fotograma obliga a limitar las actualizaciones.",
          "In JavaScript, 100,000 entities with physics and conflict detection usually block the thread or call for Web Workers, shared memory and serialization; and a grid that changes every frame forces you to throttle updates."),
        T("Un único bucle de fotogramas: C# simula y comprueba en pocos milisegundos, WebGL dibuja y el grid solo toca las celdas que cambian. Sin workers y sin serializar.",
          "One frame loop: C# simulates and checks in a few milliseconds, WebGL draws and the grid only touches the cells that change. No workers, no serialization."),
        [
            T("«C# / frame» y «Spatial hash»: lo que cuesta todo el cálculo de cada fotograma.", "\"C# / frame\" and \"Spatial hash\": what the whole computation costs per frame."),
            T("Sube a 100.000 vuelos y suelta la tormenta: las alertas cambian en el mismo fotograma.", "Go to 100,000 flights and release the storm: the alerts change within the same frame."),
            T("Haz clic en un avión: el grid salta a su fila; filtra por «Alerta» mientras arrastras la tormenta.", "Click a plane: the grid jumps to its row; filter by \"Alert\" while you drag the storm."),
        ],
        [.. CoreStack, "WebGL", T("Spatial hash", "Spatial hash"), "BlgGrid"]);

    public static DemoInsight Desktop(Func<string, string, string> T) => new(
        T("Escritorio Liquid Glass", "Liquid Glass Desktop"),
        T("Decenas de ventanas vivas a la vez —hojas sobre un libro de 1.000.000 de celdas, mercados BlgGrid y componentes Dnet— movidas por un solo bucle de fotogramas, con métricas reales en pantalla.",
          "Dozens of live windows at once — sheets over a 1,000,000-cell workbook, BlgGrid markets and Dnet components — driven by one frame loop, with real measurements on screen."),
        [
            new("⚡", T("Reactividad de grano fino", "Fine-grained reactivity"),
                T("Cada celda visible es una señal: una edición recalcula las fórmulas afectadas y solo se escriben las señales cuyo valor cambió. No hay DOM virtual que comparar ni componentes que volver a renderizar.",
                  "Every visible cell is a signal: an edit recalculates the affected formulas and only the signals whose value changed are written. No virtual DOM to diff, no components to re-render.")),
            new("▤", T("Un libro, muchas vistas", "One workbook, many views"),
                T("Todas las hojas comparten el mismo modelo: editas una celda y la onda de recálculo recorre todas las ventanas abiertas a la vez.",
                  "Every sheet shares one model: edit a cell and the recalculation wave runs through every open window at once.")),
            new("∑", T("1.000.000 de celdas en milisegundos", "1,000,000 cells in milliseconds"),
                T("El motor en C# compilado AOT recalcula fila a fila en orden de memoria: decenas de millones de fórmulas por segundo con la carga por defecto.",
                  "The AOT-compiled C# engine recalculates row by row in memory order: tens of millions of formulas a second at the default load.")),
            new("♻", T("Limpieza real", "Real cleanup"),
                T("Cerrar ventanas libera componentes, suscripciones y grids: los nodos del DOM y la memoria vuelven a su nivel base, ronda tras ronda.",
                  "Closing windows frees components, subscriptions and grids: DOM nodes and memory return to their baseline, round after round.")),
        ],
        T("En una SPA habitual, miles de celdas animadas en decenas de ventanas implican volver a renderizar componentes y comparar el DOM virtual en cada cambio: el coste crece con el tamaño de la interfaz, no con lo que cambia.",
          "In a usual SPA, thousands of animated cells across dozens of windows mean re-rendering components and diffing the virtual DOM on every change: the cost grows with the size of the UI, not with what changes."),
        T("El coste sigue a lo que cambia: diez hojas abiertas cuestan alrededor de medio milisegundo de C# por fotograma. Cuando la tormenta encuentra el límite, lo marca el navegador al pintar, no C#.",
          "The cost follows what changes: ten open sheets cost about half a millisecond of C# per frame. When the storm finds the limit, it is the browser painting, not C#."),
        [
            T("«C# / frame» frente a los FPS: cuánto del fotograma usa C#.", "\"C# / frame\" against the FPS: how much of the frame C# uses."),
            T("Pulsa «Tormenta» y mira cuántas ventanas aguanta a 50 FPS o más.", "Press \"Storm\" and see how many windows it holds at 50 FPS or more."),
            T("«Cerrar todo»: nodos DOM y memoria vuelven a su sitio.", "\"Close all\": DOM nodes and memory go back where they were."),
        ],
        [.. CoreStack, T("Señales", "Signals"), "BlgGrid", "FloatingPanel"]);

    public static DemoInsight RushHour(Func<string, string, string> T) => new(
        T("La ciudad en hora punta", "Rush Hour City"),
        T("Un metro con hasta 1.000.000 de pasajeros. El motor en C# corre en un Web Worker compilado con NetWasm: la página sigue a la frecuencia de la pantalla mientras C# hace decenas de millones de movimientos por segundo.",
          "A metro with up to 1,000,000 passengers. The C# engine runs in a Web Worker compiled with NetWasm: the page keeps the display's frame rate while C# makes tens of millions of moves a second."),
        [
            new("⧉", T("C# en un Web Worker, sin ceremonia", "C# in a Web Worker, without ceremony"),
                T("El mismo proyecto C# se compila como módulo para el worker y para la página; la referencia lleva una sola propiedad (NetWasmWorker) y cada tick es un mensaje.",
                  "The same C# project builds as a module for the worker and for the page; the reference carries one property (NetWasmWorker) and each tick is one message.")),
            new("⚖", T("Una comparación honesta", "An honest comparison"),
                T("El selector de motor ejecuta exactamente el mismo código en el hilo principal: a 50M/s aparecen fotogramas de unos 50 ms; en el worker, la página sigue fluida.",
                  "The engine switch runs exactly the same code on the main thread: at 50M/s, frames of about 50 ms appear; in the worker, the page stays smooth.")),
            new("●", T("Lo que ves es lo que calcula", "What you see is what it computes"),
                T("Cada punto del plano representa un flujo real por tramo calculado en C#; la congestión de las estaciones y la demanda de cada hora salen del motor.",
                  "Every dot on the map stands for a real flow on a track computed in C#; station congestion and the demand of each hour come from the engine.")),
            new("🔒", T("Sin conexión y con CSP estricta", "Offline and under a strict CSP"),
                T("Funciona sin red una vez cargada y bajo una Content Security Policy con Trusted Types: sin eval ni HTML generado.",
                  "It works offline once loaded and under a Content Security Policy with Trusted Types: no eval, no generated HTML.")),
        ],
        T("Llevar un cálculo pesado a un worker en JavaScript exige otro bundle, protocolo de mensajes y estado duplicado; en Blazor WebAssembly no es una opción integrada.",
          "Moving heavy computation to a worker in JavaScript takes another bundle, a message protocol and duplicated state; in Blazor WebAssembly it is not a built-in option."),
        T("Un proyecto C#, una propiedad y un mensaje por tick: el cálculo sale del hilo de la interfaz y el selector deja comprobar la diferencia en vivo.",
          "One C# project, one property and one message per tick: the computation leaves the UI thread, and the switch lets you check the difference live."),
        [
            T("Pon 1M pasajeros y 50M/s.", "Set 1M passengers and 50M/s."),
            T("Cambia el motor al hilo principal y mira los picos rojos en «Tiempo de cada fotograma».", "Move the engine to the main thread and watch the red spikes in \"Time per frame\"."),
            T("Cierra Central: los flujos se desvían por la L2 y crecen los desvíos.", "Close Central: the flows reroute through L2 and the diversions grow."),
        ],
        [.. CoreStack, "Web Worker", "Canvas 2D", "BlgGrid"]);

    public static DemoInsight TradingDesk(Func<string, string, string> T) => new(
        T("Mesa de trading en vivo", "Live Trading Desk"),
        T("Un terminal con 100.000–500.000 instrumentos en streaming, gráfico de velas, libro de órdenes, cinta de operaciones y órdenes simuladas con PnL al momento, todo a la frecuencia de la pantalla.",
          "A terminal with 100,000–500,000 streaming instruments, a candlestick chart, an order book, a trade tape and mock orders with live PnL, all at the display's frame rate."),
        [
            new("▦", T("Streaming sobre medio millón de filas", "Streaming over half a million rows"),
                T("Cientos de filas cambian en cada fotograma; BlgGrid solo actualiza lo visible de forma incremental, así que el orden, los filtros y la agrupación siguen vivos.",
                  "Hundreds of rows change every frame; BlgGrid only updates what is visible, incrementally, so sorting, filtering and grouping stay live.")),
            new("📈", T("Gráficos sincronizados sin basura", "Synchronized charts without garbage"),
                T("Velas, volumen y profundidad del libro se redibujan en cada fotograma desde buffers circulares en C# que se reutilizan, sin asignar memoria en el bucle.",
                  "Candles, volume and book depth are redrawn every frame from C# ring buffers that are reused, with no allocation in the loop.")),
            new("⏱", T("Telemetría de bloqueo real", "Real blocking telemetry"),
                T("Mide los Long Animation Frames del navegador y lo muestra en pantalla: no son cifras de laboratorio, es lo que cuesta este fotograma en este equipo.",
                  "It measures the browser's Long Animation Frames and shows them on screen: not lab numbers, but what this frame costs on this machine.")),
            new("⚡", T("Interacción mientras todo se mueve", "Interaction while everything moves"),
                T("Compras, ventas, flash crash o rally sin pausar el streaming; el PnL se valora al mercado en cada tick.",
                  "Buy, sell, flash crash or rally without pausing the stream; PnL is marked to market on every tick.")),
        ],
        T("Los grids financieros en el navegador suelen agrupar ticks o limitar la frecuencia de actualización para no saturar el render, y los gráficos van en otro ritmo distinto.",
          "Financial grids in the browser usually batch ticks or throttle updates so rendering keeps up, and the charts run at a different pace."),
        T("Grid, gráficos e inspector comparten un único bucle de fotogramas en C#, con el bloqueo del hilo medido a la vista.",
          "Grid, charts and inspector share one C# frame loop, with thread blocking measured in plain sight."),
        [
            T("Cambia el universo a 500K y sube la carga.", "Switch the universe to 500K and raise the load."),
            T("Lanza un «Flash Crash» y mira el libro y la profundidad.", "Trigger a \"Flash Crash\" and watch the book and the depth."),
            T("Vigila «Bloqueo hilo»: debería quedarse cerca de cero.", "Keep an eye on \"Blocking\": it should stay close to zero."),
        ],
        [.. CoreStack, "BlgGrid", "Canvas 2D", "LoAF"]);

    public static DemoInsight MillionRows(Func<string, string, string> T) => new(
        T("1.000.000 de filas × 20 columnas", "1,000,000 Rows × 20 Columns"),
        T("Veinte millones de celdas en un grid que arranca, ordena, filtra y salta a cualquier fila al instante, con solo unos cientos de celdas en el DOM.",
          "Twenty million cells in a grid that starts, sorts, filters and jumps to any row instantly, with only a few hundred cells in the DOM."),
        [
            new("🚀", T("Primer pintado en unos 60 ms", "First paint in about 60 ms"),
                T("En el benchmark del README (1.000.000 × 20), BlgGrid pinta las primeras filas en 63 ms; Infinite Table, AG Grid, MUI X y TanStack tardan entre 165 y 563 ms.",
                  "In the README benchmark (1,000,000 × 20), BlgGrid paints the first rows in 63 ms; Infinite Table, AG Grid, MUI X and TanStack take 165 to 563 ms.")),
            new("⇅", T("Ordenar un millón de filas", "Sorting a million rows"),
                T("Ordenar por texto le cuesta 267 ms, frente a 1–3,5 s de los demás grids, porque compara en C# compilado AOT sobre los datos tipados.",
                  "A text sort takes 267 ms, against 1–3.5 s for the other grids, because it compares in AOT-compiled C# over typed data.")),
            new("⤓", T("Hasta la última fila", "All the way to the last row"),
                T("Llega a la fila 1.000.000 con la barra de desplazamiento; algunos grids se quedan en la 838.860 por el límite de altura de los navegadores.",
                  "It reaches row 1,000,000 with the scrollbar; some grids stop at row 838,860 because of the browsers' height limit.")),
            new("✎", T("Actualizaciones quirúrgicas", "Surgical updates"),
                T("En el benchmark, actualizar 1.000 filas cuesta 16,7 ms frente a 63–218 ms: solo se tocan las celdas montadas que cambian.",
                  "In the benchmark, updating 1,000 rows costs 16.7 ms against 63–218 ms: only the mounted cells that change are touched.")),
        ],
        T("Con un millón de filas, lo habitual es paginar en el servidor o aceptar arranques y ordenaciones de segundos en el navegador.",
          "With a million rows, the usual answer is server-side paging, or accepting starts and sorts that take seconds in the browser."),
        T("Todo el millón vive en el cliente, y arrancar, ordenar o saltar a la fila 500.000 se mide en milisegundos.",
          "The whole million lives on the client, and starting, sorting or jumping to row 500,000 is measured in milliseconds."),
        [
            T("«Carga + 1er pintado» al entrar en la página.", "\"Load + first paint\" when the page opens."),
            T("«Ir a #1.000.000» y «Celdas DOM montadas»: siguen siendo unos cientos.", "\"Jump #1,000,000\" and \"Mounted DOM cells\": still a few hundred."),
            T("Ordena una columna de texto y abre el informe del benchmark.", "Sort a text column and open the benchmark report."),
        ],
        [.. CoreStack, "BlgGrid", T("Virtualización", "Virtualization")]);

    public static DemoInsight Live120(Func<string, string, string> T) => new(
        T("Actualización en vivo a 120 FPS", "Live 120 FPS"),
        T("Cientos de filas cambian en cada fotograma de una pantalla de 120 Hz sobre un grid virtualizado, y cada celda visible se actualiza por su propia señal.",
          "Hundreds of rows change on every frame of a 120 Hz display over a virtualized grid, and every visible cell updates through its own signal."),
        [
            new("⚡", T("120 FPS con streaming", "120 FPS while streaming"),
                T("En el benchmark del README, un stream de 50 actualizaciones por segundo mantiene BlgGrid a 120 FPS; los otros grids se quedan entre 5,6 y 30 FPS.",
                  "In the README benchmark, a stream of 50 updates a second keeps BlgGrid at 120 FPS; the other grids stay between 5.6 and 30 FPS.")),
            new("⇅", T("También ordenado y filtrado", "Sorted and filtered too"),
                T("Con el grid ordenado, el retraso al final del stream es de 11 ms frente a 0,3–2,6 s en los demás, y no hay tiempo de bloqueo.",
                  "With the grid sorted, the end-of-stream lag is 11 ms against 0.3–2.6 s for the others, with no blocking time.")),
            new("◉", T("Señal por celda", "A signal per cell"),
                T("Cada celda visible escucha solo su valor: cuando cambia una fila, se escriben sus celdas y nada más.",
                  "Every visible cell listens to its own value only: when a row changes, its cells are written and nothing else.")),
            new("▥", T("Sincronizado con la pantalla", "In step with the display"),
                T("Las mutaciones van en requestAnimationFrame: una por fotograma, alineadas con el refresco.",
                  "Mutations run in requestAnimationFrame: one batch per frame, aligned with the refresh.")),
        ],
        T("Para que un grid aguante datos en vivo, lo habitual es agrupar las actualizaciones cada pocos cientos de milisegundos o desactivar el orden mientras llegan datos.",
          "To keep a grid up with live data, the usual approach is batching updates every few hundred milliseconds or disabling sorting while data arrives."),
        T("Cada fotograma aplica su lote de cambios con el orden y los filtros activos.",
          "Every frame applies its batch of changes with sorting and filters on."),
        [
            T("Mira los FPS y el tiempo de C# por fotograma.", "Watch the FPS and the C# time per frame."),
            T("Ordena por «Last» o «Chg %» con el stream en marcha.", "Sort by \"Last\" or \"Chg %\" while the stream runs."),
            T("Activa el autoscroll: las filas que entran también están vivas.", "Turn on auto-scroll: the rows coming into view are live too."),
        ],
        [.. CoreStack, "BlgGrid", "requestAnimationFrame"]);
}
