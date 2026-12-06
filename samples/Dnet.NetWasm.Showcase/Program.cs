using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Browser;

namespace Dnet.NetWasm.Showcase;

public static partial class Program
{
    public static void Main()
    {
    }

    /// <summary>Called from wwwroot/app.mjs once the module is loaded.</summary>
    [JSExport("start")]
    public static void Start()
    {
        var localizer = new DnetLocalizer(BrowserPreferences.GetLanguage());
        BrowserPreferences.SetTheme(BrowserPreferences.GetTheme());
        BrowserPreferences.SetLanguage(localizer.Culture.Name);

        var services = new Services()
            .AddDnet()
            .Add(localizer)
            .Add(new SampleLocalizer(localizer));
        BrowserApp.Start(new App(), services, "#app");
    }
}
