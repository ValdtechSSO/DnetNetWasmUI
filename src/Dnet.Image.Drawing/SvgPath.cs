namespace Dnet.Image.Drawing;

public sealed partial class DrawingPath
{
    /// <summary>Parse SVG path data (the d attribute), including relative commands, arcs and smooth curves.</summary>
    public static DrawingPath ParseSvg(string data) => ParseSvg(data, null);

    // Vector can retain the original Bézier control points without duplicating the SVG grammar.
    internal static DrawingPath ParseSvg(string data, Action<int, DrawingPoint, DrawingPoint, DrawingPoint, DrawingPoint, bool>? segment)
    {
        ArgumentNullException.ThrowIfNull(data);
        var input = new SvgReader(data);
        var path = new DrawingPath { segment = segment };
        char command = default, previous = default;
        DrawingPoint control = default;
        while (input.More())
        {
            command = input.Command(command);
            bool relative = command is >= 'a' and <= 'z';
            char op = relative ? (char)(command - 32) : command;
            if (previous == default && op != 'M') throw input.Error();
            var start = path.count == 0 ? default : path.Last;
            double x = relative ? start.X : 0, y = relative ? start.Y : 0;
            switch (op)
            {
                case 'M':
                    path.MoveTo(x + input.Number(), y + input.Number());
                    command = relative ? 'l' : 'L';
                    break;
                case 'L': path.LineTo(x + input.Number(), y + input.Number()); break;
                case 'H': path.LineTo(x + input.Number(), start.Y); break;
                case 'V': path.LineTo(start.X, y + input.Number()); break;
                case 'C':
                case 'S':
                    var first = op == 'C' ? new DrawingPoint(x + input.Number(), y + input.Number())
                        : previous is 'C' or 'S' ? Reflect(start, control) : start;
                    control = new DrawingPoint(x + input.Number(), y + input.Number());
                    path.CubicTo(first.X, first.Y, control.X, control.Y, x + input.Number(), y + input.Number());
                    break;
                case 'Q':
                case 'T':
                    control = op == 'Q' ? new DrawingPoint(x + input.Number(), y + input.Number())
                        : previous is 'Q' or 'T' ? Reflect(start, control) : start;
                    path.QuadraticTo(control.X, control.Y, x + input.Number(), y + input.Number());
                    break;
                case 'A':
                    path.ArcTo(input.Number(), input.Number(), input.Number(), input.Flag(), input.Flag(),
                        x + input.Number(), y + input.Number());
                    break;
                case 'Z':
                    path.Close();
                    command = default;
                    break;
                default: throw input.Error();
            }
            previous = op;
        }
        return path;
    }

    private static DrawingPoint Reflect(DrawingPoint p, DrawingPoint c) => new(2 * p.X - c.X, 2 * p.Y - c.Y);

    private sealed class SvgReader(string text)
    {
        private int index;
        private bool commaAllowed;
        private char Peek => index < text.Length ? text[index] : '\0';
        internal FormatException Error() => new($"Invalid SVG path at offset {index}.");

        internal bool More()
        {
            while (Peek is ' ' or '\t' or '\n' or '\r') index++;
            return index < text.Length;
        }

        internal char Command(char repeat)
        {
            if (Peek is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z')) return repeat;
            commaAllowed = false;
            return text[index++];
        }

        private void Separator()
        {
            if (More() && commaAllowed && Peek == ',')
            {
                index++;
                More();
            }
            commaAllowed = true;
        }

        internal bool Flag()
        {
            Separator();
            if (Peek is not ('0' or '1')) throw Error();
            return text[index++] == '1';
        }

        // Read SVG decimal syntax directly so the AOT module can trim globalization and
        // general-purpose number parsing. Keep 17 significant digits and a decimal scale.
        internal double Number()
        {
            Separator();
            bool negative = Peek == '-';
            if (negative || Peek == '+') index++;
            bool fraction = false, any = false;
            long mantissa = 0;
            int scale = 0;
            while (true)
            {
                if (Peek == '.' && !fraction)
                {
                    fraction = true;
                    index++;
                    continue;
                }
                if (Peek is < '0' or > '9') break;
                any = true;
                if (mantissa < 10_000_000_000_000_000L)
                    mantissa = mantissa * 10 + (text[index] - '0');
                else scale++;
                if (fraction) scale--;
                index++;
            }
            if (!any) throw Error();
            if (Peek is 'e' or 'E')
            {
                index++;
                bool minus = Peek == '-';
                if (minus || Peek == '+') index++;
                if (Peek is < '0' or > '9') throw Error();
                int exponent = 0;
                while (Peek is >= '0' and <= '9')
                {
                    if (exponent < 100_000_000) exponent = exponent * 10 + (text[index] - '0');
                    index++;
                }
                scale += minus ? -exponent : exponent;
            }
            double value = mantissa;
            if (value != 0 && scale != 0)
            {
                if (scale < -308)
                {
                    value /= 1e308;
                    scale += 308;
                }
                value = scale < 0 ? value / Math.Pow(10, -(double)scale) : value * Math.Pow(10, scale);
            }
            if (!double.IsFinite(value)) throw Error();
            return negative ? -value : value;
        }
    }
}
