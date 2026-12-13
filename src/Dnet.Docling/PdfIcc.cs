using System.Buffers.Binary;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal enum PdfIntent { Relative, Perceptual, Saturation, Absolute }

internal sealed partial class PdfReader
{
    private readonly Dictionary<Dict, PdfColorSpace> profiles = [];
    private int profileBudget = 4 * 1024 * 1024;
    private Dict? outputProfile;
    private int outputComponents;

    // Use the output profile only for matching uncalibrated device colors. Do not fetch external profiles or decode unused streams.
    private void FindOutputProfile(Dict catalog)
    {
        // Broken optional references should not stop the page reader or
        // prevent it from finding the next embedded output intent.
        object? Optional(object? value) => value is Reference r ? objects.GetValueOrDefault(r.Id) : value;
        if (Optional(catalog.Get("/OutputIntents")) is not List<object> intents) return;
        foreach (var item in intents)
        {
            if (Optional(item) is Dict intent && Optional(intent.Get("/S")) is "/GTS_PDFX" or "/GTS_PDFA1" &&
                Optional(intent.Get("/DestOutputProfile")) is Dict profile && Optional(profile.Get("/N")) is "1" or "3" or "4")
            {
                outputProfile = profile;
                outputComponents = Optional(profile.Get("/N")) switch { "1" => 1, "3" => 3, _ => 4 };
                return;
            }
        }
    }

    private PdfColorSpace? ColorSpace(object? value, Dict? names)
    {
        value = Resolve(value);
        if (value is string name && PdfColorSpace.Device(name) == null)
            value = Resolve(names?.Get(name));
        if (PdfColorSpace.Device(value as string) is { } device)
        {
            string key = device.Components switch { 1 => "/DefaultGray", 3 => "/DefaultRGB", _ => "/DefaultCMYK" };
            if (names?.Get(key) is { } replacement && ColorSpace(replacement,null) is { } space &&
                space.Components == device.Components) return space;
            return device.Components == outputComponents && outputProfile != null ? ReadProfile(outputProfile) : device;
        }
        return value is List<object> array && array is ["/ICCBased", var item] && Resolve(item) is Dict profile
            ? ReadProfile(profile) : null;
    }

    private PdfColorSpace? ReadProfile(Dict profile)
    {
        if (profiles.TryGetValue(profile, out var cached)) return cached;
        var fallback = Resolve(profile.Get("/N")) switch
        {
            "1" => PdfColorSpace.Gray, "3" => PdfColorSpace.Rgb, "4" => PdfColorSpace.Cmyk, _ => null
        };
        if (fallback == null || profileBudget <= 0 || profiles.Count >= 128) return fallback;
        // A bad optional profile should not consume the text/image stream budget.
        try
        {
            var data = ReadStream(profile, ref profileBudget);
            return profiles[profile] = PdfColorSpace.Profile(data.Span, fallback.Components);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            return profiles[profile] = fallback;
        }
    }
}

// Matrix/TRC profiles with an XYZ connection space. Resolve the profile once,
// then evaluate 8-bit pixels without slicing tags or raising powers per pixel.
internal sealed partial class PdfColorSpace
{
    internal static PdfIntent Intent(object? name, PdfIntent fallback) => name switch
    {
        "/RelativeColorimetric" => PdfIntent.Relative, "/Perceptual" => PdfIntent.Perceptual,
        "/Saturation" => PdfIntent.Saturation, "/AbsoluteColorimetric" => PdfIntent.Absolute,
        _ => fallback
    };

    internal static readonly PdfColorSpace Gray = new(1), Rgb = new(3), Cmyk = new(4);
    internal static PdfColorSpace? Device(string? name) => name switch
    {
        "/DeviceGray" => Gray, "/DeviceRGB" => Rgb, "/DeviceCMYK" => Cmyk, _ => null
    };

