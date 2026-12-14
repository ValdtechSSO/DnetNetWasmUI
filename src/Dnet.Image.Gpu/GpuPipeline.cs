using System.Runtime.InteropServices.JavaScript;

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

/// <summary>Ordered, alpha-preserving RGBA8 filters for NetWasm. One GPU upload and readback per run.</summary>
public sealed class GpuPipeline
{
    // The low byte selects a kernel. The signed high bits carry its argument.
    private readonly List<int> steps = [];

    /// <summary>Invert each RGB channel.</summary>
    public GpuPipeline Invert() => Add(1);

    /// <summary>Replace RGB with the integer mean of the three channels.</summary>
    public GpuPipeline Grayscale() => Add(2);

    /// <summary>Add a signed offset from -255 to 255 to each channel with saturation.</summary>
    public GpuPipeline Brightness(int offset) => offset is >= -255 and <= 255
        ? Add(3 | (offset << 8)) : throw new ArgumentOutOfRangeException(nameof(offset));

    /// <summary>Set RGB to white if the integer mean reaches the cutoff, otherwise black.</summary>
    public GpuPipeline Threshold(byte cutoff) => Add(4 | (cutoff << 8));

    /// <summary>Blur with a 3×3 binomial kernel and replicated edges.</summary>
    public GpuPipeline Blur3x3() => Add(5);

    /// <summary>Sharpen with five times the centre minus its four axial neighbours.</summary>
    public GpuPipeline Sharpen() => Add(6);

    private GpuPipeline Add(int step)
    {
        if (steps.Count >= 64) throw new InvalidOperationException("At most 64 passes per pipeline.");
        steps.Add(step);
        return this;
    }

    /// <summary>Snapshot the source and passes before dispatch. The source remains unchanged.</summary>
    public async Task<GpuResult> RunAsync(RgbaImage source, GpuBackend backend = GpuBackend.Auto)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (backend is not (GpuBackend.Auto or GpuBackend.WebGpu or GpuBackend.Cpu))
            throw new ArgumentOutOfRangeException(nameof(backend));
        if (steps.Count == 0) throw new InvalidOperationException("Add at least one filter.");
        int w = source.Width, h = source.Height;
        var pixels = source.Pixels.ToArray();
        var passes = steps.ToArray();
        string? reason = null;
        if (backend != GpuBackend.Cpu)
        {
            using var result = await Process(pixels, w, h, passes);
            reason = Reason(result);
            if (reason.Length == 0)
                return new(RgbaImage.TakeOwnership(ReadPixels(result), w, h), GpuBackend.WebGpu, null);
            if (backend == GpuBackend.WebGpu) throw new InvalidOperationException(reason);
        }

        byte[]? scratch = null;
        foreach (int pass in passes)
        {
            if ((pass & 255) >= 5)
            {
                scratch ??= new byte[pixels.Length];
                Convolve(pixels, scratch, w, h, pass == 5);
                (pixels, scratch) = (scratch, pixels);
            }
            else Apply(pixels, pass & 255, pass >> 8);
        }
        return new(RgbaImage.TakeOwnership(pixels, w, h), GpuBackend.Cpu, reason);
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

    [JSImport("process", "dnet.image.gpu")]
    private static extern Task<JSObject> Process(byte[] pixels, int width, int height, int[] steps);

    [JSImport("reason", "dnet.image.gpu")]
    private static extern string Reason(JSObject result);

    [JSImport("pixels", "dnet.image.gpu")]
    private static extern byte[] ReadPixels(JSObject result);
}
