using System.Runtime.InteropServices;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;

#if DNET_NATIVE_GPU
namespace Dnet.Image.Gpu.Native;
#else
namespace Dnet.Image.Gpu;
#endif

// All offsets are 32-bit words. Each shape stores its inverse map, winding rule, stroke and edge pairs.
// The compute shader tests coverage directly, including each intersecting clip.
internal static class ScenePacket
{
    internal static byte[] Encode(Command command)
    {
        var words = new List<int>();
        void Number(double n)
        {
            if (!float.IsFinite((float)n)) throw new InvalidOperationException("Geometry exceeds GPU precision.");
            words.Add(BitConverter.SingleToInt32Bits((float)n));
        }
        void Map(SceneTransform matrix)
        {
            var m = matrix.Inverse();
            Number(m.A); Number(m.B); Number(m.C); Number(m.D); Number(m.E); Number(m.F);
        }
        void Edges(Geometry g, double stroke)
        {
            Map(g.Matrix);
            words.Add(g.Rule == FillRule.NonZero ? 0 : 1);
            Number(stroke / 2);
            int start = words.Count;
            words.Add(0);
            foreach (var points in g.Contours)
            {
                for (int i = 1; i <= points.Count; i++)
                {
                    if (i == points.Count && stroke > 0) break;
                    var a = points[i-1];
                    var b = points[i % points.Count];
                    if (a == b) continue;
                    Number(a.X); Number(a.Y); Number(b.X); Number(b.Y);
                }
            }
            words[start] = (words.Count - start - 1) / 4;
            if (words[start] > 4096) throw new InvalidOperationException("GPU path exceeds 4096 edges.");
        }
        words.Add(0); // paint offset
        words.Add(command.Clips.Length);
        // Reject pixels outside the transformed bounds before testing edges at 16 sample positions.
        double left = double.PositiveInfinity, top = left, right = double.NegativeInfinity, bottom = right;
        var matrix = command.Geometry.Matrix;
        foreach (var contour in command.Geometry.Contours)
            foreach (var p in contour)
            {
                var point = matrix.Map(p.X, p.Y);
                left = Math.Min(left, point.X); top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X); bottom = Math.Max(bottom, point.Y);
            }
        double rx = (Math.Abs(matrix.A) + Math.Abs(matrix.C)) * command.Stroke / 2;
        double ry = (Math.Abs(matrix.B) + Math.Abs(matrix.D)) * command.Stroke / 2;
        Number(Math.Floor(left - rx)); Number(Math.Floor(top - ry));
        Number(Math.Ceiling(right + rx)); Number(Math.Ceiling(bottom + ry));
        Edges(command.Geometry, command.Stroke);
        foreach (var clip in command.Clips) Edges(clip, 0);
        words[0] = words.Count;
        if (command.Image is { } image)
        {
            words.Add(3); words.Add(image.Width); words.Add(image.Height);
            var result = new byte[words.Count * 4 + image.Pixels.Length];
            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(words)).CopyTo(result);
            image.Pixels.CopyTo(result.AsSpan(words.Count * 4));
            return result;
        }
        var paint = command.Paint!;
        words.Add((int)paint.Type);
        Map(paint.Matrix);
        Number(paint.X); Number(paint.Y); Number(paint.U); Number(paint.V);
        words.Add(paint.Stops.Length);
        foreach (var stop in paint.Stops)
        {
            Number(stop.Offset);
            var c = stop.Colour;
            words.Add(c.Red | c.Green << 8 | c.Blue << 16 | c.Alpha << 24);
        }
        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(words)).ToArray();
    }
}
