using System;

namespace Dnet.Docling;

// RGB blend functions from the PDF compositing model. The backdrop's
// coverage controls how much of the source participates in the blend.
internal static class PdfBlend
{
    internal static int Source(string mode, int rgb, int cover, int r, int g, int b)
    {
        int sr = (rgb >> 16) & 255, sg = (rgb >> 8) & 255, sb = rgb & 255;
        int red, green, blue;
        if (mode is "Hue" or "Saturation" or "Color" or "Luminosity")
        {
            var backdrop = new Color(r,g,b);
            var source = new Color(sr,sg,sb);
            var result = mode switch
            {
                "Hue" => source.Saturate(backdrop.Saturation).Light(backdrop.Luminosity),
                "Saturation" => backdrop.Saturate(source.Saturation).Light(backdrop.Luminosity),
                "Color" => source.Light(backdrop.Luminosity),
                _ => backdrop.Light(source.Luminosity)
            };
            red = Round(result.R); green = Round(result.G); blue = Round(result.B);
        }
        else
        {
            red = Channel(r,sr,mode);
            green = Channel(g,sg,mode);
            blue = Channel(b,sb,mode);
        }
        int Mix(int mixed, int original) => (mixed*cover + original*(255-cover) + 127)/255;
        return (Mix(red,sr)<<16) | (Mix(green,sg)<<8) | Mix(blue,sb);
    }

    private static int Round(double value) => (int)Math.Clamp(Math.Round(value),0,255);

    private readonly record struct Color(double R, double G, double B)
    {
        private double Low => Math.Min(R,Math.Min(G,B));
        private double High => Math.Max(R,Math.Max(G,B));
        internal double Saturation => High-Low;
        internal double Luminosity => .3*R + .59*G + .11*B;

        internal Color Saturate(double saturation)
        {
            double low = Low, range = High-low;
            if (range == 0) return default;
            double scale = saturation/range;
            return new((R-low)*scale, (G-low)*scale, (B-low)*scale);
        }

        internal Color Light(double target)
        {
            double original = Luminosity, low = Low-original, high = High-original;
            double scale = 1;
            if (target + low < 0) scale = -target/low;
            if (target + high > 255) scale = Math.Min(scale,(255-target)/high);
            return new(target + (R-original)*scale, target + (G-original)*scale, target + (B-original)*scale);
        }
    }

    private static int Channel(int back, int source, string mode)
    {
        double b = back / 255d, s = source / 255d;
        double v = mode switch
        {
            "Multiply" => b*s,
            "Screen" => b+s-b*s,
            "Darken" => Math.Min(b,s),
            "Lighten" => Math.Max(b,s),
            "Overlay" => b <= .5 ? 2*b*s : 1-2*(1-b)*(1-s),
            "HardLight" => s <= .5 ? 2*b*s : 1-2*(1-b)*(1-s),
            "SoftLight" => s <= .5 ? b-(1-2*s)*b*(1-b) :
                b+(2*s-1)*((b <= .25 ? ((16*b-12)*b+4)*b : Math.Sqrt(b))-b),
            "ColorDodge" => b == 0 ? 0 : s == 1 ? 1 : Math.Min(1,b/(1-s)),
            "ColorBurn" => b == 1 ? 1 : s == 0 ? 0 : 1-Math.Min(1,(1-b)/s),
            "Difference" => Math.Abs(b-s),
            "Exclusion" => b+s-2*b*s,
            _ => s
        };
        return (int)Math.Clamp(Math.Round(v*255), 0, 255);
    }
}
