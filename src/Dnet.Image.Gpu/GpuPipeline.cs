using System.Runtime.InteropServices;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;

namespace Dnet.Image.Gpu;

/// <summary>Device selection for an RGBA8 compute pipeline.</summary>
public enum GpuBackend
{
    /// <summary>Try WebGPU, then replay on the CPU if unavailable.</summary>
    Auto,
    /// <summary>Require WebGPU. A device or shader error fails the call.</summary>
    WebGpu,
    /// <summary>Run in managed code without requesting a GPU device.</summary>
    Cpu
}

/// <summary>Independent output pixels, the backend used and the reason for any automatic fallback.</summary>
public sealed record GpuResult(RgbaImage Image, GpuBackend Backend, string? FallbackReason);


/// <summary>Sampling used for resizing straight-alpha RGBA8 images.</summary>
public enum GpuSampling
{
    /// <summary>Closest pixel centre.</summary>
    Nearest,
    /// <summary>Bilinear interpolation with eight fractional bits per axis.</summary>
    Bilinear
}

/// <summary>Ordered RGBA8 filters, geometry and compositing. One image upload and readback per run.</summary>
public sealed class GpuPipeline
{
    internal sealed record Pass(int Op, int A = 0, int B = 0, int C = 0, int D = 0, int E = 0,
        byte[]? Data = null, string? Shader = null, Func<Rgba, int, int, Rgba>? Cpu = null, ImageScene? Scene = null)
    {
        internal (int, int) Size(int w, int h) => Op switch
        {
            7 or 8 or 16 => (A, B), 11 when (A & 1) != 0 => (h, w), _ => (w, h)
        };
    }

    private readonly List<Pass> steps = [];

    /// <summary>Invert each RGB channel.</summary>
    public GpuPipeline Invert() => Add(new(1));

    /// <summary>Replace RGB with the integer mean of the three channels.</summary>
    public GpuPipeline Grayscale() => Add(new(2));

    /// <summary>Add a signed offset from -255 to 255 to each channel with saturation.</summary>
    public GpuPipeline Brightness(int offset) => offset is >= -255 and <= 255
        ? Add(new(3, offset)) : throw new ArgumentOutOfRangeException(nameof(offset));

    /// <summary>Set RGB to white if the integer mean reaches the cutoff, otherwise black.</summary>
    public GpuPipeline Threshold(byte cutoff) => Add(new(4, cutoff));

    /// <summary>Blur with a 3×3 binomial kernel and replicated edges.</summary>
    public GpuPipeline Blur3x3() => Add(new(5));

    /// <summary>Sharpen with five times the centre minus its four axial neighbours.</summary>
    public GpuPipeline Sharpen() => Add(new(6));

    /// <summary>Resize all four channels using pixel-centre coordinates.</summary>
    public GpuPipeline Resize(int width, int height, GpuSampling sampling = GpuSampling.Bilinear)
    {
        CheckSize(width, height);
        if (sampling is not (GpuSampling.Nearest or GpuSampling.Bilinear)) throw new ArgumentOutOfRangeException(nameof(sampling));
        return Add(new(sampling == GpuSampling.Nearest ? 7 : 8, width, height));
    }

    /// <summary>Apply a source-to-destination affine transform with nearest-neighbour sampling and transparent borders.</summary>
    public GpuPipeline Affine(SceneTransform transform, int width, int height)
    {
        CheckSize(width, height);
        var m = transform.Inverse();
        // Quantize the inverse once for identical CPU and WGSL pixel-centre decisions.
        static int Fixed(double n) => checked((int)Math.Round(n * 16384));
        int[] values = [Fixed(m.A), Fixed(m.B), Fixed(m.C), Fixed(m.D),
            Fixed(m.E + (m.A + m.C) * .5), Fixed(m.F + (m.B + m.D) * .5)];
        for (int i = 0; i < 2; i++)
            if (Math.Abs((long)values[i]) * (width - 1) + Math.Abs((long)values[i+2]) * (height - 1)
                + Math.Abs((long)values[i+4]) > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(transform));
        return Add(new(16, width, height, Data: MemoryMarshal.AsBytes(values.AsSpan()).ToArray()));
    }

    /// <summary>Mirror horizontally.</summary>
    public GpuPipeline FlipHorizontal() => Add(new(9));

    /// <summary>Mirror vertically.</summary>
    public GpuPipeline FlipVertical() => Add(new(10));

    /// <summary>Rotate clockwise by a signed number of quarter turns.</summary>
    public GpuPipeline Rotate90(int turns = 1) => Add(new(11, turns & 3));

