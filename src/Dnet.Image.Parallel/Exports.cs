using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image.ColorManagement;
using Dnet.Image.ModernFormats;

namespace Dnet.Image.Parallel;

public static partial class Exports
{
    private static RgbTransform16? rgb;
    private static IccTransform? transform;

    [JSExport("profiles")]
    public static void Profiles(byte[] input, byte[] output)
    {
        if (input.Length >= 20 && input.AsSpan(16, 4).SequenceEqual("RGB "u8))
        {
            rgb = new RgbTransform16(IccProfile.Load(input), IccProfile.Load(output));
            transform = null;
            return;
        }
        var next = new IccTransform(input, output);
        if (next.InputChannels != 4 || next.OutputChannels != 3)
            throw new ArgumentException("Expected CMYK and RGB profiles.");
        transform = next;
        rgb = null;
    }

    private static ushort[] input = [], output = [], window = [];
    private static int[] sums = [];

    [JSImport("copy", "pixels")]
    private static extern void Copy([JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

    [JSImport("snapshot", "pixels")]
    private static extern void Snapshot([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> source);

    private static RgbaImage? band;
    private static RgbaImage? ramp;
    private static bool mapping;

    // Compose channel-independent operations on all 256 input values first.
    // Including alpha preserves both opacity writes and transparent RGB.
    private static RgbaImage BeginMap()
    {
        ramp ??= new RgbaImage(256, 1);
        if (!mapping)
        {
            for (int i = 0; i < ramp.Buffer.Length; i++) ramp.Buffer[i] = (byte)(i >> 2);
            mapping = true;
        }
        return ramp;
    }

    private static void FlushMap()
    {
        if (!mapping) return;
        var pixels = band!.Buffer;
        var lookup = ramp!.Buffer;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = lookup[pixels[i] * 4];
            pixels[i + 1] = lookup[pixels[i + 1] * 4 + 1];
            pixels[i + 2] = lookup[pixels[i + 2] * 4 + 2];
            pixels[i + 3] = lookup[pixels[i + 3] * 4 + 3];
        }
        mapping = false;
    }

    [JSExport("load8")]
    public static void Load8(int width, int height)
    {
        ImageDocument16.ValidateSize(width, height, 1);
        if (band == null || band.Width != width || band.Height != height)
            band = new RgbaImage(width, height);
        mapping = false;
        Copy(band.Buffer);
    }

    [JSExport("gamma8")]
    public static void Gamma8(double red, double green, double blue) =>
        ColourSpaces.GammaCorrection(BeginMap(), (float)red, (float)green, (float)blue);

    [JSExport("apply8")]
    public static void Apply8(string name, string mode, int radius, double amount, int rgb, int target)
    {
        var image = band ?? throw new InvalidOperationException("Load a band first.");
        static Rgb Colour(int value) => new((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        if (mode == "map" && name != "filter") image = BeginMap();
        else FlushMap();
        switch (name)
        {
            case "hsl": ColourSpaces.Hsl(image, mode, (float)amount); break;
            case "hsv": ColourSpaces.Hsv(image, mode, (float)amount); break;
            case "mix_with_colour": ColourSpaces.MixWithColour(image, Colour(rgb), (float)amount); break;
            case "adjust_brightness": Effects.AdjustBrightness(image, (short)radius); break;
            case "monochrome": Monochrome.Apply(image, (uint)radius, (uint)rgb, (uint)target); break;
            case "duotone": Effects.Duotone(image, Colour(rgb), Colour(target)); break;
            case "neue": Filters.Neue(image); break;
            case "lix": Filters.Lix(image); break;
            case "ryo": Filters.Ryo(image); break;
            case "filter": Filters.Filter(image, mode); break;
            case "lofi": Filters.Lofi(image); break;
            case "pastel_pink": Filters.PastelPink(image); break;
            case "golden": Filters.Golden(image); break;
            case "cali": Filters.Cali(image); break;
            case "dramatic": Filters.Dramatic(image); break;
            case "monochrome_tint": Filters.MonochromeTint(image, Colour(rgb)); break;
            case "duotone_violette": Filters.DuotoneViolette(image); break;
            case "duotone_horizon": Filters.DuotoneHorizon(image); break;
            case "duotone_tint": Filters.DuotoneTint(image, Colour(rgb)); break;
            case "duotone_lilac": Filters.DuotoneLilac(image); break;
            case "duotone_ochre": Filters.DuotoneOchre(image); break;
            case "firenze": Filters.Firenze(image); break;
            case "obsidian": Filters.Obsidian(image); break;
            case "invert": Channels.Invert(image); break;
            case "alter_channels": Channels.AlterChannels(image, (short)radius, (short)rgb, (short)target); break;
            case "adjust_contrast": Effects.AdjustContrast(image, (float)amount); break;
            case "tint": Effects.Tint(image, (uint)radius, (uint)rgb, (uint)target); break;
            case "solarize": Effects.Solarize(image); break;
            case "sepia": Monochrome.Sepia(image); break;
            case "grayscale": Monochrome.Grayscale(image); break;
            case "grayscale_human_corrected": Monochrome.GrayscaleHumanCorrected(image); break;
            case "desaturate": Monochrome.Desaturate(image); break;
            case "decompose_min": Monochrome.DecomposeMin(image); break;
            case "decompose_max": Monochrome.DecomposeMax(image); break;
            case "r_grayscale": Monochrome.RGrayscale(image); break;
            case "g_grayscale": Monochrome.GGrayscale(image); break;
            case "b_grayscale": Monochrome.BGrayscale(image); break;
            case "gaussian_blur": Convolution.GaussianBlur(image, radius); break;
            case "oil": Effects.Oil(image, radius, amount); break;
            case "hsluv": ColourSpaces.Hsluv(image, mode, (float)amount); break;
            case "lch": ColourSpaces.Lch(image, mode, (float)amount); break;
            case "selective_hue_rotate": Channels.SelectiveHueRotate(image, Colour(rgb), (float)amount); break;
            case "selective_lighten": Channels.SelectiveLighten(image, Colour(rgb), (float)amount); break;
            case "selective_saturate": Channels.SelectiveSaturate(image, Colour(rgb), (float)amount); break;
            case "selective_desaturate": Channels.SelectiveDesaturate(image, Colour(rgb), (float)amount); break;
            case "selective_color_convert": Channels.SelectiveColorConvert(image, Colour(rgb), Colour(target), (float)amount); break;
            case "selective_greyscale": Channels.SelectiveGreyscale(image, Colour(rgb)); break;
            default: throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    [JSExport("read8")]
    public static void Read8(int offset, int length)
    {
        FlushMap();
        Snapshot((band ?? throw new InvalidOperationException("Load a band first.")).Pixels.Slice(offset, length));
    }

    [JSExport("region8")]
    public static void Region8(int first, int rows, int left, int width)
    {
        var image = band ?? throw new InvalidOperationException("Load a band first.");
        if (first < 0 || rows < 1 || first > image.Height - rows ||
            left < 0 || width < 1 || left > image.Width - width)
            throw new ArgumentOutOfRangeException(nameof(rows));
        FlushMap();
        int stride = width * 4;
        // The private band is dead after this read. Compact left to right,
        // starting at the top so no unread source row can be overwritten.
        for (int y = 0; y < rows; y++)
            image.Pixels.Slice(((first + y) * image.Width + left) * 4, stride)
                .CopyTo(image.Buffer.AsSpan(y * stride, stride));
        Snapshot(image.Pixels[..(rows * stride)]);
    }

    [JSExport("filter")]
    public static void Filter(int width, int height, int operation, int radius, int alpha, int offset, int length)
    {
        ImageDocument16.ValidateSize(width, height, 1);
        int size = width * height;
        // A Sobel output can reuse the input two rows behind the read cursor.
        // Direct callers without a global alpha mask need a separate destination.
        int lead = operation == 1 && alpha >= 0 ? 2 * width * 4 : 0;
        if (input.Length < size * 4 + lead) input = new ushort[size * 4 + lead];
        int samples = size * (operation == 2 ? 3 : 4);
        bool separate = operation == 1 && alpha < 0;
        if (separate && output.Length < samples) output = new ushort[samples];
        var src = input.AsSpan(lead, size * 4);
        var dst = (separate ? output : input).AsSpan(0, samples);
        Copy(MemoryMarshal.AsBytes(src));
        switch (operation)
        {
            case 0:
                if (radius < 0 || radius > Math.Max(0, Math.Min(width, height) / 2 - 1))
                    throw new ArgumentOutOfRangeException(nameof(radius));
                if (radius == 0) break;
                int capacity = width * 4 * (2 * radius + 1);
                if (window.Length < capacity) window = new ushort[capacity];
                if (sums.Length < width * 4) sums = new int[width * 4];
                // Horizontal rows enter the ring before the vertical pass overwrites them.
                ImageDocument16.BlurBand(src, dst, width, height, radius, window, sums);
                break;
            case 1:
                ImageDocument16.SobelBand(src, dst, width, height, alpha);
                break;
            case 2:
                (transform ?? throw new InvalidOperationException("Set ICC profiles first.")).CompactCmyk16(src);
                break;
            case 3:
                (rgb ?? throw new InvalidOperationException("Set RGB matrix profiles first.")).ApplyInPlace(src);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
        Snapshot(MemoryMarshal.AsBytes(dst).Slice(offset, length));
    }
}
