namespace Dnet.Image.Typography;

internal sealed partial class TrueType
{
    private readonly Table gsub;
    internal const int Latin = 0x6C61746E, Arabic = 0x61726162, Hebrew = 0x68656272, Default = 0x44464C54;
    internal const int Initial = 0x696E6974, Medial = 0x6D656469, Final = 0x66696E61, Isolated = 0x69736F6C;
    internal const int Composition = 0x63636D70, Required = 0x726C6967, Standard = 0x6C696761, Contextual = 0x636C6967;
    internal const int SmallCaps = 0x736D6370, Tabular = 0x746E756D;
    private const int Mark = 0x6D61726B, MarkToMark = 0x6D6B6D6B;

    private readonly record struct LookupGroup(int Feature, int Type, bool IgnoreMarks, Table[] Subtables);
    private LookupGroup[]? latin, arabic, hebrew, other;

    private LookupGroup[] Groups(int script) => script switch
    {
        Latin => latin ??= ReadGroups(Latin),
        Arabic => arabic ??= ReadGroups(Arabic),
        Hebrew => hebrew ??= ReadGroups(Hebrew),
        _ => other ??= ReadGroups(Default)
    };

    // Default language system only. Keep the font's lookup order within a feature.
    private LookupGroup[] ReadGroups(int script)
    {
        var groups = new List<LookupGroup>();
        int budget = 1024;
        Read(gsub, false);
        Read(gpos, true);
        return groups.ToArray();

        void Read(Table table, bool positioning)
        {
            if (table.Length == 0 || table.U16(0) != 1) return;
            var scripts = Tail(table, table.U16(4));
            var features = Tail(table, table.U16(6));
            var lookups = Tail(table, table.U16(8));
            int offset = 0;
            for (int i = 0; i < scripts.U16(0); i++)
            {
                int tag = scripts.U32(2 + 6 * i);
                if (tag == Default || tag == script) offset = scripts.U16(6 + 6 * i);
                if (tag == script) break;
            }
            if (offset == 0) return;
            var system = Tail(scripts, offset);
            if (system.U16(0) == 0) return;
            var language = Tail(system, system.U16(0));
            if (language.U16(4) > 1024) throw Invalid();
            for (int j = -1; j < language.U16(4); j++)
            {
                int feature = j < 0 ? language.U16(2) : language.U16(6 + j * 2);
                if (j < 0 && feature == 0xffff) continue;
                if (feature >= features.U16(0)) throw Invalid();
                int tag = features.U32(2 + 6 * feature);
                if (positioning ? tag is not (Mark or MarkToMark) : tag is not
                    (SmallCaps or Tabular or Initial or Medial or Final or Isolated or Composition or Required or Standard or Contextual)) continue;
                var list = Tail(features, features.U16(6 + 6 * feature));
                for (int k = 0; k < list.U16(2); k++)
                {
                    int id = list.U16(4 + 2 * k);
                    if (id >= lookups.U16(0) || --budget < 0) throw Invalid();
                    var lookup = Tail(lookups, lookups.U16(2 + 2 * id));
                    int kind = lookup.U16(0), type = 0;
                    var subs = new List<Table>();
                    for (int m = 0; m < lookup.U16(4); m++)
                    {
                        if (--budget < 0) throw Invalid();
                        var sub = Tail(lookup, lookup.U16(6 + 2 * m));
                        int actual = kind;
                        if (kind == (positioning ? 9 : 7))
                        {
                            if (sub.U16(0) != 1) continue;
                            actual = sub.U16(2);
                            sub = Tail(sub, sub.U32(4));
                        }
                        if (positioning ? actual is not (4 or 5 or 6) : actual is not (1 or 4)) continue;
                        if (type != 0 && type != actual) throw Invalid();
                        type = actual;
                        subs.Add(sub);
                    }
                    if (type != 0) groups.Add(new(tag, type, (lookup.U16(2) & 8) != 0, subs.ToArray()));
                }
            }
        }
    }

