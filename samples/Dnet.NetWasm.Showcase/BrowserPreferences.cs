using System;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.NetWasm.Showcase;

/// <summary>The demo's browser preferences (showcase.mjs): theme and language on &lt;html&gt;, in localStorage and the query.</summary>
internal static partial class BrowserPreferences
{
    private const string Module = "showcase.browser";

    [JSImport("getTheme", Module)]
    public static extern string GetTheme();

    [JSImport("getLanguage", Module)]
    public static extern string GetLanguage();

    [JSImport("setTheme", Module)]
    public static extern void SetTheme(string theme);

    [JSImport("setLanguage", Module)]
    public static extern void SetLanguage(string culture);

    [JSImport("syncPreferencesUrl", Module)]
    public static extern void SyncPreferencesUrl(string theme, string language);

    [JSImport("subscribeFrames", Module)]
    public static extern JSSubscription SubscribeFrames(Action<double> onFrame);

    [JSImport("scrollGridToRatio", Module)]
    public static extern void ScrollGridToRatio(string hostId, double ratio);

    [JSImport("scrollGridBy", Module)]
    public static extern void ScrollGridBy(string hostId, double deltaPx);

    [JSImport("getGridVisibleStart", Module)]
    public static extern int GetGridVisibleStart(string hostId);
}
