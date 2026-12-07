using Dnet.NetWasm.Components.Overlay;
using NetWasm.UI;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

// <snippet name="app-shell">
public sealed class App : Component
{
    protected override Node Build() => Div(Class("examples"),
        Nav(Link("/", "Start"), Link("/greeting", "Template"), Link("/overlays", "Overlays"), Link("/forms", "Forms"),
            Link("/grid", "Grid"), Link("/localization", "Language"), Link("/themes", "Themes"), Link("/image-editor", "Image editor"),
            Link("/virtualize", "Long list")),
        Main(Routes(NotFound,
            Route("/", () => new CounterExample().Render()),
            Route("/greeting", () => new GreetingExample().Render()),
            Route("/overlays", () => new OverlaysExample().Render()),
            Route("/forms", () => new FormExample().Render()),
            Route("/grid", () => new GridExample().Render()),
            Route("/localization", () => new LocalizationExample().Render()),
            Route("/themes", () => new ThemesExample().Render()),
            Route("/image-editor", () => new ImageEditorExample().Render()),
            Route("/virtualize", () => new VirtualizeExample().Render()))),
        // One overlay container for the whole app, as Dnet.Blazor's <DnetOverlay>: dialogs, toasts and tooltips render here.
        new DnetOverlay { BaseZindex = 1100 });

    private static Node NotFound() => P("Nothing here.");
}
// </snippet>
