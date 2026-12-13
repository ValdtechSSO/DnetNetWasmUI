using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace TraceViewer.Engine;

internal enum EventKind : byte
{
    Other, Sample, MethodLoad, ModuleLoad, GcStart, GcSuspendBegin, GcRestartEnd, GcHeapStats, AllocationTick,
}

/// <summary>
/// What the reader keeps from a trace while it streams by, in flat arrays: the CPU samples, every distinct call stack as a path in
/// one prefix tree of instruction pointers, the address range of each compiled method, garbage collections and allocations.
/// Method names arrive at the end of the file (the runtime's rundown), so addresses are resolved later, by <see cref="Profile"/>.
/// </summary>
public sealed class TraceData
{
    private const string SampleProvider = "Microsoft-DotNETCore-SampleProfiler";
    private const string RuntimeProvider = "Microsoft-Windows-DotNETRuntime";
    private const string RundownProvider = "Microsoft-Windows-DotNETRuntimeRundown";

    // ------------------------------------------------------------------ the trace object
    public DateTime StartUtc { get; private set; }
    public int PointerSize { get; private set; } = 8;
    public int ProcessId { get; private set; }
    public int Processors { get; private set; }
    public double SampleIntervalMs { get; private set; } = 1;
    private long syncQpc;
    private ulong profileProcessId;
    private double msPerTick = 1e-6;

    public long EventCount { get; private set; }

    // ------------------------------------------------------------------ event types (metadata), by id
    private EventKind[] metaKind = new EventKind[64];
    internal string?[] MetaProvider = new string?[64];
    internal string?[] MetaName = new string?[64];
    internal int[] MetaEventId = new int[64];
    internal long[] MetaCount = new long[64];
    internal long[] MetaBytes = new long[64];
    internal int MetaLength;

    // ------------------------------------------------------------------ call stacks: a prefix tree of instruction pointers
    internal int[] NodeParent = new int[1 << 12];
    internal ulong[] NodeIp = new ulong[1 << 12];
    internal int NodeCount = 1;                      // node 0 is the root: the empty stack
    private int[] nodeTable = new int[1 << 13];      // open addressing; holds node + 1
    private int[] stackNode = new int[1 << 10];      // stack id → node; ids restart at every sequence point
    private int stackLimit;
    public long StackCount { get; private set; }

    // ------------------------------------------------------------------ CPU samples
    internal double[] SampleMs = new double[1 << 12];
    internal int[] SampleNode = new int[1 << 12];
    internal ushort[] SampleThread = new ushort[1 << 12];
    internal bool[] SampleManaged = new bool[1 << 12];
    internal int SampleCount;
    internal readonly Dictionary<long, int> ThreadIndex = new();
    internal readonly List<long> ThreadIds = new();

    // ------------------------------------------------------------------ methods and modules
    internal readonly Dictionary<ulong, int> MethodIndex = new();
    internal readonly List<string> MethodTypes = new();
    internal readonly List<string> MethodNames = new();
    internal readonly List<ulong> MethodModules = new();
    internal ulong[] RangeStart = new ulong[1 << 10];
    internal uint[] RangeSize = new uint[1 << 10];
    internal int[] RangeMethod = new int[1 << 10];
    internal int RangeCount;
    internal readonly Dictionary<ulong, string> ModuleNames = new();

    // ------------------------------------------------------------------ garbage collector
    internal readonly int[] GcCount = new int[3];
    internal readonly List<double> GcPauses = new();   // start ms, end ms, generation
    internal readonly List<double> HeapSizes = new();  // ms, bytes after the collection
    private double suspendStart = -1;
    private int pauseGeneration = -1;
    internal readonly Dictionary<ulong, int> AllocationIndex = new();
    internal readonly List<string> AllocationTypes = new();
    internal readonly List<double> AllocationBytes = new();
    internal readonly List<int> AllocationTicks = new();

