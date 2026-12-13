// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.ExceptionServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class Av1TileWorkers
{
    private static readonly AsyncLocal<bool> TestReverseOrderValue = new();
    private static readonly AsyncLocal<Action<int>?> TestTileStartingValue = new();

    internal static bool TestReverseOrder
    {
        get => TestReverseOrderValue.Value;
        set => TestReverseOrderValue.Value = value;
    }

    internal static Action<int>? TestTileStarting
    {
        get => TestTileStartingValue.Value;
        set => TestTileStartingValue.Value = value;
    }

    public static int GetWorkerCount(int maxDegreeOfParallelism, int tileCount, long pixelCount)
    {
        if (maxDegreeOfParallelism <= 1 || tileCount < 2)
            return 1;

        if (!Av1PostFilter.TestIgnoreMinimumSize && pixelCount < RowBands.MinPixelsForParallelism)
            return 1;

        return Math.Min(maxDegreeOfParallelism, tileCount);
    }

    public static void Run(int workers, int tileCount, Action<int, int> body)
    {
        if (TestTileStarting is { } tileStarting)
        {
            var testedBody = body;
            body = (worker, tile) =>
            {
                tileStarting(tile);
                testedBody(worker, tile);
            };
        }

        var failures = new Exception?[tileCount];
        var firstFailure = tileCount;
        var next = -1;
        if (TestReverseOrder)
        {
            for (var tile = tileCount - 1; tile >= 0; tile--)
            {
                try
                {
                    body(tile % workers, tile);
                }
                catch (Exception ex)
                {
                    failures[tile] = ex;
                }
            }

            ThrowFirstFailure(failures);
            return;
        }

        RowBands.RunParallel(workers, worker =>
        {
            while (true)
            {
                var tile = Interlocked.Increment(ref next);
                if (tile >= tileCount || tile > Volatile.Read(ref firstFailure))
                    return;

                try
                {
                    body(worker, tile);
                }
                catch (Exception ex)
                {
                    failures[tile] = ex;
                    int current;
                    while (tile < (current = Volatile.Read(ref firstFailure)) && Interlocked.CompareExchange(ref firstFailure, tile, current) != current)
                    {
                    }
                }
            }
        });

        ThrowFirstFailure(failures);
    }

    private static void ThrowFirstFailure(Exception?[] failures)
    {
        var failure = Array.Find(failures, e => e is OperationCanceledException) ?? Array.Find(failures, e => e is not null);
        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
    }
}
