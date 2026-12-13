using System.IO.Compression;
using System.Text;
using TraceViewer.Engine;

namespace Dnet.NetWasm.UnitTests;

public sealed class NetTraceReaderTests
{
    private const string Profiler = "Microsoft-DotNETCore-SampleProfiler";
    private const string Runtime = "Microsoft-Windows-DotNETRuntime";

    [Fact]
    public void Bundled_v4_trace_still_builds_a_profile()
    {
        using var sample = typeof(NetTraceReaderTests).Assembly.GetManifestResourceStream("storefront.nettrace.gz")
            ?? throw new FileNotFoundException();
        using var gzip = new GZipStream(sample, CompressionMode.Decompress);
        var data = new TraceData();
        var reader = new NetTraceReader(data);
        var buffer = new byte[8191];
        int n;
        while ((n = gzip.Read(buffer)) > 0) reader.Feed(buffer.AsSpan(0, n));

        Assert.True(reader.Completed);
        Assert.Equal(50210, data.EventCount);
        Assert.Equal(19110, data.SampleCount);
        Assert.Contains("Storefront", new Profile(data).MethodModules);
    }

    [Fact]
    public void V6_streams_byte_by_byte_and_resolves_sample_stacks_with_late_rundown()
    {
        var trace = Trace(
            Block(99, [1, 2, 3]), // future block in a later minor version
            Block(6, ThreadRow(4200)),
            Block(3, [2, 0, 0xff, 0xff, .. Metadata(150, Profiler, 0, "Muestra ñ"),
                .. Metadata(2, "Microsoft-Windows-DotNETRuntimeRundown", 144, "MethodDCEndVerbose")]),
            Block(5, Bytes(w => { w.Write(1); w.Write(1); w.Write(8); w.Write(0x1008L); })),
            Block(8, [1, 0, 0, 0, 1, 0, 0, 0, 0x85, 1, 65, 1, 66]),
            // All fields including a label index. Second row inherits everything except the timestamp.
            Events(true, [0xdf, 0x96, 1, 0, 7, 0, 7, 1, 110, 1, 4, 2, 0, 0, 0, 0, 3, 2, 0, 0, 0]),
            Events(false, Event(2, 114, Bytes(w =>
            {
                w.Write(10L); w.Write(20L); w.Write(0x1000L); w.Write(32); w.Write(0L);
                w.Write(Encoding.Unicode.GetBytes("Shop\0Price\0()\0"));
            }))),
            Block(0, []));
        var data = new TraceData();
        var reader = new NetTraceReader(data);
        for (var i = 0; i < trace.Length - 1; i++) reader.Feed(trace.AsSpan(i, 1));
        Assert.False(reader.Completed);
        reader.Feed(trace.AsSpan(trace.Length - 1));
        Assert.True(reader.Completed);
        Assert.Equal(trace.Length, reader.BytesRead);
        Assert.Equal(new DateTime(2026, 12, 13, 1, 2, 3, DateTimeKind.Utc), data.StartUtc);
        Assert.Equal(42, data.ProcessId);
        Assert.Equal(8, data.Processors);
        Assert.Equal(2, data.SampleIntervalMs);
        Assert.Equal(3, data.EventCount);
        Assert.Contains("Muestra ñ", data.MetaName);
        var profile = new Profile(data);
        Assert.Equal(4200, Assert.Single(profile.ThreadIds));
        Assert.Equal(15, profile.DurationMs);
        profile.Select(-1, 0, 100, true);
        Assert.Equal(2, profile.SelectionSamples);
        Assert.Equal(5, profile.MethodSelf(Array.IndexOf(profile.MethodNames, "Shop.Price")));
    }

    [Fact]
    public void V6_reuses_thread_stack_and_metadata_indices_across_checkpoints()
    {
        var data = new TraceData();
        var reader = new NetTraceReader(data);
        reader.Feed(Trace(
            Block(6, ThreadRow(4500)),
            Block(3, [0, 0, .. Metadata(1, Profiler, 0, "Sample")]),
            Block(5, [1, 0, 0, 0, 1, 0, 0, 0, 8, 0, 0, 0, 12, 0, 0, 0, 0, 0, 0, 0]),
            Events(false, Event(1, 101, [2, 0, 0, 0], 1)),
            Block(7, [7, 1]),
            Block(6, ThreadRow(4600)),
            Events(false, Event(1, 102, [1, 0, 0, 0])),
            Block(4, Bytes(w => { w.Write(103L); w.Write(3); w.Write(1); w.Write((byte)7); w.Write((byte)1); })),
            Block(6, ThreadRow(4700)),
            Block(3, [0, 0, .. Metadata(1, Runtime, 1, "GCStart"), .. Metadata(2, Profiler, 0, "Sample")]),
            Events(false, [.. Event(1, 104, [0, 0, 0, 0, 2, 0, 0, 0, 1]), .. Event(2, 105, [2, 0, 0, 0])]),
            Block(0, [])));
        Assert.True(reader.Completed);
        Assert.Equal(1, data.GcCount[2]);
        Assert.Equal(3, data.SampleCount);
        Assert.Equal(new long[] { 4500, 4600, 4700 }, data.ThreadIds);
        Assert.NotEqual(0, data.SampleNode[0]);
        Assert.Equal(0, data.SampleNode[2]);
    }

