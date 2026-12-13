using System.Globalization;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    // Page references resolve to the dictionaries visited in physical page order.
    private readonly Dictionary<Dict, (int Number, PageBounds Bounds, double Unit)> pageTargets = [];

    // A broken link in optional navigation data should not stop text extraction.
    private object? Optional(object? value) =>
        value is Reference reference ? objects.GetValueOrDefault(reference.Id) : value;

    private List<DocumentBookmark> ReadBookmarks(Dict catalog)
    {
        var result = new List<DocumentBookmark>();
        if (Optional(catalog.Get("/Outlines")) is not Dict outlines) return result;
        var legacy = Optional(catalog.Get("/Dests")) as Dict;
        Dictionary<string, object>? named = null;
        var seen = new HashSet<Dict>();
        var stack = new Stack<(object? Entry, int Level)>();
        stack.Push((outlines.Get("/First"), 1));
        int budget = 4 * 1024 * 1024;
        while (stack.TryPop(out var entry) && seen.Count < 100000)
        {
            if (Optional(entry.Entry) is not Dict node || !seen.Add(node)) continue;
            stack.Push((node.Get("/Next"), entry.Level));
            stack.Push((node.Get("/First"), entry.Level + 1));
            if (Optional(node.Get("/Title")) is not string raw || !raw.StartsWith('(')) continue;
            if ((budget -= raw.Length) < 0) break;
            string title = raw.StartsWith("(\u00fe\u00ff", StringComparison.Ordinal)
                ? Encoding.BigEndianUnicode.GetString(Encoding.Latin1.GetBytes(raw[3..])) : raw[1..];
            metadata["bookmark." + seen.Count] = title;

            object? destination = Optional(node.Get("/Dest"));
            if (destination == null && Optional(node.Get("/A")) is Dict action && action.Get("/S") is "/GoTo")
                destination = Optional(action.Get("/D"));
            if (destination is string key)
            {
                if (key.StartsWith('/')) destination = Optional(legacy?.Get(key));
                else if (key.StartsWith('('))
                {
                    named ??= NamedDestinations(catalog);
                    destination = Optional(named.GetValueOrDefault(key));
                }
            }
            if (destination is Dict d) destination = Optional(d.Get("/D"));
            result.Add(Bookmark(title, entry.Level, destination));
        }
        return result;
    }

    private Dictionary<string, object> NamedDestinations(Dict catalog)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        if (Optional(catalog.Get("/Names")) is not Dict names) return result;
        var pending = new Stack<object?>();
        var seen = new HashSet<Dict>();
        pending.Push(names.Get("/Dests"));
        int budget = 500000;
        while (pending.TryPop(out var entry))
        {
            if (Optional(entry) is not Dict node || !seen.Add(node)) continue;
            if (Optional(node.Get("/Names")) is List<object> pairs)
            {
                if ((budget -= pairs.Count) < 0) break;
                for (int i = 0; i + 1 < pairs.Count; i += 2)
                    if (Optional(pairs[i]) is string key) result.TryAdd(key, pairs[i + 1]);
            }
            if (Optional(node.Get("/Kids")) is not List<object> kids) continue;
            if ((budget -= kids.Count) < 0) break;
            foreach (var child in kids) pending.Push(child);
        }
        return result;
    }

    private DocumentBookmark Bookmark(string title, int level, object? destination)
    {
        if (destination is not List<object> { Count: >= 2 } values || Optional(values[0]) is not Dict target ||
            !pageTargets.TryGetValue(target, out var page)) return new(title, level, null);

        double? Coordinate(int i) => i < values.Count &&
            double.TryParse(Optional(values[i]) as string, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
            && double.IsFinite(n) ? n : null;

        var box = page.Bounds;
        double? left = null, top = null;
        switch (Optional(values[1]))
        {
            case "/XYZ":
                left = Coordinate(2);
                top = Coordinate(3);
                break;
            case "/FitR":
                left = Coordinate(2);
                top = Coordinate(5);
                break;
            case "/FitH" or "/FitBH": top = Coordinate(2); break;
            case "/FitV" or "/FitBV": left = Coordinate(2); break;
            case "/Fit" or "/FitB": break;
            default: return new(title, level, null);
        }
        return new(title, level, page.Number, (left-box.Left)*page.Unit, (box.Top-top)*page.Unit);
    }
}