    internal void ReadTraceObject(ReadOnlySpan<byte> payload)
    {
        ReadClock(payload);
        ProcessId = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(36));
        Processors = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(40));
        SetSamplingRate(BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(44)));
    }

    internal void ReadClock(ReadOnlySpan<byte> payload)
    {
        Span<int> part = stackalloc int[8];
        for (var i = 0; i < 8; i++) part[i] = BinaryPrimitives.ReadInt16LittleEndian(payload.Slice(i * 2));
        try
        {
            // A SYSTEMTIME: year, month, day of week, day, hour, minute, second, millisecond.
            StartUtc = new DateTime(part[0], part[1], part[3], part[4], part[5], part[6], part[7], DateTimeKind.Utc);
        }
        catch (ArgumentOutOfRangeException)
        {
            StartUtc = default;
        }

        syncQpc = BinaryPrimitives.ReadInt64LittleEndian(payload.Slice(16));
        var frequency = BinaryPrimitives.ReadInt64LittleEndian(payload.Slice(24));
        if (frequency > 0) msPerTick = 1000.0 / frequency;
        PointerSize = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(32)) == 4 ? 4 : 8;
    }

    internal void SetTraceProperty(string key, string value)
    {
        if (!int.TryParse(value, out var number)) return;
        switch (key)
        {
            case "ProcessId": ProcessId = number; break;
            case "HardwareThreadCount": Processors = number; break;
            case "ExpectedCPUSamplingRate": SetSamplingRate(number); break;
        }
    }

    private void SetSamplingRate(int rate)
    {
        // Nanoseconds between samples in the files .NET writes; older writers stored milliseconds.
        if (rate > 0) SampleIntervalMs = rate >= 1000 ? rate / 1e6 : rate;
    }

    // ------------------------------------------------------------------ metadata

    internal void OnMetadata(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 14) return;
        var id = BinaryPrimitives.ReadInt32LittleEndian(payload);
        if (id is <= 0 or > 1 << 20) return;
        var p = 4;
        var provider = ReadString(payload, ref p);
        if (p + 4 > payload.Length) return;
        var eventId = BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(p));
        p += 4;
        var name = ReadString(payload, ref p);
        SetMetadata(id, provider, eventId, name);
    }

    internal void SetMetadata(int id, string provider, int eventId, string name)
    {
        if (id >= metaKind.Length)
        {
            var size = metaKind.Length;
            while (size <= id) size *= 2;
            Array.Resize(ref metaKind, size);
            Array.Resize(ref MetaProvider, size);
            Array.Resize(ref MetaName, size);
            Array.Resize(ref MetaEventId, size);
            Array.Resize(ref MetaCount, size);
            Array.Resize(ref MetaBytes, size);
        }

        if (id >= MetaLength) MetaLength = id + 1;
        MetaProvider[id] = provider;
        MetaEventId[id] = eventId;
        MetaName[id] = name;
        metaKind[id] = provider switch
        {
            SampleProvider when eventId == 0 => EventKind.Sample,
            RuntimeProvider => eventId switch
            {
                1 => EventKind.GcStart,
                3 => EventKind.GcRestartEnd,
                4 => EventKind.GcHeapStats,
                9 => EventKind.GcSuspendBegin,
                10 => EventKind.AllocationTick,
                143 => EventKind.MethodLoad,      // MethodLoadVerbose: methods compiled while the trace ran
                152 => EventKind.ModuleLoad,
                _ => EventKind.Other,
            },
            RundownProvider => eventId switch
            {
                143 or 144 => EventKind.MethodLoad,   // MethodDCStartVerbose, MethodDCEndVerbose: every method already compiled
                153 or 154 => EventKind.ModuleLoad,   // ModuleDCStart, ModuleDCEnd
                _ => EventKind.Other,
            },
            _ => EventKind.Other,
        };
    }

    // ------------------------------------------------------------------ events

    internal void OnEvent(int metadataId, long threadId, int stackId, long timestamp, ReadOnlySpan<byte> payload, ulong processId = 0)
    {
        EventCount++;
        if ((uint)metadataId >= (uint)MetaLength) return;
        MetaCount[metadataId]++;
        MetaBytes[metadataId] += payload.Length;
        // Method addresses and GC state belong to one process. Other providers may log system-wide events.
        if (processId != 0 && metaKind[metadataId] != EventKind.Other)
        {
            if (profileProcessId != 0 && profileProcessId != processId) throw new TraceFormatException("multiple-processes");
            profileProcessId = processId;
            if (ProcessId == 0 && processId <= int.MaxValue) ProcessId = (int)processId;
        }
        switch (metaKind[metadataId])
        {
            case EventKind.Sample:
                AddSample(Milliseconds(timestamp), threadId, stackId, payload);
                break;
            case EventKind.MethodLoad:
                AddMethod(payload);
                break;
            case EventKind.ModuleLoad:
                AddModule(payload);
                break;
            case EventKind.GcStart:
                if (payload.Length >= 8)
                {
                    var generation = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(4)), 2u);
                    GcCount[generation]++;
                    if (generation > pauseGeneration) pauseGeneration = generation;
                }

                break;
            case EventKind.GcSuspendBegin:
                // The sample profiler also suspends the runtime, once per sample: only suspensions for a collection count.
                if (payload.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(payload) is 1 or 6)
                {
                    suspendStart = Milliseconds(timestamp);
                    pauseGeneration = -1;
                }

                break;
            case EventKind.GcRestartEnd:
                if (suspendStart >= 0)
                {
                    GcPauses.Add(suspendStart);
                    GcPauses.Add(Milliseconds(timestamp));
                    GcPauses.Add(pauseGeneration);
                    suspendStart = -1;
                }

                break;
            case EventKind.GcHeapStats:
                if (payload.Length >= 56)
                {
                    double bytes = 0;
                    for (var generation = 0; generation < 4; generation++) bytes += BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(generation * 16));
                    if (payload.Length >= 102) bytes += BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(94));   // pinned object heap
                    HeapSizes.Add(Milliseconds(timestamp));
                    HeapSizes.Add(bytes);
                }

                break;
            case EventKind.AllocationTick:
                AddAllocation(payload);
                break;
        }
    }

    private double Milliseconds(long timestamp)
    {
        var ms = (timestamp - syncQpc) * msPerTick;
        return ms < 0 ? 0 : ms;
    }

    private void AddSample(double ms, long threadId, int stackId, ReadOnlySpan<byte> payload)
    {
        if (!ThreadIndex.TryGetValue(threadId, out var thread))
        {
            if (ThreadIds.Count == ushort.MaxValue) return;
            thread = ThreadIds.Count;
            ThreadIndex.Add(threadId, thread);
            ThreadIds.Add(threadId);
        }

        if (SampleCount == SampleMs.Length)
        {
            var size = SampleCount * 2;
            Array.Resize(ref SampleMs, size);
            Array.Resize(ref SampleNode, size);
            Array.Resize(ref SampleThread, size);
            Array.Resize(ref SampleManaged, size);
        }

        SampleMs[SampleCount] = ms;
        SampleNode[SampleCount] = (uint)stackId < (uint)stackLimit ? stackNode[stackId] : 0;
        SampleThread[SampleCount] = (ushort)thread;
        // The sample's type: 1 the thread was outside managed code (native code, or waiting), 2 it was running managed code.
        SampleManaged[SampleCount] = payload.Length >= 4 && BinaryPrimitives.ReadInt32LittleEndian(payload) == 2;
        SampleCount++;
    }

    // MethodLoadVerbose and MethodDCEndVerbose: method id, module id, start address, size, token, flags, then three strings.
    private void AddMethod(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 38) return;
        var methodId = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        var address = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(16));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(24));
        if (!MethodIndex.TryGetValue(methodId, out var method))
        {
            var p = 36;
            var type = ReadString(payload, ref p);
            var name = ReadString(payload, ref p);
            method = MethodNames.Count;
            MethodIndex.Add(methodId, method);
            MethodTypes.Add(type);
            MethodNames.Add(name);
            MethodModules.Add(BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(8)));
        }

        // A method has one range per compiled version (tiered compilation recompiles the hot ones).
        if (RangeCount == RangeStart.Length)
        {
            var grown = RangeCount * 2;
            Array.Resize(ref RangeStart, grown);
            Array.Resize(ref RangeSize, grown);
            Array.Resize(ref RangeMethod, grown);
        }

        RangeStart[RangeCount] = address;
        RangeSize[RangeCount] = size;
        RangeMethod[RangeCount] = method;
        RangeCount++;
    }

    // ModuleLoad and ModuleDCEnd: module id, assembly id, flags, reserved, then the path of the assembly.
    private void AddModule(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 26) return;
        var moduleId = BinaryPrimitives.ReadUInt64LittleEndian(payload);
        if (ModuleNames.ContainsKey(moduleId)) return;
        var p = 24;
        var path = ReadString(payload, ref p);
        var slash = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        var file = path.Substring(slash + 1);
        if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            file = file.Substring(0, file.Length - 4);
        ModuleNames.Add(moduleId, file);
    }

    // GCAllocationTick: amount, kind, CLR instance, 64-bit amount, type id, type name… One arrives about every 100 KiB allocated.
    private void AddAllocation(ReadOnlySpan<byte> payload)
    {
        var typeAt = 18;
        if (payload.Length < typeAt + PointerSize + 2) return;
        double amount = BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(10));
        var typeId = PointerSize == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(payload.Slice(typeAt)) : BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(typeAt));
        if (!AllocationIndex.TryGetValue(typeId, out var index))
        {
            var p = typeAt + PointerSize;
            index = AllocationTypes.Count;
            AllocationIndex.Add(typeId, index);
            AllocationTypes.Add(ReadString(payload, ref p));
            AllocationBytes.Add(0);
            AllocationTicks.Add(0);
        }

        AllocationBytes[index] += amount;
        AllocationTicks[index]++;
    }

    // ------------------------------------------------------------------ stacks

    /// <summary>A stack block: the first id, the count, then each stack as a byte size and its return addresses, innermost first.</summary>
    internal void ReadStacks(ReadOnlySpan<byte> block)
    {
        if (block.Length < 8) throw new TraceFormatException("corrupt");
        var first = BinaryPrimitives.ReadInt32LittleEndian(block);
        var count = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(4));
        if (first < 0 || count < 0 || count > (block.Length - 8) / 4 || first > (1 << 28) - count)
            throw new TraceFormatException("corrupt");
        if (first + count > stackNode.Length)
        {
            var size = stackNode.Length;
            while (size < first + count) size *= 2;
            Array.Resize(ref stackNode, size);
        }

        for (var gap = stackLimit; gap < first; gap++) stackNode[gap] = 0;
        var p = 8;
        for (var i = 0; i < count; i++)
        {
            if (p + 4 > block.Length) throw new TraceFormatException("corrupt");
            var bytes = BinaryPrimitives.ReadInt32LittleEndian(block.Slice(p));
            p += 4;
            if (bytes < 0 || bytes > block.Length - p || bytes % PointerSize != 0) throw new TraceFormatException("corrupt");
            var node = 0;
            if (PointerSize == 8)
            {
                for (var at = p + bytes - 8; at >= p; at -= 8) node = Child(node, BinaryPrimitives.ReadUInt64LittleEndian(block.Slice(at)));
            }
            else
            {
                for (var at = p + bytes - 4; at >= p; at -= 4) node = Child(node, BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(at)));
            }

            stackNode[first + i] = node;
            p += bytes;
        }

        StackCount += count;
        if (first + count > stackLimit) stackLimit = first + count;
    }

    /// <summary>Stack ids start again after a sequence point.</summary>
    internal void SequencePoint() => stackLimit = 0;

    /// <summary>The node for <paramref name="ip"/> called from <paramref name="parent"/>: stacks that share callers share nodes.</summary>
    private int Child(int parent, ulong ip)
    {
        var mask = nodeTable.Length - 1;
        var slot = (int)(((ip * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)parent * 0xC2B2AE3D27D4EB4FUL)) >> 32) & mask;
        while (true)
        {
            var entry = nodeTable[slot];
            if (entry == 0) break;
            var candidate = entry - 1;
            if (NodeParent[candidate] == parent && NodeIp[candidate] == ip) return candidate;
            slot = (slot + 1) & mask;
        }

        if (NodeCount == NodeParent.Length)
        {
            Array.Resize(ref NodeParent, NodeCount * 2);
            Array.Resize(ref NodeIp, NodeCount * 2);
        }

        var node = NodeCount++;
        NodeParent[node] = parent;
        NodeIp[node] = ip;
        nodeTable[slot] = node + 1;
        if (NodeCount * 2 > nodeTable.Length) GrowNodeTable();
        return node;
    }

    private void GrowNodeTable()
    {
        var table = new int[nodeTable.Length * 2];
        var mask = table.Length - 1;
        for (var node = 1; node < NodeCount; node++)
        {
            var slot = (int)(((NodeIp[node] * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)NodeParent[node] * 0xC2B2AE3D27D4EB4FUL)) >> 32) & mask;
            while (table[slot] != 0) slot = (slot + 1) & mask;
            table[slot] = node + 1;
        }

        nodeTable = table;
    }

    /// <summary>A null-terminated UTF-16 string; <paramref name="p"/> ends after the terminator.</summary>
    private static string ReadString(ReadOnlySpan<byte> payload, ref int p)
    {
        var from = p;
        while (p + 1 < payload.Length && (payload[p] | payload[p + 1]) != 0) p += 2;
        var text = new string(MemoryMarshal.Cast<byte, char>(payload.Slice(from, p - from)));
        p += 2;
        return text;
    }
}
