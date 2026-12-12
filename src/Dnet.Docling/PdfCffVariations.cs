using System.Buffers.Binary;

namespace Dnet.Docling;

internal sealed partial class PdfCff
{
    private static int Long(ReadOnlySpan<byte> b, ref int pos)
    {
        int value = BinaryPrimitives.ReadInt32BigEndian(b.Slice(pos,4));
        pos += 4;
        return value;
    }

    private double[][] ReadRegions(int pos, ReadOnlyMemory<byte> program, string name,
        IReadOnlyDictionary<(string Font,string Tag),double>? variations)
    {
        int length = Word(data.Span,ref pos);
        var store = length == 65535 ? data.Span[pos..] : data.Span.Slice(pos,length);
        int start = 0;
        if (Word(store,ref start) != 1) throw Invalid();
        int at = Long(store,ref start), count = Word(store,ref start);
        int axes = Word(store,ref at), n = Word(store,ref at);
        if (axes is < 1 or > 64 || n > 16384 || count > 4096 ||
            (budget.CffWork -= n*axes + count) < 0) throw Invalid();
        var coordinates = Coordinates(program,axes,name,variations,out var available);
        Axes = available;
        var values = new double[n];
        for (int i = 0; i < n; i++)
        {
            double scalar = 1;
            for (int j = 0; j < axes; j++)
            {
                int lo = (short)Word(store,ref at), peak = (short)Word(store,ref at), hi = (short)Word(store,ref at);
                if (lo > peak || peak > hi || lo < -16384 || hi > 16384) throw Invalid();
                if (peak == 0 || lo < 0 && hi > 0) continue;
                double v = coordinates[j];
                if (v == peak) continue;
                if (v <= lo || v >= hi) scalar = 0;
                else scalar *= v < peak ? (v-lo)/(peak-lo) : (hi-v)/(hi-peak);
            }
            values[i] = scalar;
        }
        var result = new double[count][];
        for (int i = 0; i < count; i++)
        {
            int offset = Long(store,ref start);
            if (Word(store,ref offset) != 0 || Word(store,ref offset) != 0) throw Invalid();
            int size = Word(store,ref offset);
            if (size > 512 || (budget.CffWork -= size) < 0) throw Invalid();
            result[i] = new double[size];
            for (int j = 0; j < size; j++)
            {
                int index = Word(store,ref offset);
                if (index >= n) throw Invalid();
                result[i][j] = values[index];
            }
        }
        return result;
    }

    // Keep comparisons in the region list's F2DOT14 units. Optional variation
    // metadata must never prevent the default outline from being read.
    internal static double[] Coordinates(ReadOnlyMemory<byte> program, int count, string name,
        IReadOnlyDictionary<(string Font,string Tag),double>? variations, out IReadOnlyList<DocumentFontAxis> available)
    {
        available = [];
        var result = new double[count];
        if (program.IsEmpty) return result;
        try
        {
            var fvar = PdfTrueType.SfntTable(program,"fvar"u8,optional:true).Span;
            if (fvar.IsEmpty) return result;
            int at = 0;
            if (Long(fvar,ref at) != 0x10000) throw Invalid();
            int offset = Word(fvar,ref at);
            if (offset < 16 || Word(fvar,ref at) != 2 || Word(fvar,ref at) != count) throw Invalid();
            int step = Word(fvar,ref at);
            if (step < 20 || offset + step*count > fvar.Length) throw Invalid();
            var axes = new List<DocumentFontAxis>(count);
            var tags = new HashSet<string>();
            for (int i = 0; i < count; i++)
            {
                at = offset+i*step;
                var bytes = fvar.Slice(at,4);
                foreach (byte value in bytes) if (value is < 32 or > 126) throw Invalid();
                string tag = System.Text.Encoding.ASCII.GetString(bytes);
                if (!tags.Add(tag)) throw Invalid();
                at += 4;
                double min = Long(fvar,ref at)/65536d, normal = Long(fvar,ref at)/65536d, max = Long(fvar,ref at)/65536d;
                if (min > normal || normal > max) throw Invalid();
                if ((Word(fvar,ref at)&1) == 0 && min < max) axes.Add(new(name,tag,min,normal,max));
                if (variations == null || !variations.TryGetValue((name,tag),out double setting)) continue;
                double v = Math.Clamp(setting,min,max);
                if (v != normal) result[i] = 16384*(v-normal)/(v < normal ? normal-min : max-normal);
            }
            var avar = PdfTrueType.SfntTable(program,"avar"u8,optional:true).Span;
            if (!avar.IsEmpty) Remap(avar,result);
            for (int i = 0; i < count; i++) result[i] = Math.Floor(result[i]+.5);
            available = axes.AsReadOnly();
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException)
        {
            Array.Clear(result);
        }
        return result;
    }

    private static void Remap(ReadOnlySpan<byte> table, double[] coordinates)
    {
        int at = 0;
        if (Long(table,ref at) != 0x10000 || Word(table,ref at) != 0 || Word(table,ref at) != coordinates.Length)
            throw Invalid();
        for (int i = 0; i < coordinates.Length; i++)
        {
            int n = Word(table,ref at);
            if (n == 0) continue;
            if (n < 3) throw Invalid();
            double value = coordinates[i];
            int start = -16385, dest = -16385;
            bool zero = false;
            for (int j = 0; j < n; j++)
            {
                int x = (short)Word(table,ref at), y = (short)Word(table,ref at);
                if (x <= start || y < dest || j == 0 && (x != -16384 || y != -16384)) throw Invalid();
                if (x == 0 && y == 0) zero = true;
                if (value > start && value <= x)
                    coordinates[i] = dest+(value-start)*(y-dest)/(x-start);
                start = x;
                dest = y;
            }
            if (!zero || start != 16384 || dest != 16384) throw Invalid();
        }
    }

    private static int Blend(Span<double> args, int count, double[][]? regions, int index)
    {
        if (regions == null || (uint)index >= regions.Length || count < 1) throw Invalid();
        var scalars = regions[index];
        double number = args[count-1];
        if (number < 1 || number > count || number != (int)number) throw Invalid();
        int n = (int)number, first = count - 1 - n*(scalars.Length+1);
        if (first < 0) throw Invalid();
        int delta = first+n;
        for (int i = first; i < first+n; i++)
            for (int j = 0; j < scalars.Length; j++) args[i] += scalars[j]*args[delta++];
        return first+n;
    }
}
