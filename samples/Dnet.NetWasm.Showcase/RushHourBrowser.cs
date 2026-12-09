using System;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.NetWasm.Showcase;

internal static partial class RushHourBrowser
{
    [JSImport("startRushHour", "showcase.browser")]
    internal static extern JSSubscription Start(string names, Action<string> snapshot);

    [JSImport("configureRushHour", "showcase.browser")]
    internal static extern void Configure(int population, int rate, bool closed, bool paused, bool follow, int station);
}
