using System;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text;

namespace TraceViewer.Engine;

/// <summary>
/// What the worker calls. One trace at a time: <c>reset</c>, <c>feed</c> for each chunk of the file, <c>finish</c>, then the views.
/// Rows cross as number arrays (typed arrays in JavaScript), strings only for names.
/// </summary>
public static partial class Engine
{
    private static TraceData data = new();
    private static NetTraceReader reader = new(data);
    private static Profile? profile;
    private static string failure = "";

    private static Profile Current => profile ?? throw new InvalidOperationException("no-trace");

    [JSExport("reset")]
    public static void Reset()
    {
        data = new TraceData();
        reader = new NetTraceReader(data);
        profile = null;
        failure = "";
    }

    /// <summary>
    /// Why the file could not be read ("not-nettrace", "unsupported-version", "multiple-processes" or "corrupt"), or empty. A code instead of an
    /// exception, because an exception's message does not cross to JavaScript.
    /// </summary>
    [JSExport("readFailure")]
    public static string Failure() => failure;

    /// <summary>
    /// Reads the next chunk of the file and returns (events, samples, methods) so far, for the progress display, and a fourth
    /// number that is 1 when the file cannot be read: <see cref="Failure"/> then says why.
    /// </summary>
    [JSExport("feed")]
    public static double[] Feed(byte[] chunk)
    {
        if (failure.Length == 0)
        {
            try
            {
                reader.Feed(chunk);
            }
            catch (TraceFormatException exception)
            {
                failure = exception.Message;
            }
            catch (Exception exception) when (exception is ArgumentOutOfRangeException or IndexOutOfRangeException)
            {
                // A length inside the file points outside it.
                failure = "corrupt";
            }
        }

        return [data.EventCount, data.SampleCount, data.MethodNames.Count, failure.Length == 0 ? 0 : 1];
    }

    /// <summary>Builds the profile and describes the trace as JSON. Empty when the file was not a trace: see <see cref="Failure"/>.</summary>
    [JSExport("finish")]
    public static string Finish()
    {
        if (failure.Length == 0 && reader.BytesRead == 0) failure = "not-nettrace";
        if (failure.Length > 0) return "";
        var built = new Profile(data);
        profile = built;

        double pauseMs = 0, longestPause = 0;
        for (var i = 0; i + 2 < data.GcPauses.Count; i += 3)
        {
            var pause = data.GcPauses[i + 1] - data.GcPauses[i];
            pauseMs += pause;
            if (pause > longestPause) longestPause = pause;
        }

        double allocated = 0;
        foreach (var bytes in data.AllocationBytes) allocated += bytes;

        var json = new StringBuilder(2048);
        json.Append('{');
        Number(json, "durationMs", built.DurationMs);
        Number(json, "events", data.EventCount);
        Number(json, "samples", data.SampleCount);
        Number(json, "stacks", data.StackCount);
        Number(json, "frames", data.NodeCount - 1);
        Number(json, "callNodes", built.CallCount - 1);
        Number(json, "unresolved", built.UnresolvedFrames);
        Number(json, "methods", data.MethodNames.Count);
        Number(json, "modules", data.ModuleNames.Count);
        Number(json, "processors", data.Processors);
        Number(json, "pointerSize", data.PointerSize);
        Number(json, "processId", data.ProcessId);
        Number(json, "intervalMs", data.SampleIntervalMs);
        Number(json, "gen0", data.GcCount[0]);
        Number(json, "gen1", data.GcCount[1]);
        Number(json, "gen2", data.GcCount[2]);
        Number(json, "pauses", data.GcPauses.Count / 3);
        Number(json, "pauseMs", pauseMs);
        Number(json, "longestPauseMs", longestPause);
        Number(json, "allocatedBytes", allocated);
        json.Append("\"complete\":").Append(reader.Completed ? "true" : "false").Append(',');
        json.Append("\"startUtc\":");
        Text(json, data.StartUtc == default ? "" : data.StartUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        json.Append(",\"threads\":[");
        for (var i = 0; i < built.ThreadCount; i++)
        {
            if (i > 0) json.Append(',');
            json.Append('{');
            Number(json, "id", built.ThreadIds[i]);
            Number(json, "ms", built.ThreadMs[i]);
            Number(json, "managedMs", built.ThreadManagedMs[i]);
            json.Append("\"root\":");
            Text(json, built.ThreadRoots[i]);
            json.Append('}');
        }

        json.Append("]}");
        return json.ToString();
    }

    private static void Number(StringBuilder json, string name, double value) =>
        json.Append('"').Append(name).Append("\":").Append(value.ToString("R", CultureInfo.InvariantCulture)).Append(',');

    private static void Text(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (var c in value)
        {
            if (c == '"' || c == '\\') json.Append('\\').Append(c);
            else if (c < ' ') json.Append(' ');
            else json.Append(c);
        }

        json.Append('"');
    }

    [JSExport("methodNames")]
    public static string[] MethodNames() => Current.MethodNames;

    [JSExport("methodModules")]
    public static string[] MethodModules() => Current.MethodModules;

    /// <summary>Per method: 0 outside managed code, 1 unknown, 2 the application's code, 3 the framework's.</summary>
    [JSExport("methodCategories")]
    public static byte[] MethodCategories() => Current.MethodCategories;

    /// <summary>Chooses the samples every view reads: a thread (or -1), a time range and whether to count only managed code. Returns (ms, samples).</summary>
    [JSExport("select")]
    public static double[] Select(int thread, double fromMs, double toMs, bool managedOnly)
    {
        Current.Select(thread, fromMs, toMs, managedOnly);
        return [Current.SelectionMs, Current.SelectionSamples];
    }

    [JSExport("hotMethods")]
    public static double[] HotMethods() => Current.HotMethods();

    [JSExport("flame")]
    public static double[] Flame(int root, double minWidth, double viewFrom, double viewTo) => Current.Flame(root, minWidth, viewFrom, viewTo);

    [JSExport("path")]
    public static int[] Path(int node) => Current.Path(node);

    [JSExport("tree")]
    public static double[] Tree(int maxRows) => Current.Tree(maxRows);

    [JSExport("toggle")]
    public static void Toggle(int node) => Current.Toggle(node);

    [JSExport("expandHotPath")]
    public static void ExpandHotPath(int node) => Current.ExpandHotPath(node);

    [JSExport("collapseAll")]
    public static void CollapseAll() => Current.CollapseAll();

    [JSExport("neighbours")]
    public static double[] Neighbours(int method, int limit) => Current.Neighbours(method, limit);

    [JSExport("timeline")]
    public static double[] Timeline(int buckets) => Current.Timeline(buckets);

    /// <summary>Garbage collection pauses as (start ms, end ms, generation) triples.</summary>
    [JSExport("gcPauses")]
    public static double[] GcPauses() => data.GcPauses.ToArray();

    /// <summary>The heap after each collection as (ms, bytes) pairs.</summary>
    [JSExport("heapSizes")]
    public static double[] HeapSizes() => data.HeapSizes.ToArray();

    [JSExport("allocationTypes")]
    public static string[] AllocationTypes() => data.AllocationTypes.ToArray();

    [JSExport("allocationBytes")]
    public static double[] AllocationBytes() => data.AllocationBytes.ToArray();
}
