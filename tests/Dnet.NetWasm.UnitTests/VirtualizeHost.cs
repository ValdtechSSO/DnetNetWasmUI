namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// Plays the browser side of DnetVirtualize (the &lt;dnet-virtualize&gt; element of dnet.mjs), as bUnit plays Blazor's Virtualize:
/// the element reports that it is connected, then a viewport tall enough for every row up to MaxItemCount.
/// </summary>
internal static class VirtualizeHost
{
    public static void ShowAll(TestRenderer r)
    {
        foreach (var host in r.FindAll("dnet-virtualize"))
        {
            r.Dispatch(host, new DomEvent("change", value: "ready"));
            r.Dispatch(host, new DomEvent("change", value: "spacer|before|0|0|1000000000|2"));
        }

        Scheduler.Flush();
    }
}
