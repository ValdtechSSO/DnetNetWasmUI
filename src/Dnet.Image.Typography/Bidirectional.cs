using System.Globalization;
using System.Text;

namespace Dnet.Image.Typography;

public static partial class Paragraph
{
    private sealed partial class Composer
    {
        private enum Bidi : byte { Neutral, L, R, Arabic, European, Number, Separator, Common, Terminator, Mark }

        private static bool Hidden(int c) => c is 0x061C or >= 0x200B and <= 0x200F or >= 0x202A and <= 0x202E
            or >= 0x2066 and <= 0x2069 or >= 0xFE00 and <= 0xFE0F or 0xFEFF;

        private static Bidi Classify(int c) => c switch
        {
            0x200E => Bidi.L,
            0x200F => Bidi.R,
            0x061C => Bidi.Arabic,
            >= 0x0660 and <= 0x0669 or 0x66B or 0x66C => Bidi.Number,
            '+' or '-' or 0x2212 => Bidi.Separator,
            ',' or '.' or ':' or '/' or 0xA0 or 0x060C => Bidi.Common,
            '%' or '#' or 0x066A => Bidi.Terminator,
            _ => Rune.GetUnicodeCategory(new Rune(c)) switch
            {
                UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark => Bidi.Mark,
                UnicodeCategory.CurrencySymbol => Bidi.Terminator,
                UnicodeCategory.DecimalDigitNumber => Bidi.European,
                _ when Rune.IsLetter(new Rune(c)) => Script(c) switch
                {
                    TrueType.Hebrew => Bidi.R,
                    TrueType.Arabic => Bidi.Arabic,
                    _ => Bidi.L
                },
                _ => Bidi.Neutral
            }
        };

        private static int Mirror(int c) => c switch
        {
            '(' => ')', ')' => '(', '[' => ']', ']' => '[', '{' => '}', '}' => '{', '<' => '>', '>' => '<',
            0xAB => 0xBB, 0xBB => 0xAB, 0x2039 => 0x203A, 0x203A => 0x2039,
            0x2045 => 0x2046, 0x2046 => 0x2045, 0x2264 => 0x2265, 0x2265 => 0x2264,
            _ => c
        };

        private int ScalarAt(int index)
        {
            var e = elements[index];
            return Hidden(e.Kind) ? e.Kind : glyphs[e.First].Scalar;
        }

        private byte FirstStrong(int start, int end)
        {
            int depth = 0;
            for (int i = start; i < end; i++)
            {
                int c = ScalarAt(i);
                if (c is >= 0x2066 and <= 0x2068) depth++;
                if (c == 0x2069 && depth > 0) depth--;
                if (depth != 0) continue;
                switch (Classify(c))
                {
                    case Bidi.L: return 0;
                    case Bidi.R or Bidi.Arabic: return 1;
                }
            }
            return 0;
        }

        private void ResolveDirections()
        {
            if (options.Direction != TextDirection.RightToLeft && text.AsSpan().IndexOfAnyInRange('\u0590', '\uFEFF') < 0) return;
            for (int start = 0; start < elements.Count;)
            {
                int end = start;
                while (end < elements.Count && elements[end].Kind != '\n') end++;
                byte basis = options.Direction switch
                {
                    TextDirection.Auto => FirstStrong(start, end),
                    TextDirection.RightToLeft => 1,
                    _ => 0
                };
                if (start < end) ResolveRange(start, end, basis, basis);
                start = end + 1;
            }
        }

