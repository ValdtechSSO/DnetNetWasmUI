// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal static class WebPSharpYuv
{
    public const int Passes = 4;

    private const float LumaScale = WebPYuvConverter.LumaScale / 65536f;
    private const float RedFromCr = WebPYuvConverter.RedFromCr / 65536f;
    private const float GreenFromCb = WebPYuvConverter.GreenFromCb / 65536f;
    private const float GreenFromCr = WebPYuvConverter.GreenFromCr / 65536f;
    private const float BlueFromCb = WebPYuvConverter.BlueFromCb / 65536f;

    // The forward BT.601 limited-range matrix of the encoder (Vp8EncoderKernels.ConvertLumaRow, Vp8Encoder.ConvertChroma)
    private const float LumaFromRed = 16829 / 65536f;
    private const float LumaFromGreen = 33039 / 65536f;
    private const float LumaFromBlue = 6416 / 65536f;
    private const float CbFromRed = -9714 / 65536f;
    private const float CbFromGreen = -19070 / 65536f;
    private const float CbFromBlue = 28784 / 65536f;
    private const float CrFromRed = 28784 / 65536f;
    private const float CrFromGreen = -24103 / 65536f;
    private const float CrFromBlue = -4681 / 65536f;

    public static void Refine(AllocationScope scope, ReadOnlySpan<byte> rgba, int width, int height, Span<byte> luma, int lumaStride, Span<byte> cb, Span<byte> cr, int chromaStride, CancellationToken cancellationToken)
    {
        var chromaWidth = (width + 1) >> 1;
        var chromaHeight = (height + 1) >> 1;
        var pixels = (long)width * height;
        var samples = (long)chromaWidth * chromaHeight;
        var floats = pixels + (5 * samples);
        if (floats * sizeof(float) > CheckedSizes.MaxBufferLength)
            throw CheckedSizes.CreateOverflowException(scope.Limits);

        using var buffer = scope.Rent((int)(floats * sizeof(float)), AllocationKind.Temporary, clear: false);
        var all = MemoryMarshal.Cast<byte, float>(buffer.RawBuffer.AsSpan(0, (int)(floats * sizeof(float))));
        var y = all[..(int)pixels];
        var u = all.Slice((int)pixels, (int)samples);
        var v = all.Slice((int)(pixels + samples), (int)samples);
        var sumU = all.Slice((int)(pixels + (2 * samples)), (int)samples);
        var sumV = all.Slice((int)(pixels + (3 * samples)), (int)samples);
        var weights = all.Slice((int)(pixels + (4 * samples)), (int)samples);

        for (var row = 0; row < height; row++)
        {
            for (var x = 0; x < width; x++)
            {
                y[(row * width) + x] = luma[(row * lumaStride) + x];
            }
        }

        for (var row = 0; row < chromaHeight; row++)
        {
            for (var x = 0; x < chromaWidth; x++)
            {
                u[(row * chromaWidth) + x] = cb[(row * chromaStride) + x];
                v[(row * chromaWidth) + x] = cr[(row * chromaStride) + x];
            }
        }

        var context = new Planes(rgba, width, height, chromaWidth, chromaHeight, y, u, v);
        for (var pass = 0; pass < Passes; pass++)
        {
            CorrectChroma(context, sumU, sumV, weights, cancellationToken);
            CorrectLuma(context, cancellationToken);
        }

        for (var row = 0; row < height; row++)
        {
            for (var x = 0; x < width; x++)
            {
                if (rgba[(((row * width) + x) * 4) + 3] != 0)
                {
                    luma[(row * lumaStride) + x] = Round(y[(row * width) + x]);
                }
            }
        }

        for (var row = 0; row < chromaHeight; row++)
        {
            for (var x = 0; x < chromaWidth; x++)
            {
                cb[(row * chromaStride) + x] = Round(u[(row * chromaWidth) + x]);
                cr[(row * chromaStride) + x] = Round(v[(row * chromaWidth) + x]);
            }
        }
    }

    private static void CorrectChroma(Planes planes, Span<float> sumU, Span<float> sumV, Span<float> weights, CancellationToken cancellationToken)
    {
        sumU.Clear();
        sumV.Clear();
        weights.Clear();
        for (var row = 0; row < planes.Height; row++)
        {
            if ((row & 63) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var nearRow = row >> 1;
            var farRow = (row & 1) == 0 ? Math.Max(nearRow - 1, 0) : Math.Min(nearRow + 1, planes.ChromaHeight - 1);
            for (var x = 0; x < planes.Width; x++)
            {
                int alpha = planes.Rgba[(((row * planes.Width) + x) * 4) + 3];
                if (alpha == 0)
                    continue;

                var (er, eg, eb) = planes.GetError(row, x, nearRow, farRow);
                var du = (CbFromRed * er) + (CbFromGreen * eg) + (CbFromBlue * eb);
                var dv = (CrFromRed * er) + (CrFromGreen * eg) + (CrFromBlue * eb);
                var nearColumn = x >> 1;
                var farColumn = (x & 1) == 0 ? Math.Max(nearColumn - 1, 0) : Math.Min(nearColumn + 1, planes.ChromaWidth - 1);
                Accumulate(sumU, sumV, weights, (nearRow * planes.ChromaWidth) + nearColumn, 9 * alpha, du, dv);
                Accumulate(sumU, sumV, weights, (nearRow * planes.ChromaWidth) + farColumn, 3 * alpha, du, dv);
                Accumulate(sumU, sumV, weights, (farRow * planes.ChromaWidth) + nearColumn, 3 * alpha, du, dv);
                Accumulate(sumU, sumV, weights, (farRow * planes.ChromaWidth) + farColumn, alpha, du, dv);
            }
        }

        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0 && HasVisiblePixel(planes, i))
            {
                planes.U[i] = Math.Clamp(planes.U[i] + (sumU[i] / weights[i]), 0, 255);
                planes.V[i] = Math.Clamp(planes.V[i] + (sumV[i] / weights[i]), 0, 255);
            }
        }
    }

    private static bool HasVisiblePixel(Planes planes, int index)
    {
        var cx = index % planes.ChromaWidth;
        var cy = index / planes.ChromaWidth;
        for (var y = 2 * cy; y < Math.Min((2 * cy) + 2, planes.Height); y++)
        {
            for (var x = 2 * cx; x < Math.Min((2 * cx) + 2, planes.Width); x++)
            {
                if (planes.Rgba[(((y * planes.Width) + x) * 4) + 3] != 0)
                    return true;
            }
        }

        return false;
    }

    private static void Accumulate(Span<float> sumU, Span<float> sumV, Span<float> weights, int index, float weight, float du, float dv)
    {
        sumU[index] += weight * du;
        sumV[index] += weight * dv;
        weights[index] += weight;
    }

    private static void CorrectLuma(Planes planes, CancellationToken cancellationToken)
    {
        for (var row = 0; row < planes.Height; row++)
        {
            if ((row & 63) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var nearRow = row >> 1;
            var farRow = (row & 1) == 0 ? Math.Max(nearRow - 1, 0) : Math.Min(nearRow + 1, planes.ChromaHeight - 1);
            for (var x = 0; x < planes.Width; x++)
            {
                if (planes.Rgba[(((row * planes.Width) + x) * 4) + 3] == 0)
                    continue;

                var (er, eg, eb) = planes.GetError(row, x, nearRow, farRow);
                var index = (row * planes.Width) + x;
                planes.Y[index] = Math.Clamp(planes.Y[index] + (LumaFromRed * er) + (LumaFromGreen * eg) + (LumaFromBlue * eb), 0, 255);
            }
        }
    }

    private static byte Round(float value) => (byte)Math.Clamp((int)MathF.Floor(value + 0.5f), 0, 255);

    private readonly ref struct Planes(ReadOnlySpan<byte> rgba, int width, int height, int chromaWidth, int chromaHeight, Span<float> y, Span<float> u, Span<float> v)
    {
        public ReadOnlySpan<byte> Rgba { get; } = rgba;

        public int Width { get; } = width;

        public int Height { get; } = height;

        public int ChromaWidth { get; } = chromaWidth;

        public int ChromaHeight { get; } = chromaHeight;

        public Span<float> Y { get; } = y;

        public Span<float> U { get; } = u;

        public Span<float> V { get; } = v;

        public (float Red, float Green, float Blue) GetError(int row, int x, int nearRow, int farRow)
        {
            var nearColumn = x >> 1;
            var farColumn = (x & 1) == 0 ? Math.Max(nearColumn - 1, 0) : Math.Min(nearColumn + 1, ChromaWidth - 1);
            var near = nearRow * ChromaWidth;
            var far = farRow * ChromaWidth;
            var cb = ((9 * U[near + nearColumn]) + (3 * U[near + farColumn]) + (3 * U[far + nearColumn]) + U[far + farColumn]) / 16;
            var cr = ((9 * V[near + nearColumn]) + (3 * V[near + farColumn]) + (3 * V[far + nearColumn]) + V[far + farColumn]) / 16;
            var c = LumaScale * (Y[(row * Width) + x] - 16);
            var red = Math.Clamp(c + (RedFromCr * (cr - 128)), 0, 255);
            var green = Math.Clamp(c - (GreenFromCb * (cb - 128)) - (GreenFromCr * (cr - 128)), 0, 255);
            var blue = Math.Clamp(c + (BlueFromCb * (cb - 128)), 0, 255);
            var pixel = Rgba.Slice(((row * Width) + x) * 4, 3);
            return (pixel[0] - red, pixel[1] - green, pixel[2] - blue);
        }
    }
}
