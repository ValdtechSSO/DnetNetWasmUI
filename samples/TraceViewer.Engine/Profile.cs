using System;
using System.Collections.Generic;

namespace TraceViewer.Engine;

/// <summary>
/// The analysis of a finished trace. Building it resolves every return address to its method and merges the stacks into one call
/// tree, stored as flat arrays where a parent always comes before its children. Each view (flame graph, call tree, hot methods,
/// timeline) is then one or two passes over those arrays, so a new time range or thread is answered in milliseconds.
/// Times are thread time: a sample stands for the interval until the thread's next sample, as PerfView and dotnet-trace compute it.
/// </summary>
public sealed class Profile
{
    /// <summary>Pseudo-method for the time a thread spent outside managed code (native code, or blocked).</summary>
    public const int NativeMethod = 0;

    /// <summary>Pseudo-method for frames the trace gives no method for.</summary>
    public const int UnknownMethod = 1;

    public const byte CategoryNative = 0, CategoryUnknown = 1, CategoryApp = 2, CategoryFramework = 3;

    private readonly TraceData data;

    // ---- methods (0 and 1 are the pseudo-methods)
    public string[] MethodNames { get; }
    public string[] MethodModules { get; }
    public byte[] MethodCategories { get; }

    // ---- the call tree: node 0 is the root, a parent's index is lower than its children's
    public int CallCount { get; }
    private readonly int[] callParent, callMethod, childStart, childList;
    private readonly bool[] callRecursive;   // an ancestor is the same method: its time is already in that ancestor's total
    private readonly int maxDepth;
    public int UnresolvedFrames { get; }

    // ---- samples
    private readonly int sampleCount;
    private readonly double[] sampleMs;
    private readonly float[] sampleWeight;
    private readonly int[] sampleCall;
    private readonly ushort[] sampleThread;
    private readonly bool[] sampleManaged;
    public double DurationMs { get; }

    // ---- threads, busiest first
    public int ThreadCount { get; }
    public long[] ThreadIds { get; }
    public string[] ThreadRoots { get; }
    public double[] ThreadMs { get; }
    public double[] ThreadManagedMs { get; }

    // ---- the current selection (thread, time range, managed only) and what it adds up to
    private readonly double[] self, total, methodSelf, methodTotal;
    private readonly bool[] expanded;
    public double SelectionMs { get; private set; }
    public int SelectionSamples { get; private set; }

    // ---- scratch for the tree walks
    private int[] scratch = new int[1 << 10];
    private readonly int[] walkNode, walkFrom, walkTo, levelBase;
    private readonly double[] walkX;
    private readonly HeaviestFirst heaviestFirst;

