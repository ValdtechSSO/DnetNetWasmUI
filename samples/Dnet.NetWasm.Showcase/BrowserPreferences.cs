using System;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.NetWasm.Showcase;

/// <summary>The demo's browser preferences (showcase.mjs): theme and language on &lt;html&gt;, in localStorage and the query.</summary>
internal static partial class BrowserPreferences
{
    private const string Module = "showcase.browser";

    [JSImport("useOriginalPhoton", Module)]
    public static extern bool UseOriginalPhoton();

    [JSImport("imageGpu", Module)]
    public static extern bool ImageGpu();

    [JSImport("imageMaxDimension", Module)]
    public static extern int ImageMaxDimension();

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

    [JSImport("afterNextPaint", Module)]
    public static extern JSSubscription AfterNextPaint(Action callback);

    [JSImport("scrollGridToRatioAndMeasure", Module)]
    public static extern JSSubscription ScrollGridToRatioAndMeasure(string hostId, double ratio, Action<double> onDone);

    [JSImport("scrollGridBy", Module)]
    public static extern void ScrollGridBy(string hostId, double deltaPx);

    [JSImport("getGridVisibleRange", Module)]
    public static extern double GetGridVisibleRange(string hostId, int rowHeight);

    [JSImport("isDarkTheme", Module)]
    public static extern bool IsDarkTheme();

    [JSImport("observeBlockingTime", Module)]
    public static extern JSSubscription ObserveBlockingTime(Action<double> onBlockingMs);

    [JSImport("drawTradingChart", Module)]
    public static extern void DrawTradingChart(
        string canvasId,
        double[] opens,
        double[] highs,
        double[] lows,
        double[] closes,
        double[] volumes,
        double bid,
        double ask,
        double lastPrice,
        bool isDark);

    [JSImport("drawOrderBookDepth", Module)]
    public static extern void DrawOrderBookDepth(
        string canvasId,
        double[] bidCumSizes,
        double[] askCumSizes,
        bool isDark);
}