    [Fact]
    public void V6_rejects_references_to_removed_or_flushed_rows()
    {
        foreach (var reset in new[]
        {
            Block(7, [7, 1]),
            Block(4, Bytes(w => { w.Write(100L); w.Write(1); w.Write(0); })),
            Block(4, Bytes(w => { w.Write(100L); w.Write(2); w.Write(0); }))
        })
        {
            var trace = Trace(Block(6, ThreadRow(4500)), Block(3, [0, 0, .. Metadata(1, Profiler, 0, "Sample")]),
                reset, Events(false, Event(1, 101, [2, 0, 0, 0])));
            var reader = new NetTraceReader(new TraceData());
            Assert.Equal("corrupt", Assert.Throws<TraceFormatException>(() => reader.Feed(trace)).Message);
        }
    }

    [Fact]
    public void V6_does_not_merge_managed_profiles_from_different_processes()
    {
        var trace = Trace(Block(6, ThreadRow(4500)), Block(3, [0, 0, .. Metadata(1, Profiler, 0, "Sample")]),
            Events(false, Event(1, 101, [2, 0, 0, 0])), Block(7, [7, 1]),
            Block(6, ThreadRow(4500, 43)), Events(false, Event(1, 102, [2, 0, 0, 0])), Block(0, []));
        var reader = new NetTraceReader(new TraceData());
        Assert.Equal("multiple-processes", Assert.Throws<TraceFormatException>(() => reader.Feed(trace)).Message);
    }

    [Fact]
    public void V6_rejects_unknown_major_versions_and_keeps_partial_files_incomplete()
    {
        var trace = Trace(Block(0, []));
        var reader = new NetTraceReader(new TraceData());
        reader.Feed(trace.AsSpan(0, trace.Length - 1));
        Assert.False(reader.Completed);
        Assert.Equal(trace.Length - 4, reader.BytesRead);
        trace[12] = 7;
        var error = Assert.Throws<TraceFormatException>(() => new NetTraceReader(new TraceData()).Feed(trace));
        Assert.Equal("unsupported-version", error.Message);
    }

    [Fact]
    public void V6_rejects_invalid_lengths_and_varints_inside_complete_blocks()
    {
        foreach (var bad in new[]
        {
            Block(1, []), Block(3, [3, 0]), Block(3, [0, 0, 5, 0, 1]),
            Block(6, [1, 0, 0x80]), Block(7, [7]), Block(4, new byte[15]),
            Events(true, [1, 255, 255, 255, 255, 16, 0]),
            Events(true, [0x10, 0, 128]), Events(false, new byte[52])
        })
        {
            var reader = new NetTraceReader(new TraceData());
            Assert.Equal("corrupt", Assert.Throws<TraceFormatException>(() => reader.Feed(Trace(bad))).Message);
        }
    }

    // Independent wire fixtures. BinaryWriter strings have the required length-prefixed UTF-8 encoding.
    private static byte[] Trace(params byte[][] blocks) => Bytes(w =>
    {
        w.Write("Nettrace"u8); w.Write(0); w.Write(6); w.Write(1);
        w.Write(Block(1, Bytes(t =>
        {
            foreach (short part in new short[] { 2026, 12, 0, 13, 1, 2, 3, 0 }) t.Write(part);
            t.Write(100L); t.Write(1000L); t.Write(8); t.Write(4);
            t.Write("Host"); t.Write("test"); t.Write("ProcessId"); t.Write("42");
            t.Write("ExpectedCPUSamplingRate"); t.Write("2000000"); t.Write("HardwareThreadCount"); t.Write("8");
        })));
        foreach (var block in blocks) w.Write(block);
    });

    private static byte[] Block(int kind, byte[] payload) => Bytes(w =>
    {
        w.Write((kind << 24) | payload.Length); w.Write(payload);
    });

    private static byte[] Row(byte[] bytes) => Bytes(w => { w.Write((ushort)bytes.Length); w.Write(bytes); });

    private static byte[] ThreadRow(int tid, byte pid = 42) => Row(Bytes(w =>
    {
        w.Write(new byte[] { 7, 1 }); w.Write("worker"); w.Write(new byte[] { 2, pid, 4 });
        w.Write("key"); w.Write("value"); w.Write((byte)3); w.Write7BitEncodedInt(tid);
    }));

    private static byte[] Metadata(int index, string provider, int id, string name) => Row(Bytes(w =>
    {
        w.Write7BitEncodedInt(index); w.Write(provider); w.Write7BitEncodedInt(id); w.Write(name);
        w.Write(0); // no field descriptions or optional metadata
    }));

    private static byte[] Events(bool compressed, byte[] rows) =>
        Block(2, [20, 0, (byte)(compressed ? 1 : 0), 0, .. new byte[16], .. rows]);

    private static byte[] Event(int id, long time, byte[] payload, int stack = 0) => Bytes(w =>
    {
        w.Write(48 + payload.Length); w.Write(id | int.MinValue); w.Write(1);
        w.Write(7L); w.Write(7L); w.Write(0); w.Write(stack); w.Write(time);
        w.Write(0); w.Write(payload.Length); w.Write(payload);
    });

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        write(writer);
        return stream.ToArray();
    }
}
