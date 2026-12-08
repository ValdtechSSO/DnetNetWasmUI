using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.ImageEditor;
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
        var theme = new ShowcaseTheme(BrowserPreferences.GetTheme());
        BrowserPreferences.SetTheme(theme.Current.Peek());
        BrowserPreferences.SetLanguage(localizer.Culture.Name);

        var services = new Services()
            .AddDnetSpinner()
            .AddDnetOverlays()
            .AddDnetAdminLayout()
            .AddDnetImageEditor()
            .Add(localizer)
            .Add(new SampleLocalizer(localizer))
            .Add(theme);
        BrowserApp.Start(new App(), services, "#app");
    }
}
