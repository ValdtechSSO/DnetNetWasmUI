// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcSubstreamJob : IDisposable
{
    private const int SlotLength = HevcContextLayout.Count + 4;

    private readonly object _gate = new();
    private readonly int[] _progress;
    private readonly Av1PooledArray<byte> _slots;
    private int _next;
    private int _stopAfter = int.MaxValue;
    private int _waiters;

    public HevcSubstreamJob(AllocationScope scope, int count)
    {
        Count = count;
        First = new int[count];
        End = new int[count];
        Start = new int[count];
        DependsOnPrevious = new bool[count];
        Outcomes = new HevcSubstreamOutcome[count];
        Errors = new Exception?[count];
        EndPositions = new int[count];
        EndQpY = new int[count];
        EndCtbAddrInTs = new int[count];
        Tools = new HevcTools[count];
        HasStoredWppContexts = new bool[count];
        _progress = new int[count];

        // For each substream, the context variables stored for the next row (clause 9.3.2.4), then those at its end
        _slots = Av1PooledArray<byte>.Rent(scope, 2L * count * SlotLength);
    }

    public int Count { get; }

    public int[] First { get; }

    public int[] End { get; }

    public int[] Start { get; }

    public bool[] DependsOnPrevious { get; }

    public HevcSubstreamOutcome[] Outcomes { get; }

    public Exception?[] Errors { get; }

    public int[] EndPositions { get; }

    public int[] EndCtbAddrInTs { get; }

    public int[] EndQpY { get; }

    public HevcTools[] Tools { get; }

    public bool[] HasStoredWppContexts { get; }

    public Span<byte> GetWppSlot(int substream) => _slots.Span.Slice(2 * substream * SlotLength, SlotLength);

    public Span<byte> GetEndSlot(int substream) => _slots.Span.Slice(((2 * substream) + 1) * SlotLength, SlotLength);

    public int TakeNext()
    {
        var substream = Interlocked.Increment(ref _next) - 1;
        return substream < Count && !IsAbandoned(substream) ? substream : -1;
    }

    public bool IsAbandoned(int substream) => substream > Volatile.Read(ref _stopAfter);

    public void StopAfter(int substream)
    {
        var current = Volatile.Read(ref _stopAfter);
        while (substream < current)
        {
            var previous = Interlocked.CompareExchange(ref _stopAfter, substream, current);
            if (previous == current)
                return;

            current = previous;
        }
    }

    public void Publish(int substream, int nextCtbAddrInTs)
    {
        Interlocked.Exchange(ref _progress[substream], nextCtbAddrInTs);
        if (Volatile.Read(ref _waiters) > 0)
        {
            lock (_gate)
            {
                Monitor.PulseAll(_gate);
            }
        }
    }

    public void WaitFor(int substream, int ctbAddrInTs)
    {
        if (Volatile.Read(ref _progress[substream]) > ctbAddrInTs)
            return;

        var spinner = default(SpinWait);
        for (var i = 0; i < 16; i++)
        {
            spinner.SpinOnce(sleep1Threshold: -1);
            if (Volatile.Read(ref _progress[substream]) > ctbAddrInTs)
                return;
        }

        lock (_gate)
        {
            // The count is incremented before the progress is read again, and the progress is written before the count is
            // read: one of the two threads sees what the other one wrote
            Interlocked.Increment(ref _waiters);
            try
            {
                while (Volatile.Read(ref _progress[substream]) <= ctbAddrInTs)
                {
                    Monitor.Wait(_gate);
                }
            }
            finally
            {
                Interlocked.Decrement(ref _waiters);
            }
        }
    }

    public void ResetProgress()
    {
        for (var i = 0; i < Count; i++)
        {
            _progress[i] = First[i];
        }
    }

    public void Dispose() => _slots.Dispose();
}