    /// <summary>Apply a row-major odd square RGB kernel up to 15×15 with replicated edges, integer division and bias.</summary>
    public GpuPipeline Convolution(ReadOnlySpan<int> weights, int divisor = 1, int bias = 0)
    {
        int side = (int)Math.Sqrt(weights.Length);
        if (side > 15 || (side & 1) == 0 || side * side != weights.Length) throw new ArgumentException("Expected an odd square kernel.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(divisor);
        if (bias is < -255 or > 255) throw new ArgumentOutOfRangeException(nameof(bias));
        long sum = 0;
        foreach (int value in weights) sum += Math.Abs((long)value);
        if (sum > (int.MaxValue - 255) / 255) throw new ArgumentOutOfRangeException(nameof(weights));
        return Add(new(12, side, divisor, bias, Data: MemoryMarshal.AsBytes(weights).ToArray()));
    }

    /// <summary>Snapshot and composite an RGBA8 layer with source-over blending, clipping to the destination.</summary>
    public GpuPipeline Composite(RgbaImage layer, int x = 0, int y = 0, byte opacity = 255)
    {
        ArgumentNullException.ThrowIfNull(layer);
        CheckSize(layer.Width, layer.Height);
        return Add(new(13, Math.Clamp(x, -32768, 32768), Math.Clamp(y, -32768, 32768),
            layer.Width, layer.Height, opacity, layer.Pixels.ToArray()));
    }

    /// <summary>Draw a recorded scene at its original logical coordinates over the current surface.</summary>
    public GpuPipeline DrawScene(ImageScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return Add(new(14, Scene: scene));
    }

    /// <summary>Add a trusted WGSL function body receiving colour (vec4u), x and y (i32), returning a vec4u in 0..255. Supply a CPU equivalent for fallback.</summary>
    public GpuPipeline Shader(string body, Func<Rgba, int, int, Rgba>? cpu = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        if (body.Length > 16384) throw new ArgumentException("Shader is too long.", nameof(body));
        return Add(new(15, Shader: body, Cpu: cpu));
    }

    private GpuPipeline Add(Pass step)
    {
        if (steps.Count >= 64) throw new InvalidOperationException("At most 64 passes per pipeline.");
        steps.Add(step);
        return this;
    }

    internal static void CheckSize(int w, int h)
    {
        if (w is <= 0 or > 32768 || h is <= 0 or > 32768 || (long)w * h > int.MaxValue / 4)
            throw new ArgumentOutOfRangeException(nameof(w), "Dimensions exceed the processing limits.");
    }

    internal Pass[] Snapshot()
    {
        if (steps.Count == 0) throw new InvalidOperationException("Add at least one filter.");
        return steps.ToArray();
    }

    /// <summary>Snapshot source and passes before dispatch. Auto replays the original on CPU if WebGPU fails.</summary>
    public async Task<GpuResult> RunAsync(RgbaImage source, GpuBackend backend = GpuBackend.Auto)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (backend is not (GpuBackend.Auto or GpuBackend.WebGpu or GpuBackend.Cpu))
            throw new ArgumentOutOfRangeException(nameof(backend));
        int w = source.Width, h = source.Height;
        CheckSize(w, h);
        var passes = Snapshot();
        var pixels = source.Pixels.ToArray();
        string? reason = null;
        if (backend != GpuBackend.Cpu)
        {
            try
            {
                using var surface = await GpuSurface.Create(pixels, w, h);
                await surface.Execute(passes);
                return new(await surface.ReadAsync(), GpuBackend.WebGpu, null);
            }
            catch (InvalidOperationException failure) when (backend == GpuBackend.Auto)
            {
                reason = failure.Message;
            }
        }
        byte[]? scratch = null;
        foreach (var pass in passes)
        {
            var (width, height) = pass.Size(w, h);
            if (pass.Op <= 4) Apply(pixels, pass.Op, pass.A);
            else if (pass.Scene is { } scene)
            {
                var canvas = new DrawingCanvas(RgbaImage.TakeOwnership(pixels, w, h));
                scene.Replay(canvas);
                pixels = canvas.Snapshot().Pixels.ToArray();
            }
            else
            {
                int size = width * height * 4;
                if (scratch == null || scratch.Length != size) scratch = new byte[size];
                if (pass.Op is 5 or 6) Convolve(pixels, scratch, w, h, pass.Op == 5);
                else Transform(pixels, scratch, w, h, width, height, pass);
                (pixels, scratch) = (scratch, pixels);
            }
            (w, h) = (width, height);
        }
        return new(RgbaImage.TakeOwnership(pixels, w, h), GpuBackend.Cpu, reason);
    }

    private static (int Pixel, int Fraction) Axis(int index, int size, int output)
    {
        int n = (index * 2 + 1) * size - output;
        return n <= 0 ? (0, 0) : (n / (2 * output), n % (2 * output) * 128 / output);
    }

