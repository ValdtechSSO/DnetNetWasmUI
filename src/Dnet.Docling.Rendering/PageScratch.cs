namespace Dnet.Docling;

// Working arrays of the page renderer: clip masks, group layers, shapes and soft masks.
// A cache keeps the arrays of its latest render for the next page, which usually has the
// same size. Without a cache they last for one render. Not safe for concurrent renders.
internal sealed class PageScratch(long budget)
{
    // Bounds the search however many groups a crafted page opens.
    private const int MaxKept = 32;

    // Returned arrays with the render that returned them, oldest first.
    private readonly List<(byte[] Array, int Render)> free = [];
    private long kept;
    private int render;

    internal byte[] Rent(int length, bool clear)
    {
        for (int i = free.Count-1; i >= 0; i--)
        {
            var array = free[i].Array;
            if (array.Length != length) continue;
            free.RemoveAt(i);
            kept -= length;
            if (clear) Array.Clear(array);
            return array;
        }
        return new byte[length];
    }

    // The caller must hold the only reference.
    internal void Return(byte[]? array)
    {
        if (array == null || array.Length > budget) return;
        free.Add((array,render));
        kept += array.Length;
        while (kept > budget || free.Count > MaxKept) Drop(0);
    }

    // Arrays that the finished render did not use belong to an earlier page size.
    internal void EndRender()
    {
        for (int i = free.Count-1; i >= 0; i--)
            if (free[i].Render != render) Drop(i);
        render++;
    }

    private void Drop(int index)
    {
        kept -= free[index].Array.Length;
        free.RemoveAt(index);
    }
}
