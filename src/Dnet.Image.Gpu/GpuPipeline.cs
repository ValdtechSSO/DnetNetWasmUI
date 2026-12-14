using System.Runtime.InteropServices;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;

#if DNET_NATIVE_GPU
namespace Dnet.Image.Gpu.Native;
#else
namespace Dnet.Image.Gpu;
#endif

/// <summary>Independent output pixels, the backend used and the reason for any automatic fallback.</summary>
public sealed record GpuResult(RgbaImage Image, GpuBackend Backend, string? FallbackReason);


/// <summary>Sampling used for resizing straight-alpha RGBA8 images.</summary>
public enum GpuSampling
{
    /// <summary>Closest pixel centre.</summary>
    Nearest,
    /// <summary>Bilinear interpolation with eight fractional bits per axis.</summary>
    Bilinear,
    /// <summary>Four-tap Catmull-Rom interpolation per axis with replicated borders.</summary>
    Bicubic
}

/// <summary>Colour blend function applied before source-over alpha compositing.</summary>
public enum GpuBlendMode
{
    /// <summary>Unmodified source colour.</summary>
    Normal,
    /// <summary>Multiply normalized channels.</summary>
    Multiply,
    /// <summary>Multiply inverted channels and invert the result.</summary>
    Screen,
    /// <summary>Keep the darker channel.</summary>
    Darken,
    /// <summary>Keep the lighter channel.</summary>
    Lighten,
    /// <summary>Absolute channel difference.</summary>
    Difference,
    /// <summary>Multiply or screen according to the backdrop.</summary>
    Overlay
}

