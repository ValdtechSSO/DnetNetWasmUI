using System;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.NetWasm.Showcase;

/// <summary>
/// The /AirTraffic radar (atc.mjs): a WebGL canvas that draws every flight from views onto the simulation's buffers (one native
/// copy per frame, no marshalled array), plus the camera, the draggable storm and picking.
/// </summary>
internal static partial class AtcBrowser
{
    private const string Module = "showcase.atc";

    [JSImport("startRadar", Module)]
    internal static extern JSSubscription StartRadar(string hostId, string airports, Action<string> onInput);

    [JSImport("drawRadar", Module)]
    internal static extern void DrawRadar(
        [JSMarshalAs<JSType.MemoryView>] Span<float> positions,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> status,
        int count, bool stormOn, double stormX, double stormY, double stormRadiusDeg);

    [JSImport("trackFlight", Module)]
    internal static extern void TrackFlight(int index, string label);

    [JSImport("resetView", Module)]
    internal static extern void ResetView();

    [JSImport("scrollGridToRow", Module)]
    internal static extern void ScrollGridToRow(string hostId, int viewIndex, int rowCount, int rowHeight);
}