    private readonly record struct Linear(double R, double G, double B);
    private readonly Linear[]? contributions;
    internal int Components { get; }
    internal bool Profiled => contributions != null || printer != null;
    private PdfColorSpace(int components, Linear[]? data = null) => (Components, contributions) = (components, data);

    internal int Pack(int a, int b = 0, int c = 0, int k = 0, PdfIntent intent = PdfIntent.Relative)
    {
        if (printer != null)
        {
            var table = intent switch
            {
                PdfIntent.Perceptual => printer, PdfIntent.Saturation => saturation, _ => relative
            };
            return (table ?? printer).Pack(a,b,c,k,intent == PdfIntent.Absolute ? media : (1,1,1));
        }
        if (contributions == null)
        {
            if (Components == 1) return a * 0x010101;
            if (Components == 3) return (a << 16) | (b << 8) | c;
            return DeviceInk(a/255d,b/255d,c/255d,k/255d);
        }
        var x = contributions[a];
        if (Components == 1) return Encode(x.R) * 0x010101;
        var y = contributions[256+b];
        var z = contributions[512+c];
        return (Encode(x.R+y.R+z.R) << 16) | (Encode(x.G+y.G+z.G) << 8) | Encode(x.B+y.B+z.B);
    }

    // Unprofiled DeviceCMYK only. A quadratic fit to a synthetic 9^4 patch
    // chart captures ink interactions and preserves paper white. See phase
    // 70 in docs/docling/acceptance.md for calibration and validation.
    private static int DeviceInk(double c, double m, double y, double k)
    {
        double red = c*(-288.6 + 11.9*c + 40.8*m + 11.9*y + 217.5*k)
            + m*(-5.5 + 4.6*m - 1.5*y - 21.2*k) + y*(15.8 - 1.8*y - 20.6*k) + k*(-192.1 - 18.5*k);
        double green = c*(-76.8 + 8.7*c + 56.7*m + 6.7*y + 27.7*k)
            + m*(-195.4 - 10.3*m + 16*y + 139.9*k) + y*(-23.5 + 4.3*y + 8.3*k) + k*(-193.1 - 14.7*k);
        double blue = c*(-12.5 + 1.4*c + 7.9*m + 28*y - 3.5*k)
            + m*(-111.3 + 10.4*m + 61.7*y + 49.9*k) + y*(-196.3 + 3.3*y + 122.1*k) + k*(-184.8 - 16.9*k);
        return (Channel(red) << 16) | (Channel(green) << 8) | Channel(blue);

        static int Channel(double delta) => Math.Clamp((int)(255.5 + delta),0,255);
    }

    private static int Encode(double linear) => Transfer.Values[(int)(Math.Clamp(linear,0,1)*8192+.5)];
    private static class Transfer
    {
        internal static readonly byte[] Values = Build();
        private static byte[] Build()
        {
            var result = new byte[8193];
            for (int i = 0; i < result.Length; i++)
            {
                double x = i/8192d;
                result[i] = (byte)Math.Round(255 * (x <= .0031308 ? 12.92*x : 1.055*Math.Pow(x, 1/2.4)-.055));
            }
            return result;
        }
    }

