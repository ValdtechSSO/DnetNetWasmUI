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

    // PDF embedding supplies no design-space coordinates. Evaluate each axis
    // at its normalized default (zero), retaining constant regions.
    private double[][] ReadRegions(int pos)
    {
        int length = Word(data.Span,ref pos);
        var store = length == 65535 ? data.Span[pos..] : data.Span.Slice(pos,length);
        int start = 0;
        if (Word(store,ref start) != 1) throw Invalid();
        int at = Long(store,ref start), count = Word(store,ref start);
        int axes = Word(store,ref at), n = Word(store,ref at);
        if (axes is < 1 or > 64 || n > 16384 || count > 4096 ||
            (budget.CffWork -= n*axes + count) < 0) throw Invalid();
        var values = new double[n];
        for (int i = 0; i < n; i++)
        {
            double scalar = 1;
            for (int j = 0; j < axes; j++)
            {
                int lo = (short)Word(store,ref at), peak = (short)Word(store,ref at), hi = (short)Word(store,ref at);
                if (lo > peak || peak > hi || lo < -16384 || hi > 16384) throw Invalid();
                if (peak == 0 || lo < 0 && hi > 0) continue;
                // The default is outside the nonzero part of a single-sided region.
                scalar = 0;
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
