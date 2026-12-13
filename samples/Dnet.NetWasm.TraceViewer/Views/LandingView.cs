using Dnet.NetWasm.Components.Button;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer.Views;

/// <summary>The start screen: drop a trace, pick one, or open the bundled sample. While a file is read it shows the progress.</summary>
internal sealed class LandingView : Component
{
    private const string Command = "dotnet-trace collect --process-id <PID>";

    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();
        var copied = new Signal<bool>(false);

        OnMount(TraceBrowser.MountBackdrop);
        OnCleanup(TraceBrowser.Unmount);

        Node Fact(string icon, System.Func<string> title, System.Func<string> body) =>
            Div(Class("tv-fact"), Chrome.Icon(icon), Div(Strong(Text(title)), P(Text(body))));

        Node DropCard() =>
            Div(Class("tv-drop"), Id("tv-drop"),
                Div(Class("tv-drop-icon"), Chrome.Icon(Chrome.Upload, "tv-icon tv-icon-xl")),
                P(Class("tv-drop-title"), Text(() => ui.T("Suelta aquí un archivo .nettrace", "Drop a .nettrace file here"))),
                P(Class("tv-drop-note"), Text(() => ui.T(
                    "El que escribe dotnet-trace collect, o EventPipe con DOTNET_EnableEventPipe.",
                    "The one dotnet-trace collect writes, or EventPipe with DOTNET_EnableEventPipe."))),
                Div(Class("tv-drop-actions"),
                    new DnetButton
                    {
                        Attributes = [Id("tv-pick")],
                        OnClick = TraceBrowser.PickFile,
                        ChildContent = new Slot(() => Text(() => ui.T("Elegir archivo", "Choose a file"))),
                    },
                    new DnetButton
                    {
                        Variant = DnetButtonVariant.Outlined,
                        Attributes = [Id("tv-sample")],
                        OnClick = TraceBrowser.LoadSample,
                        IconContent = new Slot(() => Chrome.Icon(Chrome.Play)),
                        ChildContent = new Slot(() => Text(() => ui.T("Abrir la traza de ejemplo", "Open the sample trace"))),
                    }),
                P(Class("tv-drop-sample"), Text(() => ui.T(
                    "La traza de ejemplo es una tienda en línea simulada: 2,5 s, 14 hilos, 6,3 MB.",
                    "The sample trace is a simulated online shop: 2.5 s, 14 threads, 6.3 MB."))));

        Node ProgressCard() =>
            Div(Class("tv-drop tv-reading"), Id("tv-reading"), Attr("role", "status"),
                P(Class("tv-reading-name"), Text(() => store.Progress.Value?.Name ?? "")),
                Div(Class("tv-progress"),
                    Div(Class(() => (store.Progress.Value?.Total ?? 0) > 0 ? "tv-progress-fill" : "tv-progress-fill is-unknown"),
                        Style(() =>
                        {
                            var progress = store.Progress.Value;
                            return progress is { Total: > 0 } ? $"width:{(int)(progress.Bytes / progress.Total * 100)}%" : "";
                        }))),
                Div(Class("tv-reading-stats"),
                    Div(Strong(Text(() => ui.Megabytes(store.Progress.Value?.Bytes ?? 0))), Span(Text(() => ui.T("leídos", "read")))),
                    Div(Strong(Text(() => ui.Integer(store.Progress.Value?.Events ?? 0))), Span(Text(() => ui.T("eventos", "events")))),
                    Div(Strong(Text(() => ui.Integer(store.Progress.Value?.Samples ?? 0))), Span(Text(() => ui.T("muestras", "samples")))),
                    Div(Strong(Text(() => ui.Integer(store.Progress.Value?.Methods ?? 0))), Span(Text(() => ui.T("métodos", "methods"))))));