    private static int Int(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32BigEndian(data[at..]);
    private static double Fixed(ReadOnlySpan<byte> data, int at) => Int(data, at)/65536d;
    private static InvalidDataException Invalid() => new("Invalid or unsupported ICC profile.");

    internal static PdfColorSpace Profile(ReadOnlySpan<byte> data, int components)
    {
        if (data.Length < 132 || Int(data,0) < 132 || Int(data,0) > data.Length || data[8] is not (2 or 4) ||
            !data.Slice(36,4).SequenceEqual("acsp"u8)) throw Invalid();
        data = data[..Int(data,0)];
        int count = Int(data,128);
        if (count is < 1 or > 1024 || 132+12*count > data.Length) throw Invalid();
        bool xyz = data.Slice(20,4).SequenceEqual("XYZ "u8);
        if (components == 4)
        {
            if (!data.Slice(16,4).SequenceEqual("CMYK"u8) || !xyz && !data.Slice(20,4).SequenceEqual("Lab "u8)) throw Invalid();
            return new(data,xyz);
        }
        if (!xyz || !data.Slice(16,4).SequenceEqual(components == 1 ? "GRAY"u8 : "RGB "u8)) throw Invalid();
        var values = new Linear[256*components];
        for (int c = 0; c < components; c++)
        {
            var curve = Tag(data, components == 1 ? "kTRC"u8 : c == 0 ? "rTRC"u8 : c == 1 ? "gTRC"u8 : "bTRC"u8);
            Linear column = new(1,1,1);
            if (components == 3)
            {
                var tag = Tag(data, c == 0 ? "rXYZ"u8 : c == 1 ? "gXYZ"u8 : "bXYZ"u8);
                if (tag.Length < 20 || !tag.StartsWith("XYZ "u8)) throw Invalid();
                double x = Fixed(tag,8), y = Fixed(tag,12), z = Fixed(tag,16);
                column = FromXyz(x,y,z);
            }
            for (int sample = 0; sample < 256; sample++)
            {
                double linear = Evaluate(curve, sample/255d);
                if (!double.IsFinite(linear) || Math.Abs(linear) > 16) throw Invalid();
                values[256*c+sample] = new(column.R*linear, column.G*linear, column.B*linear);
            }
        }
        return new(components, values);
    }

    // D50 XYZ to linear sRGB, including adaptation to D65.
    private static Linear FromXyz(double x, double y, double z) =>
        new(3.1338561*x - 1.6168667*y - .4906146*z, -.9787684*x + 1.9161415*y + .033454*z,
            .0719453*x - .2289914*y + 1.4052427*z);

    private static ReadOnlySpan<byte> Tag(ReadOnlySpan<byte> data, ReadOnlySpan<byte> key, bool optional = false)
    {
        int end = 132+12*Int(data,128);
        for (int i = 132; i < end; i += 12)
        {
            if (!data.Slice(i,4).SequenceEqual(key)) continue;
            int start = Int(data,i+4), size = Int(data,i+8);
            if (start < end || size < 12 || start > data.Length-size) break;
            return data.Slice(start,size);
        }
        if (optional) return default;
        throw Invalid();
    }

    private static double Evaluate(ReadOnlySpan<byte> tag, double x)
    {
        if (tag.StartsWith("curv"u8))
        {
            int n = Int(tag,8);
            if (n < 0 || n > (tag.Length-12)/2) throw Invalid();
            if (n == 0) return x;
            if (n == 1) return Math.Pow(x, BinaryPrimitives.ReadUInt16BigEndian(tag[12..])/256d);
            double t = x*(n-1);
            int i = Math.Min((int)t, n-2);
            int left = BinaryPrimitives.ReadUInt16BigEndian(tag[(12+2*i)..]);
            int right = BinaryPrimitives.ReadUInt16BigEndian(tag[(14+2*i)..]);
            return (left + (right-left)*(t-i))/65535;
        }
        if (!tag.StartsWith("para"u8)) throw Invalid();
        int type = BinaryPrimitives.ReadUInt16BigEndian(tag[8..]);
        int size = type switch { 0 => 16, 1 => 24, 2 => 28, 3 => 32, 4 => 40, _ => throw Invalid() };
        if (tag.Length < size) throw Invalid();
        double g = Fixed(tag,12);
        if (g <= 0) throw Invalid();
        if (type == 0) return Math.Pow(x,g);
        double a = Fixed(tag,16), b = Fixed(tag,20);
        if (a == 0) throw Invalid();
        double c = type >= 2 ? Fixed(tag,24) : 0;
        if (type <= 2) return x >= -b/a ? Math.Pow(a*x+b,g)+c : c;
        return x >= Fixed(tag,28) ? Math.Pow(a*x+b,g)+(type == 4 ? Fixed(tag,32) : 0)
            : c*x+(type == 4 ? Fixed(tag,36) : 0);
    }
}