    private int CheckedGlyph(int id) => (uint)id < glyphCount ? id : throw Invalid();

    internal int Substitute(int script, int feature, int id)
    {
        foreach (var group in Groups(script))
        {
            if (group.Feature != feature || group.Type != 1) continue;
            foreach (var sub in group.Subtables)
            {
                int index = Coverage(Tail(sub, sub.U16(2)), id);
                if (index < 0) continue;
                id = sub.U16(0) switch
                {
                    1 => CheckedGlyph((id + sub.S16(4)) & 0xffff),
                    2 when index < sub.U16(4) => CheckedGlyph(sub.U16(6 + 2 * index)),
                    _ => throw Invalid()
                };
                break;
            }
        }
        return id;
    }

    internal bool HasLigatures(int script, int feature)
    {
        foreach (var group in Groups(script))
            if (group.Feature == feature && group.Type == 4) return true;
        return false;
    }

    internal int Ligature(int script, int feature, ReadOnlySpan<int> ids, int marked, out int consumed)
    {
        consumed = 1;
        int glyph = ids[0];
        foreach (var group in Groups(script))
        {
            if (group.Feature != feature || group.Type != 4 || consumed == ids.Length) continue;
            foreach (var sub in group.Subtables)
            {
                if (sub.U16(0) != 1) continue;
                int index = Coverage(Tail(sub, sub.U16(2)), glyph);
                if (index < 0) continue;
                if (index >= sub.U16(4)) throw Invalid();
                var set = Tail(sub, sub.U16(6 + 2 * index));
                if (set.U16(0) > 4096) throw Invalid();
                bool matched = false;
                for (int i = 0; i < set.U16(0); i++)
                {
                    var rule = Tail(set, set.U16(2 + 2 * i));
                    int count = rule.U16(2);
                    if (count < 2 || count - 1 > ids.Length - consumed) continue;
                    if (!group.IgnoreMarks && marked < consumed + count - 2) continue;
                    int j = 1;
                    while (j < count && rule.U16(2 + j * 2) == ids[consumed + j - 1]) j++;
                    if (j != count) continue;
                    glyph = CheckedGlyph(rule.U16(0));
                    consumed += count - 1;
                    matched = true;
                    break;
                }
                if (matched) break;
            }
        }
        return glyph;
    }

    internal (int X, int Y)? MarkOffset(int script, int basis, int mark, int component = -1)
    {
        foreach (var group in Groups(script))
        {
            if (group.Feature != (component == -2 ? MarkToMark : Mark) || group.Type != (component switch { -2 => 6, -1 => 4, _ => 5 })) continue;
            foreach (var sub in group.Subtables)
            {
                if (sub.U16(0) != 1) continue;
                int m = Coverage(Tail(sub, sub.U16(2)), mark);
                if (m < 0) continue;
                int b = Coverage(Tail(sub, sub.U16(4)), basis);
                if (b < 0) continue;
                var marks = Tail(sub, sub.U16(8));
                var bases = Tail(sub, sub.U16(10));
                int classes = sub.U16(6), cls = marks.U16(2 + 4 * m);
                if (m >= marks.U16(0) || b >= bases.U16(0) || cls >= classes) throw Invalid();
                if (component >= 0)
                {
                    bases = Tail(bases, bases.U16(2 + 2 * b));
                    if (component >= bases.U16(0)) continue;
                    b = component;
                }
                long at = 2 + 2L * (b * (long)classes + cls);
                if (at >= bases.Length) throw Invalid();
                int anchor = bases.U16((int)at);
                if (anchor == 0) continue;
                var origin = Tail(marks, marks.U16(4 + 4 * m));
                var target = Tail(bases, anchor);
                if (origin.U16(0) is < 1 or > 3 || target.U16(0) is < 1 or > 3) continue;
                return (target.S16(2) - origin.S16(2), target.S16(4) - origin.S16(4));
            }
        }
        return null;
    }
}