        // Resolve isolated runs separately. The parent sees each isolate as a neutral unit.
        private void ResolveRange(int start, int end, byte basis, byte level)
        {
            var types = new Bidi[end - start];
            var indices = new int[types.Length];
            int count = 0;
            for (int i = start; i < end; i++)
            {
                int c = ScalarAt(i);
                indices[count] = i;
                types[count++] = Classify(c);
                if (c is < 0x2066 or > 0x2068 || level >= 16) continue;
                int next = i + 1, depth = 1;
                for (; next < end; next++)
                {
                    int inner = ScalarAt(next);
                    if (inner is >= 0x2066 and <= 0x2068) depth++;
                    if (inner == 0x2069 && --depth == 0) break;
                }
                int parity = c == 0x2068 ? FirstStrong(i + 1, next) : c - 0x2066;
                if (i + 1 < next) ResolveRange(i + 1, next, basis, (byte)(level + 1 + (level % 2 == parity ? 1 : 0)));
                i = next - 1;
            }

            var baseType = level % 2 == 0 ? Bidi.L : Bidi.R;
            Bidi strong = baseType, previous = baseType;
            for (int i = 0; i < count; i++)
            {
                if (types[i] == Bidi.Mark) types[i] = previous;
                if (types[i] is Bidi.L or Bidi.R or Bidi.Arabic) strong = types[i];
                if (types[i] == Bidi.European && strong == Bidi.Arabic) types[i] = Bidi.Number;
                previous = types[i];
                if (types[i] == Bidi.Arabic) types[i] = Bidi.R;
            }
            for (int i = 1; i + 1 < count; i++)
            {
                if (types[i - 1] != types[i + 1]) continue;
                if (types[i] is Bidi.Common or Bidi.Separator && types[i - 1] == Bidi.European ||
                    types[i] == Bidi.Common && types[i - 1] == Bidi.Number) types[i] = types[i - 1];
            }
            for (int i = 0; i < count;)
            {
                if (types[i] != Bidi.Terminator) { i++; continue; }
                int begin = i;
                while (i < count && types[i] == Bidi.Terminator) i++;
                if (begin > 0 && types[begin - 1] == Bidi.European || i < count && types[i] == Bidi.European)
                    types.AsSpan(begin, i - begin).Fill(Bidi.European);
            }
            strong = baseType;
            for (int i = 0; i < count; i++)
            {
                if (types[i] is Bidi.Terminator or Bidi.Common or Bidi.Separator) types[i] = Bidi.Neutral;
                if (types[i] is Bidi.L or Bidi.R) strong = types[i];
                if (types[i] == Bidi.European && strong == Bidi.L) types[i] = Bidi.L;
            }
            static Bidi Side(Bidi t) => t is Bidi.Number or Bidi.European ? Bidi.R : t;

            // Match common bracket pairs. Limit nesting and avoid backtracking on unpaired input.
            Span<int> opens = stackalloc int[63];
            int open = 0;
            for (int i = 0; i < count; i++)
            {
                int c = ScalarAt(indices[i]);
                if (c is '(' or '[' or '{' or 0x2045)
                {
                    if (open == opens.Length) break;
                    opens[open++] = i;
                }
                if (c is not (')' or ']' or '}' or 0x2046)) continue;
                int k = open - 1;
                while (k >= 0 && ScalarAt(indices[opens[k]]) != Mirror(c)) k--;
                if (k < 0) continue;
                open = k;
                int left = opens[k];
                Bidi inside = Bidi.Neutral;
                for (int j = left + 1; j < i; j++)
                {
                    if (types[j] != Bidi.Neutral) inside = Side(types[j]);
                    if (inside == baseType) break;
                }
                if (inside == Bidi.Neutral) continue;
                if (inside != baseType)
                {
                    int j = left - 1;
                    while (j >= 0 && types[j] == Bidi.Neutral) j--;
                    inside = j < 0 ? baseType : Side(types[j]);
                }
                types[left] = types[i] = inside;
            }
            for (int i = 0; i < count;)
            {
                if (types[i] != Bidi.Neutral) { i++; continue; }
                int begin = i;
                while (i < count && types[i] == Bidi.Neutral) i++;
                var before = begin == 0 ? baseType : Side(types[begin - 1]);
                var after = i == count ? baseType : Side(types[i]);
                types.AsSpan(begin, i - begin).Fill(before == after ? before : baseType);
            }
            for (int i = 0; i < count; i++)
            {
                int delta = level % 2 == 1 ? (types[i] == Bidi.R ? 0 : 1) :
                    types[i] switch { Bidi.L => 0, Bidi.R => 1, _ => 2 };
                int index = indices[i];
                elements[index] = elements[index] with { Base = basis, Level = (byte)(level + delta) };
            }
        }

        private int[]? VisualOrder(int start, int end)
        {
            int last = end, max = 0;
            while (last > start && (elements[last - 1].Kind == ' ' || Hidden(elements[last - 1].Kind))) last--;
            int Level(int i) => i >= last ? elements[i].Base : elements[i].Level;
            for (int i = start; i < end; i++) max = Math.Max(max, Level(i));
            if (max == 0) return null;
            var order = new int[end - start];
            for (int i = 0; i < order.Length; i++) order[i] = start + i;
            for (int n = max; n > 0; n--)
            for (int i = 0; i < order.Length;)
            {
                if (Level(order[i]) < n) { i++; continue; }
                int first = i++;
                while (i < order.Length && Level(order[i]) >= n) i++;
                Array.Reverse(order, first, i - first);
            }
            return order;
        }
    }
}
