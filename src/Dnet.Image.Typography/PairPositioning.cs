namespace Dnet.Image.Typography;

internal sealed partial class TrueType
{
    private readonly Table gpos;
    private Table[][]? pairLookups;

    private static Table Tail(Table table, int offset) => table.Slice(offset, table.Length - offset);

    // Collect horizontal kern features shared by default language systems. Never
    // expand class matrices into individual pairs. Offsets stay inside GPOS.
    private Table[][] ReadPairLookups()
    {
        if (gpos.U16(0) != 1) return [];
        var scripts = Tail(gpos, gpos.U16(4));
        var features = Tail(gpos, gpos.U16(6));
        var lookups = Tail(gpos, gpos.U16(8));
        var used = new HashSet<int>();
        var indices = new List<int>();
        for (int i = 0; i < scripts.U16(0); i++)
        {
            int record = 2 + i * 6;
            if (scripts.U32(record) is not (0x44464C54 or 0x6C61746E)) continue; // DFLT, latn
            var script = Tail(scripts, scripts.U16(record + 4));
            if (script.U16(0) == 0) continue;
            var language = Tail(script, script.U16(0));
            for (int j = 0; j < language.U16(4); j++)
            {
                int feature = language.U16(6 + 2 * j);
                if (feature >= features.U16(0)) throw Invalid();
                if (features.U32(2 + 6 * feature) != 0x6B65726E || !used.Add(feature)) continue;
                var kernFeature = Tail(features, features.U16(6 + 6 * feature));
                int count = kernFeature.U16(2);
                if (indices.Count + count > 256) throw Invalid();
                for (int k = 0; k < count; k++)
                {
                    int id = kernFeature.U16(4 + 2 * k);
                    if (id >= lookups.U16(0)) throw Invalid();
                    if (!indices.Contains(id)) indices.Add(id);
                }
            }
        }

        var groups = new List<Table[]>();
        int budget = 1024;
        foreach (var id in indices)
        {
            var lookup = Tail(lookups, lookups.U16(2 + 2 * id));
            int type = lookup.U16(0);
            if (type is not (2 or 9) || (lookup.U16(2) & 1) != 0) continue;
            int count = lookup.U16(4);
            budget -= count;
            if (budget < 0) throw Invalid();
            var group = new List<Table>();
            for (int i = 0; i < count; i++)
            {
                var sub = Tail(lookup, lookup.U16(6 + 2 * i));
                if (type == 9)
                {
                    if (sub.U16(0) != 1 || sub.U16(2) != 2) continue;
                    sub = Tail(sub, sub.U32(4));
                }
                // ValueRecord 1 = horizontal advance, ValueRecord 2 absent.
                if (sub.U16(0) is 1 or 2 && sub.U16(4) == 4 && sub.U16(6) == 0) group.Add(sub);
            }
            if (group.Count != 0) groups.Add(group.ToArray());
        }
        return groups.ToArray();
    }

    private int? PairAdjustment(int left, int right)
    {
        var groups = pairLookups ??= ReadPairLookups();
        int? total = null;
        foreach (var group in groups)
        foreach (var sub in group)
        {
            int index = Coverage(Tail(sub, sub.U16(2)), left);
            if (index < 0) continue;
            int adjustment;
            if (sub.U16(0) == 1)
            {
                if (index >= sub.U16(8)) throw Invalid();
                var pairs = Tail(sub, sub.U16(10 + 2 * index));
                int j = Search(pairs, 2, pairs.U16(0), 4, right);
                if (j < 0 || pairs.U16(j) != right) continue;
                adjustment = pairs.S16(j + 2);
            }
            else
            {
                int a = Class(Tail(sub, sub.U16(8)), left);
                int b = Class(Tail(sub, sub.U16(10)), right);
                int columns = sub.U16(14);
                long pos = 16 + 2L * ((long)a * columns + b);
                if (a >= sub.U16(12) || b >= columns || pos > sub.Length - 2) throw Invalid();
                adjustment = sub.S16((int)pos);
            }
            total = (total ?? 0) + adjustment;
            break;
        }
        return total;
    }

    private static int Search(Table table, int offset, int count, int stride, int id)
    {
        int lo = 0, hi = count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (table.U16(offset + mid * stride) <= id) lo = mid + 1;
            else hi = mid;
        }
        return lo == 0 ? -1 : offset + (lo - 1) * stride;
    }

    private static int Coverage(Table table, int id)
    {
        int format = table.U16(0);
        int p = Search(table, 4, table.U16(2), format == 1 ? 2 : 6, id);
        if (p < 0) return -1;
        if (format == 1) return table.U16(p) == id ? (p - 4) / 2 : -1;
        if (format != 2) throw Invalid();
        return id <= table.U16(p + 2) ? table.U16(p + 4) + id - table.U16(p) : -1;
    }

    private static int Class(Table table, int id)
    {
        if (table.U16(0) == 1)
        {
            int i = id - table.U16(2);
            return i < 0 || i >= table.U16(4) ? 0 : table.U16(6 + 2 * i);
        }
        if (table.U16(0) != 2) throw Invalid();
        int p = Search(table, 4, table.U16(2), 6, id);
        return p >= 0 && id <= table.U16(p + 2) ? table.U16(p + 4) : 0;
    }
}
