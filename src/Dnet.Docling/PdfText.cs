using System.Globalization;
using System.Text;

namespace Dnet.Docling;

internal readonly record struct PdfMatrix(double A, double B, double C, double D, double E, double F)
{
    internal static readonly PdfMatrix Identity = new(1, 0, 0, 1, 0, 0);
    internal PdfMatrix Apply(PdfMatrix m) => new(A * m.A + C * m.B, B * m.A + D * m.B, A * m.C + C * m.D, B * m.C + D * m.D,
        A * m.E + C * m.F + E, B * m.E + D * m.F + F);
    internal PdfMatrix Shift(double x, double y) => Apply(new(1, 0, 0, 1, x, y));
}

internal sealed record PdfRun(string Text, double X, double Y, double Size, double Width, bool Positioned);

internal sealed class PdfText(PdfMatrix initial, Func<string, PdfFont> fontFor, Action<string, PdfMatrix> draw, List<PdfRun> runs)
{
    private readonly StringBuilder output = new();
    private readonly List<string> args = [];
    private readonly Stack<(PdfMatrix Matrix, PdfFont Font, double Size)> saved = [];
    private PdfMatrix matrix = initial, line = PdfMatrix.Identity, start;
    private PdfFont font = PdfFont.Default;
    private bool inText, positioned;
    private double size = 12, leading, startSize;
    private int length;

    public void Finish()
    {
        if (output.Length == 0) return;
        string text = output.ToString().Trim().Replace("\uFB00", "ff").Replace("\uFB01", "fi")
            .Replace("\uFB02", "fl").Replace("\uFB03", "ffi").Replace("\uFB04", "ffl")
            .Replace("\uFB05", "st").Replace("\uFB06", "st");
        output.Clear();
        if (text.Length == 0) return;
        if (runs.Count >= 100000 || (length += text.Length) > 16 * 1024 * 1024) throw new InvalidDataException("Too much PDF text.");
        double height = Math.Max(1, Math.Sqrt(start.C * start.C + start.D * start.D) * startSize);
        double width = Math.Sqrt(start.A * start.A + start.B * start.B) * startSize * text.Length * .5;
        if (!double.IsFinite(start.E + start.F + height + width)) throw new InvalidDataException("PDF transform overflow.");
        runs.Add(new(text, start.E, start.F, height, width, positioned));
    }

    public void Append(string stream)
    {
        var input = new PdfSyntax(stream);
        string op;
        while ((op = input.Next()) != "")
        {
            if (op == "BI") throw new NotSupportedException("Inline PDF images.");
            if (op[0] is '/' or '(' or '+' or '-' or '.' or >= '0' and <= '9')
            {
                if (args.Count >= 100000) throw new InvalidDataException("Too many PDF operands.");
                args.Add(op);
                continue;
            }
            if (op is "[" or "]") continue;
            switch (op)
            {
                case "q":
                    if (saved.Count > 128) throw new InvalidDataException("Graphics nesting limit.");
                    saved.Push((matrix, font, size)); break;
                case "Q" when saved.Count > 0: (matrix, font, size) = saved.Pop(); break;
                case "cm" when args.Count >= 6: matrix = matrix.Apply(Matrix()); break;
                case "Do" when args.Count > 0: Finish(); draw(args[^1], matrix); break;
                case "BT": Finish(); inText = true; positioned = false; line = PdfMatrix.Identity; break;
                case "ET": Finish(); inText = false; break;
                case "Tf" when args.Count >= 2:
                    font = fontFor(args[^2]); size = Math.Abs(Number(args[^1])); break;
                case "TL" when args.Count > 0: leading = Number(args[^1]); break;
                case "Tm" when args.Count >= 6:
                    Move(Matrix()); break;
                case "Td":
                case "TD":
                    if (args.Count >= 2)
                    {
                        double dy = Number(args[^1]);
                        if (op == "TD") leading = -dy;
                        Move(line.Shift(Number(args[^2]), dy));
                    }
                    break;
                case "T*": NextLine(); break;
                case "'":
                case "\"":
                case "Tj":
                    if (op != "Tj") NextLine();
                    if (inText && args.Count > 0) Show(args[^1]);
                    break;
                case "TJ" when inText:
                    foreach (var item in args)
                    {
                        if (item.StartsWith('(')) Show(item);
                        else if (Number(item) <= -200 && output.Length > 0 && !char.IsWhiteSpace(output[^1])) output.Append(' ');
                    }
                    break;
            }
            args.Clear();
        }
    }

    private PdfMatrix Matrix() => new(Number(args[^6]), Number(args[^5]), Number(args[^4]), Number(args[^3]), Number(args[^2]), Number(args[^1]));

    private void Move(PdfMatrix transform)
    {
        if (output.Length > 0)
        {
            double gap = transform.E - line.E;
            if (Math.Abs(transform.F - line.F) > .1 || gap < 0 || gap > Math.Abs(line.A) * startSize * (output.Length * .55 + 1.5)) Finish();
        }
        line = transform;
        positioned = true;
    }

    private void NextLine()
    {
        Finish();
        line = line.Shift(0, -leading);
    }

    private void Show(string token)
    {
        if (!token.StartsWith('(')) throw new InvalidDataException("Expected PDF text.");
        if (output.Length == 0)
        {
            // A font change for the next line can precede its positioning operator.
            start = matrix.Apply(line);
            startSize = size;
        }
        font.Decode(token, output);
        if (output.Length > 16 * 1024 * 1024) throw new InvalidDataException("Too much PDF text.");
    }

    internal static double Number(string? token) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : 0;
}
