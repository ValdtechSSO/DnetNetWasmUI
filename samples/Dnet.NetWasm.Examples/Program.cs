using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.ImageEditor;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Dnet.NetWasm.Examples;

// <snippet name="start">
public static partial class Program
{
    public static void Main()
    {
    }

    // wwwroot/app.mjs calls it once the module is loaded.
    [JSExport("start")]
    public static void Start()
    {
        var services = new Services()
            .AddDnet("en-US")          // localizer, overlay services (dialogs, toasts, tooltips, panels), spinner
            .AddDnetImageEditor();     // only for DnetImageEditor: its script and Dnet.Photon
        BrowserApp.Start(new App(), services, "#app");
    }
}
// </snippet>