    public Profile(TraceData data)
    {
        this.data = data;
        sampleCount = data.SampleCount;
        sampleMs = data.SampleMs;
        sampleManaged = data.SampleManaged;

        // ---- methods
        var methods = data.MethodNames.Count + 2;
        MethodNames = new string[methods];
        MethodModules = new string[methods];
        MethodCategories = new byte[methods];
        MethodNames[NativeMethod] = "[native]";
        MethodNames[UnknownMethod] = "[unknown]";
        MethodModules[NativeMethod] = MethodModules[UnknownMethod] = "";
        MethodCategories[NativeMethod] = CategoryNative;
        MethodCategories[UnknownMethod] = CategoryUnknown;
        for (var i = 2; i < methods; i++)
        {
            var type = data.MethodTypes[i - 2];
            MethodNames[i] = DisplayName(type, data.MethodNames[i - 2]);
            MethodModules[i] = data.ModuleNames.TryGetValue(data.MethodModules[i - 2], out var module) ? module : "";
            MethodCategories[i] = IsFramework(MethodModules[i], type) ? CategoryFramework : CategoryApp;
        }

        // ---- address ranges, sorted, to resolve return addresses by binary search
        var ranges = data.RangeCount;
        var rangeStart = new ulong[ranges];
        var rangeOrder = new int[ranges];
        Array.Copy(data.RangeStart, rangeStart, ranges);
        for (var i = 0; i < ranges; i++) rangeOrder[i] = i;
        Array.Sort(rangeStart, rangeOrder);

        int Resolve(ulong ip)
        {
            // A caller's frame holds the address after the call, which can be the next method's first byte: look just before it.
            for (var probe = ip - 1; ; probe = ip)
            {
                int low = 0, high = ranges - 1, found = -1;
                while (low <= high)
                {
                    var middle = (low + high) >> 1;
                    if (rangeStart[middle] <= probe)
                    {
                        found = middle;
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle - 1;
                    }
                }

                if (found >= 0)
                {
                    var range = rangeOrder[found];
                    if (probe - rangeStart[found] < data.RangeSize[range]) return data.RangeMethod[range] + 2;
                }

                if (probe == ip) return UnknownMethod;
            }
        }

        // ---- the call tree: stacks that differ only in addresses inside the same methods merge
        var nodes = data.NodeCount;
        var capacity = Math.Max(16, nodes);
        var parents = new int[capacity];
        var callees = new int[capacity];
        var count = 1;
        parents[0] = -1;
        callees[0] = -1;
        var table = new int[TableSize(capacity)];

        int CallChild(int parent, int method)
        {
            var mask = table.Length - 1;
            var slot = Slot(parent, method, mask);
            while (true)
            {
                var entry = table[slot];
                if (entry == 0) break;
                if (parents[entry - 1] == parent && callees[entry - 1] == method) return entry - 1;
                slot = (slot + 1) & mask;
            }

            if (count == parents.Length)
            {
                Array.Resize(ref parents, count * 2);
                Array.Resize(ref callees, count * 2);
            }

            var node = count++;
            parents[node] = parent;
            callees[node] = method;
            table[slot] = node + 1;
            if (count * 2 > table.Length)
            {
                table = new int[table.Length * 2];
                mask = table.Length - 1;
                for (var i = 1; i < count; i++)
                {
                    slot = Slot(parents[i], callees[i], mask);
                    while (table[slot] != 0) slot = (slot + 1) & mask;
                    table[slot] = i + 1;
                }
            }

            return node;
        }

        var callOf = new int[nodes];
        var unresolved = 0;
        for (var node = 1; node < nodes; node++)
        {
            var method = Resolve(data.NodeIp[node]);
            if (method == UnknownMethod) unresolved++;
            callOf[node] = CallChild(callOf[data.NodeParent[node]], method);
        }

        UnresolvedFrames = unresolved;

        // A sample taken outside managed code hangs from a pseudo-frame, so a method's own time is only what it ran itself.
        sampleCall = new int[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var call = callOf[data.SampleNode[i]];
            sampleCall[i] = sampleManaged[i] ? call : CallChild(call, NativeMethod);
        }

        CallCount = count;
        callParent = parents;
        callMethod = callees;

        // ---- children, as one array indexed by parent
        childStart = new int[count + 1];
        for (var i = 1; i < count; i++) childStart[callParent[i] + 1]++;
        for (var i = 0; i < count; i++) childStart[i + 1] += childStart[i];
        childList = new int[Math.Max(1, count - 1)];
        var next = new int[count];
        Array.Copy(childStart, next, count);
        for (var i = 1; i < count; i++) childList[next[callParent[i]]++] = i;

        var depth = new int[count];
        for (var i = 1; i < count; i++)
        {
            depth[i] = depth[callParent[i]] + 1;
            if (depth[i] > maxDepth) maxDepth = depth[i];
        }

        walkNode = new int[maxDepth + 2];
        walkFrom = new int[maxDepth + 2];
        walkTo = new int[maxDepth + 2];
        levelBase = new int[maxDepth + 2];
        walkX = new double[maxDepth + 2];

        // ---- recursion: walk the tree counting how many times each method is on the current path
        callRecursive = new bool[count];
        var onPath = new int[methods];
        var level = 0;
        walkNode[0] = 0;
        walkFrom[0] = childStart[0];
        while (level >= 0)
        {
            var node = walkNode[level];
            if (walkFrom[level] < childStart[node + 1])
            {
                var child = childList[walkFrom[level]++];
                callRecursive[child] = onPath[callMethod[child]]++ > 0;
                level++;
                walkNode[level] = child;
                walkFrom[level] = childStart[child];
            }
            else
            {
                if (node != 0) onPath[callMethod[node]]--;
                level--;
            }
        }

        // ---- thread time: a sample lasts until the same thread's next one. After a gap (sampling stalled) it lasts one interval.
        var threads = data.ThreadIds.Count;
        sampleWeight = new float[sampleCount];
        var previous = new int[threads];
        Array.Fill(previous, -1);
        var interval = data.SampleIntervalMs;
        var longest = interval * 100;
        double last = 0;
        for (var i = 0; i < sampleCount; i++)
        {
            var thread = data.SampleThread[i];
            var before = previous[thread];
            if (before >= 0)
            {
                var elapsed = sampleMs[i] - sampleMs[before];
                sampleWeight[before] = (float)(elapsed > 0 && elapsed <= longest ? elapsed : interval);
            }

            previous[thread] = i;
            if (sampleMs[i] > last) last = sampleMs[i];
        }

        for (var thread = 0; thread < threads; thread++)
        {
            if (previous[thread] >= 0) sampleWeight[previous[thread]] = (float)interval;
        }

        DurationMs = sampleCount > 0 ? last + interval : 0;

        // ---- threads, busiest first, each named after the method at the bottom of most of its stacks
        var threadMs = new double[threads];
        var managedMs = new double[threads];
        for (var i = 0; i < sampleCount; i++)
        {
            threadMs[data.SampleThread[i]] += sampleWeight[i];
            if (sampleManaged[i]) managedMs[data.SampleThread[i]] += sampleWeight[i];
        }

        var order = new int[threads];
        for (var i = 0; i < threads; i++) order[i] = i;
        Array.Sort(order, (a, b) => managedMs[b] != managedMs[a] ? managedMs[b].CompareTo(managedMs[a]) : threadMs[b].CompareTo(threadMs[a]));
        var rank = new ushort[threads];
        for (var i = 0; i < threads; i++) rank[order[i]] = (ushort)i;

        // The outermost frame of each stack that is not the runtime starting the thread: what the thread is for.
        var plumbing = new bool[methods];
        plumbing[NativeMethod] = plumbing[UnknownMethod] = true;
        for (var i = 2; i < methods; i++)
        {
            plumbing[i] = MethodNames[i].StartsWith("System.Threading.Thread.Start", StringComparison.Ordinal)
                || MethodNames[i].StartsWith("System.Threading.ExecutionContext.Run", StringComparison.Ordinal);
        }

        var outermost = new int[count];
        for (var i = 1; i < count; i++)
        {
            var above = outermost[callParent[i]];
            outermost[i] = above != 0 ? above : plumbing[callMethod[i]] ? 0 : i;
        }
        var rootTally = new Dictionary<long, double>();
        sampleThread = new ushort[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            var thread = rank[data.SampleThread[i]];
            sampleThread[i] = thread;
            var key = ((long)thread << 32) | (uint)outermost[sampleCall[i]];
            rootTally[key] = rootTally.TryGetValue(key, out var ms) ? ms + sampleWeight[i] : sampleWeight[i];
        }

        ThreadCount = threads;
        ThreadIds = new long[threads];
        ThreadMs = new double[threads];
        ThreadManagedMs = new double[threads];
        ThreadRoots = new string[threads];
        var best = new double[threads];
        for (var i = 0; i < threads; i++)
        {
            ThreadIds[i] = data.ThreadIds[order[i]];
            ThreadMs[i] = threadMs[order[i]];
            ThreadManagedMs[i] = managedMs[order[i]];
            ThreadRoots[i] = "";
        }

        foreach (var pair in rootTally)
        {
            var thread = (int)(pair.Key >> 32);
            var anchor = (int)(pair.Key & 0xFFFFFFFF);
            if (anchor == 0 || pair.Value <= best[thread]) continue;
            var method = callMethod[anchor];
            best[thread] = pair.Value;
            ThreadRoots[thread] = MethodNames[method];
        }

        self = new double[count];
        total = new double[count];
        methodSelf = new double[methods];
        methodTotal = new double[methods];
        expanded = new bool[count];
        heaviestFirst = new HeaviestFirst(total);
        Select(-1, 0, double.MaxValue, false);
        ExpandHotPath(0);
    }

