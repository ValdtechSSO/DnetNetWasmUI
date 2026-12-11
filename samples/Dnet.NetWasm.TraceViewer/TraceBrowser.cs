using System;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.NetWasm.TraceViewer;

/// <summary>traceviewer.mjs: the worker that runs the engine, the file the user picks, and the three canvases.</summary>
internal static partial class TraceBrowser
{
    private const string Module = "traceviewer.browser";

    [JSImport("getPreferences", Module)]
    internal static extern string GetPreferences();

    [JSImport("setLanguage", Module)]
    internal static extern void SetLanguage(string language);

    [JSImport("setTheme", Module)]
    internal static extern void SetTheme(string theme);

    [JSImport("copyText", Module)]
    internal static extern void CopyText(string text);

    /// <summary>Starts the session. <paramref name="report"/> receives (kind, text, numbers) for everything that happens.</summary>
    [JSImport("start", Module)]
    internal static extern JSSubscription Start(Action<string, string, double[]> report);

    [JSImport("pickFile", Module)]
    internal static extern void PickFile();

    [JSImport("loadSample", Module)]
    internal static extern void LoadSample();

    [JSImport("closeTrace", Module)]
    internal static extern void CloseTrace();

    /// <summary>The samples every view reads: a thread (or -1), a time range (none when it is empty) and managed code only.</summary>
    [JSImport("setQuery", Module)]
    internal static extern void SetQuery(int thread, double fromMs, double toMs, bool managedOnly);

    /// <summary>"toggle" a node of the call tree, open the "hot" path below it, or "collapse" everything.</summary>
    [JSImport("treeAction", Module)]
    internal static extern void TreeAction(string action, int node);

    [JSImport("selectMethod", Module)]
    internal static extern void SelectMethod(int method);

    /// <summary>Highlights the methods whose name contains the text; returns how many, or -1 for no search.</summary>
    [JSImport("search", Module)]
    internal static extern int Search(string text);

    [JSImport("resetZoom", Module)]
    internal static extern void ResetZoom();

    [JSImport("mountWorkspace", Module)]
    internal static extern void MountWorkspace();

    [JSImport("mountHeap", Module)]
    internal static extern void MountHeap();

    [JSImport("mountBackdrop", Module)]
    internal static extern void MountBackdrop();

    [JSImport("unmount", Module)]
    internal static extern void Unmount();
}
