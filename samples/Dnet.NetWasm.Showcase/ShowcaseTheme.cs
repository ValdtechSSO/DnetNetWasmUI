using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Showcase;

/// <summary>
/// The demo's current theme, shared by the header's selector and the theme studio (/theming). The Blazor sample keeps it
/// on &lt;html&gt; and the studio watches the attribute; here both read this signal.
/// </summary>
internal sealed class ShowcaseTheme
{
    internal ShowcaseTheme(string theme) => Current = new Signal<string>(theme);

    /// <summary>The theme's name; light is <c>light</c> (an empty <c>data-dnet-theme</c> on the document).</summary>
    internal Signal<string> Current { get; }

    /// <summary>Applies a theme to the document, stores it and announces it.</summary>
    internal void Set(string theme)
    {
        BrowserPreferences.SetTheme(theme);
        Current.Value = theme;
    }
}

/// <summary>The theme studio's browser functions (showcase.mjs).</summary>
internal static partial class ThemeStudioBrowser
{
    private const string Module = "showcase.browser";

    [JSImport("readThemeSettings", Module)]
    internal static extern string ReadSettings();

    [JSImport("setThemeProperty", Module)]
    internal static extern void SetProperty(string name, string value);

    [JSImport("resetThemeOverrides", Module)]
    internal static extern void ResetOverrides();

    [JSImport("copyText", Module)]
    internal static extern Task<string> CopyText(string text);
}