/// <summary>Ordered RGBA8 filters, geometry and compositing. One image upload and readback per run.</summary>
public sealed partial class GpuPipeline
{
    internal sealed record Pass(int Op, int A = 0, int B = 0, int C = 0, int D = 0, int E = 0,
        byte[]? Data = null, string? Shader = null, Func<Rgba, int, int, Rgba>? Cpu = null, ImageScene? Scene = null)
    {
        internal (int, int) Size(int w, int h) => Op switch
        {
            7 or 8 or 16 or 17 => (A, B), 11 when (A & 1) != 0 => (h, w), _ => (w, h)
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
        int op = sampling switch
        {
            GpuSampling.Nearest => 7, GpuSampling.Bilinear => 8, GpuSampling.Bicubic => 17,
            _ => throw new ArgumentOutOfRangeException(nameof(sampling))
        };
        return Add(new(op, width, height));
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

    /// <summary>Adjust contrast around 128. A value of 100 preserves the original channels.</summary>
    public GpuPipeline Contrast(int percent) => percent is >= 0 and <= 400
        ? Add(new(18, percent)) : throw new ArgumentOutOfRangeException(nameof(percent));

    /// <summary>Adjust saturation around integer luminance. Zero removes chroma and 100 is neutral.</summary>
    public GpuPipeline Saturation(int percent) => percent is >= 0 and <= 400
        ? Add(new(19, percent)) : throw new ArgumentOutOfRangeException(nameof(percent));

    /// <summary>Apply a sepia colour matrix at the supplied strength.</summary>
    public GpuPipeline Sepia(byte strength = 255) => Add(new(20, strength));

    /// <summary>Quantize RGB independently to between 2 and 256 levels.</summary>
    public GpuPipeline Posterize(int levels) => levels is >= 2 and <= 256
        ? Add(new(21, levels - 1)) : throw new ArgumentOutOfRangeException(nameof(levels));

    internal static int BlendOptions(byte opacity, GpuBlendMode mode) =>
        mode is >= GpuBlendMode.Normal and <= GpuBlendMode.Overlay ? opacity | ((int)mode << 8)
            : throw new ArgumentOutOfRangeException(nameof(mode));

    /// <summary>Snapshot and composite an RGBA8 layer with source-over blending, clipping to the destination.</summary>
    public GpuPipeline Composite(RgbaImage layer, int x = 0, int y = 0, byte opacity = 255) =>
        Composite(layer, GpuBlendMode.Normal, x, y, opacity);

    /// <summary>Composite a snapshot of a layer using a separable colour blend mode.</summary>
    public GpuPipeline Composite(RgbaImage layer, GpuBlendMode mode, int x = 0, int y = 0, byte opacity = 255)
    {
        ArgumentNullException.ThrowIfNull(layer);
        CheckSize(layer.Width, layer.Height);
        return Add(new(13, Math.Clamp(x, -32768, 32768), Math.Clamp(y, -32768, 32768),
            layer.Width, layer.Height, BlendOptions(opacity, mode), layer.Pixels.ToArray()));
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

    /// <summary>Map each RGB channel through 256 interleaved RGBA entries. Table alpha is ignored.</summary>
    public GpuPipeline Lookup(ReadOnlySpan<byte> rgba)
    {
        if (rgba.Length != 1024) throw new ArgumentException("Expected 256 RGBA entries.", nameof(rgba));
        return Add(new(22, Data: rgba.ToArray()));
    }

    /// <summary>Take each channel's minimum over a square neighbourhood, extending edge samples.</summary>
    public GpuPipeline Erode(int radius = 1) => Morphology(23, radius);

    /// <summary>Take each channel's maximum over a square neighbourhood, extending edge samples.</summary>
    public GpuPipeline Dilate(int radius = 1) => Morphology(24, radius);

    private GpuPipeline Morphology(int op, int radius) => radius is >= 1 and <= 8
        ? Add(new(op, radius)) : throw new ArgumentOutOfRangeException(nameof(radius));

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

    private static GpuResult Managed(byte[] pixels, int w, int h, Pass[] passes, string? reason)
    {
        byte[]? scratch = null;
        foreach (var pass in passes)
        {
            var (width, height) = pass.Size(w, h);
            if (pass.Op is <= 4 or >= 18 and <= 21) Apply(pixels, pass.Op, pass.A);
            else if (pass.Op == 22)
            {
                for (int i = 0; i < pixels.Length; i += 4)
                for (int channel = 0; channel < 3; channel++)
                    pixels[i+channel] = pass.Data![pixels[i+channel]*4+channel];
            }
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
                else if (pass.Op is 23 or 24)
                {
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int dest = (y*w+x)*4;
                        pixels.AsSpan(dest,4).CopyTo(scratch.AsSpan(dest));
                        for (int v = Math.Max(0,y-pass.A); v <= Math.Min(h-1,y+pass.A); v++)
                        for (int u = Math.Max(0,x-pass.A); u <= Math.Min(w-1,x+pass.A); u++)
                        for (int c = 0; c < 3; c++)
                        {
                            byte value = pixels[(v*w+u)*4+c];
                            scratch[dest+c] = pass.Op == 23 ? Math.Min(scratch[dest+c],value) : Math.Max(scratch[dest+c],value);
                        }
                    }
                }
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

    private static (int, int) CubicAxis(int index, int size, int output)
    {
        int n = (index * 2 + 1) * size - output;
        return n < 0 ? (-1, 256 + n * 128 / output) : Axis(index, size, output);
    }

    // Quantize Catmull-Rom weights to 1/1024, correcting the sum so flat colours stay exact.
    private static void CubicWeights(int f, Span<int> weights)
    {
        int g = 256 - f;
        weights[0] = -(f * g * g + 16384) / 32768;
        weights[2] = (f * (65536 + f * (1024 - 3 * f)) + 16384) / 32768;
        weights[3] = -(g * f * f + 16384) / 32768;
        weights[1] = 1024 - weights[0] - weights[2] - weights[3];
    }

    private static void Bicubic(byte[] input, byte[] output, int w, int h, int width, int height)
    {
        Span<int> wx = stackalloc int[4], wy = stackalloc int[4], total = stackalloc int[4];
        int dest = 0;
        for (int y = 0; y < height; y++)
        {
            var (sy, fy) = CubicAxis(y, h, height);
            CubicWeights(fy, wy);
            for (int x = 0; x < width; x++)
            {
                var (sx, fx) = CubicAxis(x, w, width);
                CubicWeights(fx, wx);
                total.Clear();
                for (int v = 0; v < 4; v++)
                for (int u = 0; u < 4; u++)
                {
                    int j = (Math.Clamp(sy + v - 1, 0, h - 1) * w + Math.Clamp(sx + u - 1, 0, w - 1)) * 4;
                    int weight = wy[v] * wx[u];
                    for (int c = 0; c < 4; c++) total[c] += input[j+c] * weight;
                }
                for (int c = 0; c < 4; c++) output[dest++] = (byte)Math.Clamp((total[c] + 524288) >> 20, 0, 255);
            }
        }
    }

    private static int Blend(int src, int dst, int alpha, int mode)
    {
        int mixed = mode switch
        {
            1 => (src * dst + 127) / 255,
            2 => 255 - ((255-src) * (255-dst) + 127) / 255,
            3 => Math.Min(src, dst), 4 => Math.Max(src, dst), 5 => Math.Abs(src - dst),
            6 => dst < 128 ? (2*src*dst+127)/255 : 255 - (2*(255-src)*(255-dst)+127)/255,
            _ => src
        };
        return (src * (255 - alpha) + mixed * alpha + 127) / 255;
    }

    private static void Transform(byte[] input, byte[] output, int w, int h, int width, int height, Pass p)
    {
        if (p.Op == 17) { Bicubic(input, output, w, h, width, height); return; }
        if (p.Op == 15 && p.Cpu == null) throw new NotSupportedException("The shader requires a GPU or a managed equivalent.");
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
                int alpha = (p.Data![j+3] * (p.E & 255) + 127) / 255;
                if (alpha == 0) continue;
                int src = alpha * 255, dst = input[i+3] * (255-alpha), sum = src + dst;
                for (int c = 0; c < 3; c++)
                    output[i+c] = (byte)((Blend(p.Data[j+c], input[i+c], input[i+3], p.E >> 8)*src + input[i+c]*dst + sum/2) / sum);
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
            if (op >= 18)
            {
                int r = pixels[i], g = pixels[i+1], b = pixels[i+2];
                int middle = op == 18 ? 128 : (77*r + 150*g + 29*b + 128) >> 8;
                for (int j = 0; j < 3; j++)
                {
                    int v = pixels[i+j];
                    int sepia = j switch
                    {
                        0 => 393*r + 769*g + 189*b,
                        1 => 349*r + 686*g + 168*b,
                        _ => 272*r + 534*g + 131*b
                    };
                    int result = op switch
                    {
                        20 => (v*(255-amount) + Math.Min(255, (sepia+500)/1000)*amount + 127)/255,
                        21 => (((v*amount+127)/255)*255 + amount/2)/amount,
                        _ => middle + (v-middle)*amount/100
                    };
                    pixels[i+j] = (byte)Math.Clamp(result, 0, 255);
                }
            }
            else if (op is 2 or 4)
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
