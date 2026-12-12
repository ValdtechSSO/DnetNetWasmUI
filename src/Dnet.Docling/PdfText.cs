using System.Globalization;
using System.Text;

namespace Dnet.Docling;

// Reads text-showing operators only. Content stream order is preserved, with
// explicit line moves and large TJ spacing adjustments as word boundaries.
internal sealed class PdfText(Func<string, PdfFont> fontFor)
{
    private readonly StringBuilder output = new();
    private readonly List<string> args = [];
    private PdfFont font = PdfFont.Default;
    private bool inText, newLine;
    private double? y;

    public string Finish()
    {
        // Some generators map a single glyph to a Unicode presentation form
        // (e.g. "ﬁfty"). Expand just the Latin ligatures for text search.
        return output.ToString().Trim().Replace("\uFB00", "ff").Replace("\uFB01", "fi")
            .Replace("\uFB02", "fl").Replace("\uFB03", "ffi").Replace("\uFB04", "ffl")
            .Replace("\uFB05", "st").Replace("\uFB06", "st");
    }

    public void Append(string stream)
    {
        var input = new PdfSyntax(stream);
        string op;
        while ((op = input.Next()) != "")
        {
            if (op == "BI") throw new NotSupportedException("Inline PDF images.");
            if (op == "BT") { inText = true; newLine = true; y = null; args.Clear(); continue; }
            if (op == "ET") { inText = false; continue; }
            if (!inText) continue;
            if (op[0] is '/' or '(' or '+' or '-' or '.' or >= '0' and <= '9')
            {
                if (args.Count >= 100_000) throw new InvalidDataException("Too many PDF operands.");
                args.Add(op);
                continue;
            }
            if (op is "[" or "]") continue;
            switch (op)
            {
                case "Tf" when args.Count >= 2:
                    font = fontFor(args[^2]);
                    break;
                case "Tm" when args.Count >= 6:
                    double pos = Number(args[^1]);
                    if (y != null && Math.Abs(y.Value - pos) > 0.1) newLine = true;
                    y = pos;
                    break;
                case "Td": case "TD":
                    if (args.Count >= 2 && Number(args[^1]) != 0) newLine = true;
                    break;
                case "T*": newLine = true; break;
                case "'": case "\"": case "Tj":
                    if (op != "Tj") newLine = true;
                    if (args.Count > 0) Show(args[^1]);
                    break;
                case "TJ":
                    foreach (var item in args)
                    {
                        if (item.StartsWith('(')) Show(item);
                        else if (Number(item) <= -200 && output.Length > 0 && !char.IsWhiteSpace(output[^1]))
                            output.Append(' ');
                    }
                    break;
            }
            args.Clear();
        }
    }

    private void Show(string token)
    {
        if (!token.StartsWith('(')) throw new InvalidDataException("Expected PDF text.");
        if (newLine && output.Length > 0) output.Append('\n');
        newLine = false;
        font.Decode(token, output);
        if (output.Length > 16 * 1024 * 1024) throw new InvalidDataException("Too much PDF text.");
    }

    private static double Number(string token) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;
}
