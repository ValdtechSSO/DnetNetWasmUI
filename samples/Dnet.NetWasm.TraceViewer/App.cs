using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.TraceViewer.Views;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.TraceViewer;

/// <summary>The start screen until a trace is loaded, then the workspace. The state is in <see cref="TraceStore"/>.</summary>
internal sealed class App : Component
{
    protected override Node Build()
    {
        var store = Inject<TraceStore>();
        var ui = Inject<Ui>();

        JSSubscription? session = null;
        OnMount(() => session = TraceBrowser.Start(store.Receive));
        OnCleanup(() => session?.Dispose());

        // The user's choices travel to the engine from here: each effect runs again when a signal it reads changes.
        new Effect(() =>
        {
            if (store.Trace.Value is null) return;
            TraceBrowser.SetQuery(store.Thread.Value, store.RangeFrom.Value, store.RangeTo.Value, store.ManagedOnly.Value);
        });
        new Effect(() =>
        {
            var method = store.SelectedMethod.Value;
            if (store.Trace.Value is null) return;
            if (method < 0) store.Detail.Value = null;
            TraceBrowser.SelectMethod(method);
        });
        new Effect(() =>
        {
            var text = store.SearchText.Value;
            if (store.Trace.Value is null) return;
            store.SearchMatches.Value = TraceBrowser.Search(text);
        });

        return Div(Class("tv-app"),
            When(() => store.Trace.Value is null, () => new LandingView().Render(), () => new WorkspaceView().Render()),
            // Shown while a file is dragged over the window (traceviewer.mjs sets data-tv-drop on <html>).
            Div(Class("tv-drop-veil"), Attr("aria-hidden", "true"),
                Div(Class("tv-drop-veil-card"), Chrome.Icon(Chrome.Upload, "tv-icon tv-icon-xl"),
                    Span(Text(() => ui.T("Suelta la traza para abrirla", "Drop the trace to open it"))))),
            new DnetOverlay { BaseZindex = 1100 });
    }
}
