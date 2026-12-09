using System;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.NetWasm.Showcase;

/// <summary>The /Desktop demo's browser side (desktop.mjs): window geometry and stacking, the sheet's viewport, DOM counters.</summary>
internal static partial class DesktopBrowser
{
    private const string Module = "showcase.desktop";

    [JSImport("attachDesktop", Module)]
    internal static extern JSSubscription AttachDesktop(string deskId, string layerId);

    [JSImport("focusWindow", Module)]
    internal static extern void FocusWindow(string windowId, bool maximized);

    [JSImport("observeViewport", Module)]
    internal static extern JSSubscription ObserveViewport(string scrollId, Action<string> report);

    [JSImport("scrollViewportTo", Module)]
    internal static extern void ScrollViewportTo(string scrollId, double top, double left);

    [JSImport("toggleFullscreen", Module)]
    internal static extern void ToggleFullscreen(string elementId);

    [JSImport("domNodeCount", Module)]
    internal static extern int DomNodeCount();

    [JSImport("jsHeapMegabytes", Module)]
    internal static extern double JsHeapMegabytes();
}
