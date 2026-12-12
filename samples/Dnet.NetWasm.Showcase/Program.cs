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
            .Add(localizer)
            .Add(new SampleLocalizer(localizer))
            .Add(theme);
        // Comparison runs supply the original module separately.
        if (BrowserPreferences.UseOriginalPhoton()) services.AddDnetImageEditor(ImageEditorEngine.Photon);
        else services.AddDnetImageEditor();
        BrowserApp.Start(new App(), services, "#app");
    }
}