    private static void Transform(byte[] input, byte[] output, int w, int h, int width, int height, Pass p)
    {
        if (p.Op == 15 && p.Cpu == null) throw new NotSupportedException("The shader requires WebGPU or a managed equivalent.");
        var kernel = MemoryMarshal.Cast<byte, int>(p.Data.AsSpan());
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = (y * width + x) * 4;
            if (p.Op == 8)
            {
                var (sx, fx) = Axis(x, w, width);
                var (sy, fy) = Axis(y, h, height);
                int a = (sy * w + sx) * 4, b = sx + 1 < w ? a + 4 : a, dy = sy + 1 < h ? 4*w : 0;
                for (int c = 0; c < 4; c++, a++, b++)
                    output[i+c] = (byte)(((input[a]*(256-fx) + input[b]*fx)*(256-fy)
                        + (input[a+dy]*(256-fx) + input[b+dy]*fx)*fy + 32768) >> 16);
            }
            else if (p.Op == 12)
            {
                int r = p.A / 2;
                for (int c = 0; c < 3; c++)
                {
                    int value = 0, k = 0;
                    for (int v = -r; v <= r; v++)
                    for (int u = -r; u <= r; u++)
                        value += input[(Math.Clamp(y+v, 0, h-1)*w + Math.Clamp(x+u, 0, w-1))*4+c] * kernel[k++];
                    output[i+c] = (byte)Math.Clamp(value / p.B + p.C, 0, 255);
                }
                output[i+3] = input[i+3];
            }
            else if (p.Op == 13)
            {
                int u = x - p.A, v = y - p.B;
                input.AsSpan(i, 4).CopyTo(output.AsSpan(i));
                if ((uint)u >= p.C || (uint)v >= p.D) continue;
                int j = (v*p.C + u) * 4;
                int alpha = (p.Data![j+3] * p.E + 127) / 255;
                if (alpha == 0) continue;
                int src = alpha * 255, dst = input[i+3] * (255-alpha), sum = src + dst;
                for (int c = 0; c < 3; c++)
                    output[i+c] = (byte)((p.Data[j+c]*src + input[i+c]*dst + sum/2) / sum);
                output[i+3] = (byte)((sum + 127) / 255);
            }
            else if (p.Op == 16)
            {
                int u = (x*kernel[0] + y*kernel[2] + kernel[4]) >> 14;
                int v = (x*kernel[1] + y*kernel[3] + kernel[5]) >> 14;
                if ((uint)u < w && (uint)v < h) input.AsSpan((v*w+u)*4, 4).CopyTo(output.AsSpan(i));
                else output.AsSpan(i, 4).Clear();
            }
            else if (p.Op == 15)
            {
                var c = p.Cpu!(new(input[i], input[i+1], input[i+2], input[i+3]), x, y);
                (output[i], output[i+1], output[i+2], output[i+3]) = (c.Red, c.Green, c.Blue, c.Alpha);
            }
            else
            {
                var (u, v) = p.Op switch
                {
                    7 => ((x*2+1)*w/(2*width), (y*2+1)*h/(2*height)),
                    9 => (w-1-x, y), 10 => (x, h-1-y),
                    _ => p.A switch { 1 => (y, h-1-x), 2 => (w-1-x, h-1-y), 3 => (w-1-y, x), _ => (x, y) }
                };
                input.AsSpan((v*w+u)*4, 4).CopyTo(output.AsSpan(i));
            }
        }
    }

    private static void Apply(byte[] pixels, int op, int amount)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (op is 2 or 4)
            {
                int mean = (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = (byte)(op == 2 ? mean : mean >= amount ? 255 : 0);
            }
            else
                for (int c = i; c < i + 3; c++)
                    pixels[c] = (byte)(op == 1 ? 255 - pixels[c] : Math.Clamp(pixels[c] + amount, 0, 255));
        }
    }

    private static void Convolve(byte[] input, byte[] output, int width, int height, bool blur)
    {
        int stride = width * 4;
        for (int y = 0; y < height; y++)
        {
            int up = y == 0 ? 0 : -stride, down = y == height - 1 ? 0 : stride;
            for (int x = 0; x < width; x++)
            {
                int left = x == 0 ? 0 : -4, right = x == width - 1 ? 0 : 4;
                int i = y * stride + x * 4;
                output[i + 3] = input[i + 3];
                for (int j = i; j < i + 3; j++)
                {
                    int axial = input[j + left] + input[j + right] + input[j + up] + input[j + down];
                    output[j] = blur
                        ? (byte)((input[j + up + left] + input[j + up + right] + input[j + down + left]
                            + input[j + down + right] + 2 * axial + 4 * input[j] + 8) / 16)
                        : (byte)Math.Clamp(5 * input[j] - axial, 0, 255);
                }
            }
        }
    }

}