        string ErrorText(string code) => code switch
        {
            "" => "",
            "not-nettrace" => ui.T(
                "Ese archivo no es una traza Nettrace. Abre el .nettrace que escribe dotnet-trace collect.",
                "That file is not a Nettrace trace. Open the .nettrace file that dotnet-trace collect writes."),
            "unsupported-version" => ui.T(
                "Versión de Nettrace no compatible. El visor admite las versiones 4 y 6.",
                "Unsupported Nettrace version. The viewer supports versions 4 and 6."),
            "multiple-processes" => ui.T(
                "La traza contiene datos de varios procesos de .NET. Abre una captura de un solo proceso.",
                "This trace contains data from multiple .NET processes. Open a single-process capture."),
            "corrupt" => ui.T(
                "La traza está dañada o incompleta y no se ha podido leer.",
                "The trace is damaged or incomplete and could not be read."),
            "download" => ui.T("No se ha podido descargar la traza de ejemplo.", "The sample trace could not be downloaded."),
            _ => ui.T("No se ha podido abrir la traza: ", "The trace could not be opened: ") + code,
        };

        return Div(Class("tv-landing"),
            El("canvas", Id("tv-backdrop"), Class("tv-backdrop"), Attr("aria-hidden", "true")),
            Header(Class("tv-landing-bar"),
                Chrome.Brand(),
                Div(Class("tv-bar-actions"), Chrome.LanguageSwitch(ui), Chrome.ThemeSwitch(ui, store))),
            Main(Class("tv-hero"),
                P(Class("tv-eyebrow"), Text(() => ui.T("C# compilado a WebAssembly · sin servidor", "C# compiled to WebAssembly · no server"))),
                H1(Class("tv-title"),
                    Text(() => ui.T("Abre una traza de .NET.", "Open a .NET trace.")), Br(),
                    Span(Class("tv-title-accent"), Text(() => ui.T("Mira dónde se va el tiempo.", "See where the time goes.")))),
                P(Class("tv-lead"), Text(() => ui.T(
                    "Un motor escrito en C# lee el archivo dentro de tu navegador, en un Web Worker. La traza no sale de tu equipo y no hay nada que instalar.",
                    "An engine written in C# reads the file inside your browser, in a Web Worker. The trace never leaves your machine and there is nothing to install."))),
                When(() => store.Phase.Value == LoadPhase.Reading, ProgressCard, DropCard),
                When(() => store.Error.Value != "",
                    () => P(Class("tv-error"), Id("tv-error"), Attr("role", "alert"), Text(() => ErrorText(store.Error.Value)))),
                Div(Class("tv-facts"),
                    Fact(Chrome.Lock,
                        () => ui.T("El archivo se queda en tu equipo", "The file stays on your machine"),
                        () => ui.T("Se lee en el navegador. No hay servidor al que subirlo.", "It is read in the browser. There is no server to upload it to.")),
                    Fact(Chrome.Chip,
                        () => ui.T("Lector de Nettrace en C#", "A Nettrace reader in C#"),
                        () => ui.T("Compilado por adelantado a WebAssembly con NetWasm: sin intérprete y sin reflexión.", "Compiled ahead of time to WebAssembly with NetWasm: no interpreter, no reflection.")),
                    Fact(Chrome.Bolt,
                        () => ui.T("La página no se bloquea", "The page never freezes"),
                        () => ui.T("El análisis corre en un Web Worker y cada cambio de intervalo se responde en milisegundos.", "The analysis runs in a Web Worker and every change of time range is answered in milliseconds."))),
                Div(Class("tv-capture"),
                    Span(Class("tv-capture-label"), Text(() => ui.T("¿No tienes una traza? Captúrala así:", "No trace yet? Capture one:"))),
                    Code(Class("tv-capture-code"), Command),
                    Button(Type("button"), Class("tv-icon-button"), Id("tv-copy"),
                        Attr("aria-label", () => ui.T("Copiar el comando", "Copy the command")),
                        OnClick(() =>
                        {
                            TraceBrowser.CopyText(Command);
                            copied.Value = true;
                        }),
                        When(() => copied.Value, () => Chrome.Icon(Chrome.Check), () => Chrome.Icon(Chrome.Copy))))));
    }
}
