// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.ExceptionServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class HeifGridTiles
{
    // The limits of the trackers of the tiles that workers decode, which only record the hidden pixels: the input charges them
    // in the order of the tiles, so that a limit fails as in a sequential decoding
    private static readonly ImageResourceLimits HiddenPixelsRecording = new() { MaxTotalPixels = long.MaxValue };

    public static int GetWorkerCount(int maxDegreeOfParallelism, Size tileSize, int tileCount)
    {
        if (maxDegreeOfParallelism <= 1 || tileCount < 2 || (long)tileSize.Width * tileSize.Height * tileCount < RowBands.MinPixelsForParallelism)
            return 1;

        return Math.Min(maxDegreeOfParallelism, tileCount);
    }

    public static int GetWorkerCount(ImageCodecContext context, HeifCodedImage image)
        => GetWorkerCount(context, image, image.Tiles.Length);

    public static int GetWorkerCount(ImageCodecContext context, HeifCodedImage image, int tileCount)
        => image.IsGrid ? GetWorkerCount(context.Configuration.MaxDegreeOfParallelism, image.TileSize, tileCount) : 1;

    public static void Decode<TPrepared, TDecoded>(
        ImageCodecContext context,
        HeifCodedImage image,
        Func<int, TPrepared> prepare,
        Func<TPrepared, InputResourceTracker, TDecoded> decode,
        Action<TDecoded> release,
        Action<int, TDecoded> consume,
        Func<int, int, bool>? sharesBatch = null,
        int[]? selection = null)
    {
        var tileCount = selection?.Length ?? image.Tiles.Length;
        var workers = GetWorkerCount(context, image, tileCount);
        if (workers is 1)
        {
            for (var i = 0; i < tileCount; i++)
            {
                var index = selection?[i] ?? i;
                consume(index, decode(prepare(index), context.Tracker));
            }

            return;
        }

        var tiles = new TPrepared[workers];
        var decoded = new TDecoded[workers];
        var owned = new bool[workers];
        var trackers = new InputResourceTracker?[workers];
        var errors = new ExceptionDispatchInfo?[workers];
        var start = 0;
        while (start < tileCount)
        {
            // The batch ends at the first tile that cannot be prepared
            var count = 0;
            while (count < workers && start + count < tileCount && (sharesBatch is null || sharesBatch(selection?[start] ?? start, selection?[start + count] ?? (start + count))))
            {
                try
                {
                    tiles[count] = prepare(selection?[start + count] ?? (start + count));
                    count++;
                }
                catch (Exception ex)
                {
                    errors[count] = ExceptionDispatchInfo.Capture(ex);
                    count++;
                    break;
                }
            }

            try
            {
                RowBands.RunParallel(count, k =>
                {
                    if (errors[k] is not null)
                        return;

                    var tracker = new InputResourceTracker(HiddenPixelsRecording);
                    trackers[k] = tracker;
                    try
                    {
                        decoded[k] = decode(tiles[k], tracker);
                        owned[k] = true;
                    }
                    catch (Exception ex)
                    {
                        errors[k] = ExceptionDispatchInfo.Capture(ex);
                    }
                });

                for (var k = 0; k < count; k++)
                {
                    if (errors[k]?.SourceException is OperationCanceledException)
                        errors[k]!.Throw();
                }

                for (var k = 0; k < count; k++)
                {
                    if (trackers[k] is { TotalPixels: > 0 and var hiddenPixels })
                    {
                        context.Tracker.ChargeHiddenPixels(hiddenPixels);
                    }

                    errors[k]?.Throw();
                    owned[k] = false;
                    consume(selection?[start + k] ?? (start + k), decoded[k]);
                }
            }
            finally
            {
                for (var k = 0; k < count; k++)
                {
                    if (owned[k])
                        release(decoded[k]);

                    owned[k] = false;
                    decoded[k] = default!;
                    tiles[k] = default!;
                    trackers[k] = null;
                    errors[k] = null;
                }
            }

            start += count;
        }
    }
}
