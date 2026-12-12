using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine = TraceViewer.Engine.Engine;

namespace TraceEngine.Blazor;

/// <summary>
/// The engine's operations for JavaScript, with .NET's <c>[JSExport]</c>: each method only calls the engine's own export
/// (samples/TraceViewer.Engine/Exports.cs), with the same parameters and results. Byte and number arrays cross as typed arrays.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class Exports
{
    [JSExport]
    internal static void Reset() => Engine.Reset();

    [JSExport]
    internal static string ReadFailure() => Engine.Failure();

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] Feed([JSMarshalAs<JSType.Array<JSType.Number>>] byte[] chunk) => Engine.Feed(chunk);

    [JSExport]
    internal static string Finish() => Engine.Finish();

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] Select(int thread, double fromMs, double toMs, bool managedOnly) => Engine.Select(thread, fromMs, toMs, managedOnly);

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] HotMethods() => Engine.HotMethods();

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] Flame(int root, double minWidth, double viewFrom, double viewTo) => Engine.Flame(root, minWidth, viewFrom, viewTo);

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] Tree(int maxRows) => Engine.Tree(maxRows);

    [JSExport]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static double[] Timeline(int buckets) => Engine.Timeline(buckets);
}