    private static int TableSize(int entries)
    {
        var size = 1 << 10;
        while (size < entries * 2) size *= 2;
        return size;
    }

    private static int Slot(int parent, int method, int mask) =>
        (int)((((ulong)(uint)parent << 32 | (uint)method) * 0x9E3779B97F4A7C15UL) >> 32) & mask;

    private static bool IsFramework(string module, string type)
    {
        var name = module.Length > 0 ? module : type;
        return name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal)
            || name.StartsWith("Internal.", StringComparison.Ordinal) || name == "System" || name == "mscorlib" || name == "netstandard"
            || type.StartsWith("dynamicClass", StringComparison.Ordinal) || type.Length == 0;
    }

    /// <summary>
    /// "Type.Method" as a developer would write it. The compiler's names for lambdas, local functions and state machines are
    /// turned back into the method that declares them (<c>Shop.Cart+&lt;Pay&gt;d__3.MoveNext</c> reads
    /// <c>Shop.Cart.Pay (MoveNext)</c>) and generic arguments lose their namespaces
    /// (<c>List`1[System.Int32]</c> reads <c>List&lt;Int32&gt;</c>).
    /// </summary>
    internal static string DisplayName(string type, string name)
    {
        type = type.Replace("System.__Canon", "T");
        var stateMachine = false;
        var bracket = type.IndexOf('[');
        var generated = type.IndexOf("+<", StringComparison.Ordinal);
        if (generated >= 0 && (bracket < 0 || generated < bracket))
        {
            // Compiler-generated nested types: closures (<>c, <>c__DisplayClass) and state machines (<Method>d__N).
            var tail = bracket < 0 ? type.Substring(generated + 1) : type.Substring(generated + 1, bracket - generated - 1);
            var innermost = tail.LastIndexOf("+<", StringComparison.Ordinal);
            var last = innermost >= 0 ? tail.Substring(innermost + 1) : tail;
            if (name == "MoveNext" && last.Length > 2 && last[1] != '>')
            {
                var close = last.LastIndexOf('>');
                if (close > 1)
                {
                    name = last.Substring(1, close - 1);
                    stateMachine = true;
                }
            }

            type = bracket < 0 ? type.Substring(0, generated) : type.Substring(0, generated) + type.Substring(bracket);
        }

        var kind = "";
        if (name.Length > 2 && name[0] == '<')
        {
            var close = name.IndexOf('>');
            if (close > 1)
            {
                var owner = name.Substring(1, close - 1);
                var local = name.IndexOf(">g__", StringComparison.Ordinal);
                if (local >= 0)
                {
                    var bar = name.IndexOf('|', local);
                    name = owner + "." + (bar > local ? name.Substring(local + 4, bar - local - 4) : name.Substring(local + 4));
                    kind = "local";
                }
                else if (name.IndexOf(">b__", StringComparison.Ordinal) >= 0)
                {
                    name = owner;
                    kind = "lambda";
                }
            }
        }

        var note = stateMachine ? (kind.Length > 0 ? " (" + kind + ", MoveNext)" : " (MoveNext)") : kind.Length > 0 ? " (" + kind + ")" : "";
        type = SimplifyType(type);
        return type.Length == 0 ? name + note : type + "." + name + note;
    }

    /// <summary><c>Dictionary`2+Enumerator[System.String,System.Int32]</c> → <c>Dictionary.Enumerator&lt;String,Int32&gt;</c>.</summary>
    private static string SimplifyType(string type)
    {
        if (type.IndexOf('`') < 0 && type.IndexOf('[') < 0) return type.Replace('+', '.');
        var text = new System.Text.StringBuilder(type.Length);
        var depth = 0;
        var argument = -1;   // where the generic argument being copied starts in the output, to drop its namespace
        for (var i = 0; i < type.Length; i++)
        {
            var c = type[i];
            if (c == '`')
            {
                while (i + 1 < type.Length && char.IsAsciiDigit(type[i + 1])) i++;
            }
            else if (c == '[' && i + 1 < type.Length && type[i + 1] is ']' or ',')
            {
                // An array: "[]" or "[,]".
                while (i < type.Length && type[i] != ']') text.Append(type[i++]);
                text.Append(']');
            }
            else if (c == '[')
            {
                if (depth > 0 && argument >= 0) Shorten(text, argument);
                text.Append('<');
                depth++;
                argument = text.Length;
            }
            else if (c == ',' && depth > 0)
            {
                if (argument >= 0) Shorten(text, argument);
                text.Append(',');
                argument = text.Length;
            }
            else if (c == ']' && depth > 0)
            {
                if (argument >= 0) Shorten(text, argument);
                text.Append('>');
                depth--;
                argument = -1;
            }
            else
            {
                text.Append(depth == 0 && c == '+' ? '.' : c);
            }
        }

        return text.ToString();
    }

    // A generic argument: "System.Threading.Tasks.VoidTaskResult" → "VoidTaskResult", "Shop.Cart+<Pay>d__3" → "Pay".
    private static void Shorten(System.Text.StringBuilder text, int from)
    {
        var argument = text.ToString(from, text.Length - from);
        var generated = argument.LastIndexOf("+<", StringComparison.Ordinal);
        if (generated >= 0)
        {
            var close = argument.LastIndexOf('>');
            if (close > generated + 2) argument = argument.Substring(generated + 2, close - generated - 2);
            var inner = argument.IndexOf('>');
            if (argument.Length > 1 && argument[0] == '<' && inner > 1) argument = argument.Substring(1, inner - 1);
        }
        else
        {
            argument = argument.Substring(argument.LastIndexOf('.') + 1).Replace('+', '.');
        }

        text.Length = from;
        text.Append(argument);
    }

    // ------------------------------------------------------------------ selection

    /// <summary>
    /// Adds up the samples of one thread (or all, -1) inside a time range: each call node's own time and, with one pass from the
    /// last node to the first, the time including its callees; then the same per method.
    /// </summary>
    public void Select(int thread, double fromMs, double toMs, bool managedOnly)
    {
        Array.Clear(self);
        double sum = 0;
        var samples = 0;
        for (var i = 0; i < sampleCount; i++)
        {
            if (thread >= 0 && sampleThread[i] != thread) continue;
            var at = sampleMs[i];
            if (at < fromMs || at > toMs) continue;
            if (managedOnly && !sampleManaged[i]) continue;
            self[sampleCall[i]] += sampleWeight[i];
            sum += sampleWeight[i];
            samples++;
        }

        SelectionMs = sum;
        SelectionSamples = samples;
        Array.Copy(self, total, CallCount);
        for (var node = CallCount - 1; node > 0; node--) total[callParent[node]] += total[node];

        Array.Clear(methodSelf);
        Array.Clear(methodTotal);
        for (var node = 1; node < CallCount; node++)
        {
            var method = callMethod[node];
            methodSelf[method] += self[node];
            if (!callRecursive[node]) methodTotal[method] += total[node];
        }
    }

    /// <summary>The methods with time in the selection, as (method, own ms, total ms) triples.</summary>
    public double[] HotMethods()
    {
        var count = 0;
        for (var method = 0; method < methodTotal.Length; method++)
        {
            if (methodTotal[method] > 0) count++;
        }

        var rows = new double[count * 3];
        var at = 0;
        for (var method = 0; method < methodTotal.Length; method++)
        {
            if (methodTotal[method] <= 0) continue;
            rows[at++] = method;
            rows[at++] = methodSelf[method];
            rows[at++] = methodTotal[method];
        }

        return rows;
    }

    // ------------------------------------------------------------------ flame graph

    /// <summary>
    /// The flame graph below <paramref name="root"/>: (call node, depth, method, x, width, own time) per box, in milliseconds, callees left
    /// to right from the heaviest. Boxes narrower than <paramref name="minWidth"/>, or outside the visible range
    /// <paramref name="viewFrom"/>–<paramref name="viewTo"/>, are left out with everything below them, so the answer stays the size
    /// of the screen however deep the zoom.
    /// </summary>
    public double[] Flame(int root, double minWidth, double viewFrom, double viewTo)
    {
        if ((uint)root >= (uint)CallCount || total[root] <= 0) return [];
        var boxes = new Rows(6, 256);
        boxes.Add6(root, 0, callMethod[root], 0, total[root], self[root]);
        var top = 0;
        var level = 0;
        levelBase[0] = 0;
        walkX[0] = 0;
        walkFrom[0] = top;
        walkTo[0] = top = PushChildren(root, top, minWidth);
        while (level >= 0)
        {
            if (walkFrom[level] < walkTo[level])
            {
                var child = scratch[walkFrom[level]++];
                var x = walkX[level];
                walkX[level] += total[child];
                if (x > viewTo || x + total[child] < viewFrom) continue;
                boxes.Add6(child, level + 1, callMethod[child], x, total[child], self[child]);
                level++;
                levelBase[level] = top;
                walkX[level] = x;
                walkFrom[level] = top;
                walkTo[level] = top = PushChildren(child, top, minWidth);
            }
            else
            {
                top = levelBase[level];
                level--;
            }
        }

        return boxes.ToArray();
    }

    /// <summary>Puts the children of <paramref name="node"/> that are at least <paramref name="threshold"/> wide on the scratch stack, heaviest first.</summary>
    private int PushChildren(int node, int top, double threshold)
    {
        var from = top;
        for (var i = childStart[node]; i < childStart[node + 1]; i++)
        {
            var child = childList[i];
            if (total[child] < threshold || total[child] <= 0) continue;
            if (top == scratch.Length) Array.Resize(ref scratch, top * 2);
            scratch[top++] = child;
        }

        var length = top - from;
        if (length > 1)
        {
            if (length <= 12)
            {
                for (var i = from + 1; i < top; i++)
                {
                    var moved = scratch[i];
                    var j = i - 1;
                    while (j >= from && total[scratch[j]] < total[moved])
                    {
                        scratch[j + 1] = scratch[j];
                        j--;
                    }

                    scratch[j + 1] = moved;
                }
            }
            else
            {
                Array.Sort(scratch, from, length, heaviestFirst);
            }
        }

        return top;
    }

    private sealed class HeaviestFirst(double[] total) : IComparer<int>
    {
        public int Compare(int a, int b) => total[b].CompareTo(total[a]);
    }

    /// <summary>The (call node, method) pairs from the root down to <paramref name="node"/>, for the flame graph's zoom trail.</summary>
    public int[] Path(int node)
    {
        if ((uint)node >= (uint)CallCount) return [];
        var length = 0;
        for (var at = node; at > 0; at = callParent[at]) length++;
        var path = new int[length * 2];
        for (var at = node; at > 0; at = callParent[at])
        {
            length--;
            path[length * 2] = at;
            path[length * 2 + 1] = callMethod[at];
        }

        return path;
    }

    // ------------------------------------------------------------------ call tree

    /// <summary>
    /// The visible rows of the call tree, top down: (call node, depth, method, total ms, own ms, flags) where flag 1 means it has
    /// callees and flag 2 that it is expanded. Only expanded nodes are walked, so the cost follows what is on screen.
    /// </summary>
    public double[] Tree(int maxRows)
    {
        var rows = new Rows(6, 128);
        var top = 0;
        var level = 0;
        levelBase[0] = 0;
        walkFrom[0] = top;
        walkTo[0] = top = PushChildren(0, top, 0);
        while (level >= 0 && rows.Count < maxRows)
        {
            if (walkFrom[level] < walkTo[level])
            {
                var child = scratch[walkFrom[level]++];
                var hasCallees = total[child] - self[child] > 1e-9;
                var open = hasCallees && expanded[child];
                rows.Add6(child, level, callMethod[child], total[child], self[child], (hasCallees ? 1 : 0) | (open ? 2 : 0));
                if (!open) continue;
                level++;
                levelBase[level] = top;
                walkFrom[level] = top;
                walkTo[level] = top = PushChildren(child, top, 0);
            }
            else
            {
                top = levelBase[level];
                level--;
            }
        }

        return rows.ToArray();
    }

    public void Toggle(int node)
    {
        if ((uint)node < (uint)CallCount) expanded[node] = !expanded[node];
    }

    /// <summary>Opens the path that carries most of the time below <paramref name="node"/>, until the time spreads out.</summary>
    public void ExpandHotPath(int node)
    {
        if ((uint)node >= (uint)CallCount) return;
        for (var steps = 0; steps < 200; steps++)
        {
            expanded[node] = true;
            var heaviest = -1;
            for (var i = childStart[node]; i < childStart[node + 1]; i++)
            {
                var child = childList[i];
                if (total[child] > 0 && (heaviest < 0 || total[child] > total[heaviest])) heaviest = child;
            }

            if (heaviest < 0 || (node != 0 && total[heaviest] < total[node] * 0.35)) return;
            node = heaviest;
        }
    }

    public void CollapseAll() => Array.Clear(expanded);

    // ------------------------------------------------------------------ one method

    /// <summary>
    /// Who calls a method and what it calls, in the selection: (kind, method, ms) with kind 0 for callers and 1 for callees, the
    /// heaviest <paramref name="limit"/> of each. A caller of -1 is the bottom of a thread's stack.
    /// </summary>
    public double[] Neighbours(int method, int limit)
    {
        var callers = new Dictionary<int, double>();
        var callees = new Dictionary<int, double>();
        for (var node = 1; node < CallCount; node++)
        {
            if (callMethod[node] != method || total[node] <= 0) continue;
            if (!callRecursive[node])
            {
                var caller = callParent[node] == 0 ? -1 : callMethod[callParent[node]];
                callers[caller] = callers.TryGetValue(caller, out var ms) ? ms + total[node] : total[node];
            }

            for (var i = childStart[node]; i < childStart[node + 1]; i++)
            {
                var child = childList[i];
                if (total[child] <= 0 || callMethod[child] == method) continue;
                callees[callMethod[child]] = callees.TryGetValue(callMethod[child], out var ms) ? ms + total[child] : total[child];
            }
        }

        var rows = new Rows(3, 16);
        AddHeaviest(rows, callers, 0, limit);
        AddHeaviest(rows, callees, 1, limit);
        return rows.ToArray();
    }

    private static void AddHeaviest(Rows rows, Dictionary<int, double> tally, int kind, int limit)
    {
        var methods = new int[tally.Count];
        var weights = new double[tally.Count];
        var at = 0;
        foreach (var pair in tally)
        {
            methods[at] = pair.Key;
            weights[at++] = -pair.Value;
        }

        Array.Sort(weights, methods);
        for (var i = 0; i < methods.Length && i < limit; i++) rows.Add3(kind, methods[i], -weights[i]);
    }

    public double MethodSelf(int method) => (uint)method < (uint)methodSelf.Length ? methodSelf[method] : 0;

    public double MethodTotal(int method) => (uint)method < (uint)methodTotal.Length ? methodTotal[method] : 0;

    // ------------------------------------------------------------------ timeline

    /// <summary>
    /// Thread time per thread over the whole trace, in <paramref name="buckets"/> equal slices: for each thread, the managed
    /// milliseconds of every slice and then the milliseconds outside managed code. Independent of the selection.
    /// </summary>
    public double[] Timeline(int buckets)
    {
        var lanes = new double[ThreadCount * buckets * 2];
        if (DurationMs <= 0 || buckets <= 0) return lanes;
        var scale = buckets / DurationMs;
        for (var i = 0; i < sampleCount; i++)
        {
            var bucket = (int)(sampleMs[i] * scale);
            if (bucket >= buckets) bucket = buckets - 1;
            lanes[(sampleThread[i] * 2 + (sampleManaged[i] ? 0 : 1)) * buckets + bucket] += sampleWeight[i];
        }

        return lanes;
    }

    /// <summary>Rows of doubles that grow: what the views hand to JavaScript as one Float64Array.</summary>
    private sealed class Rows(int width, int capacity)
    {
        private double[] values = new double[width * capacity];
        private int length;

        public int Count => length / width;

        private void Reserve()
        {
            if (length + width > values.Length) Array.Resize(ref values, values.Length * 2);
        }

        public void Add6(double a, double b, double c, double d, double e, double f)
        {
            Reserve();
            values[length++] = a;
            values[length++] = b;
            values[length++] = c;
            values[length++] = d;
            values[length++] = e;
            values[length++] = f;
        }

        public void Add3(double a, double b, double c)
        {
            Reserve();
            values[length++] = a;
            values[length++] = b;
            values[length++] = c;
        }

        public double[] ToArray()
        {
            var result = new double[length];
            Array.Copy(values, result, length);
            return result;
        }
    }
}
