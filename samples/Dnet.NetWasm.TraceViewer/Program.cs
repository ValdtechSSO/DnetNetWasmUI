using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Dnet.NetWasm.TraceViewer;

public static partial class Program
{
    public static void Main()
    {
    }

    /// <summary>Called from wwwroot/app.mjs once the module is loaded.</summary>
    [JSExport("start")]
    public static void Start()
    {
        // "language|theme": what the user chose last time, else the browser's language and the dark theme.
        var preferences = TraceBrowser.GetPreferences().Split('|');
        var localizer = new DnetLocalizer(preferences[0] == "en" ? "en-US" : "es-ES");
        var ui = new Ui(localizer);
        var store = new TraceStore(ui, preferences[1]);
        TraceBrowser.SetLanguage(ui.Language);
        TraceBrowser.SetTheme(store.Theme.Peek());

        var services = new Services()
            .AddDnetSpinner()
            .AddDnetOverlays()
            .Add(localizer)
            .Add(ui)
            .Add(store);
        BrowserApp.Start(new App(), services, "#app");
    }
}
