using System.Text.Json;

namespace Dnet.Docling;

// Cell geometry stays in the zero-height coordinate frame used by PdfText.
// Visit the newest cell first, then any older cells that extend into its gaps.
internal sealed class PdfTile(double stepX,double stepY,double left,double bottom,double right,double top,
    List<DocumentShape> shapes,List<DocumentClip> clips)
{
    internal (double X,double Y,double Left,double Bottom,double Right,double Top) Geometry =>
        (stepX,stepY,left,bottom,right,top);
    internal IReadOnlyList<DocumentShape> Shapes => shapes;
    internal IReadOnlyList<DocumentClip> Clips => clips;

    internal bool Valid()
    {
        if (shapes.Count is 0 or > 128 || clips.Count > 32 || !(right > left && top > bottom &&
            stepX > 0 && stepY > 0 && right-left <= 4*stepX && top-bottom <= 4*stepY)) return false;
        int work = 0;
        for (int i = 0; i < clips.Count; i++)
            if (clips[i].Parent < 0 || clips[i].Parent > i) return false;
        foreach (var s in shapes)
        {
            int id = s.Paint?.Clip ?? 0;
            if (id < 0 || id > clips.Count || s.StrokeWidth < 0 || s.HasGradient) return false;
            work += s.Path?.Segments.Count ?? 1;
            for (; id != 0; id = clips[id-1].Parent) work += clips[id-1].Path.Segments.Count;
            if (work*Math.Ceiling((right-left)/stepX)*Math.Ceiling((top-bottom)/stepY) > 512) return false;
        }
        return true;
    }

    internal int? Sample(double x,double y,out double alpha)
    {
        x -= stepX*Math.Floor((x-left)/stepX);
        y -= stepY*Math.Floor((y-bottom)/stepY);
        alpha = 0;
        if (!(x >= left && x < right && y >= bottom && y < top)) return null;
        double red = 0, green = 0, blue = 0;
        for (int j = 0; j < 4 && y+j*stepY < top; j++)
        for (int i = 0; i < 4 && x+i*stepX < right; i++)
        {
            double u = x+i*stepX, v = -y-j*stepY;
            int lastOrder = -1;
            for (int k = shapes.Count-1; k >= 0; k--)
            {
                var s = shapes[k];
                if (s.Paint?.Order == lastOrder || !Covers(s,u,v)) continue;
                int id = s.Paint?.Clip ?? 0;
                while (id != 0 && Inside(clips[id-1].Path,u,v)) id = clips[id-1].Parent;
                if (id != 0) continue;
                lastOrder = s.Paint?.Order ?? -1;
                double weight = (1-alpha)*(s.Paint?.Opacity ?? 1);
                red += weight*(s.Rgb>>16);
                green += weight*((s.Rgb>>8)&255);
                blue += weight*(s.Rgb&255);
                alpha += weight;
                if (alpha >= 1) return Pack(red,green,blue);
            }
        }
        return alpha == 0 ? null : Pack(red/alpha,green/alpha,blue/alpha);

        static int Pack(double r,double g,double b) =>
            ((int)Math.Round(r)<<16)|((int)Math.Round(g)<<8)|(int)Math.Round(b);
    }

    private static bool Covers(DocumentShape s,double x,double y)
    {
        if (s.Filled)
        {
            if (x < Math.Min(s.X1,s.X2) || x >= Math.Max(s.X1,s.X2) ||
                y <= Math.Min(s.Y1,s.Y2) || y > Math.Max(s.Y1,s.Y2)) return false;
            return s.Path == null || Inside(s.Path,x,y);
        }
        double dx = s.X2-s.X1, dy = s.Y2-s.Y1, length = dx*dx+dy*dy;
        double dot = (x-s.X1)*dx+(y-s.Y1)*dy;
        if (length == 0 || dot < 0 || dot > length) return false;
        double cross = (x-s.X1)*dy-(y-s.Y1)*dx;
        return 4*cross*cross <= s.StrokeWidth*s.StrokeWidth*length;
    }

    private static bool Inside(DocumentPath path,double x,double y)
    {
        int winding = 0;
        for (int i = 0; i < path.Segments.Count; i++)
        {
            var (x1,y1,x2,y2) = path.Segments[i];
            if ((y1 < y) == (y2 < y)) continue;
            if (x < x1+(x2-x1)*(y-y1)/(y2-y1)) winding += y2 > y1 ? 1 : -1;
        }
        return path.EvenOdd ? (winding&1) != 0 : winding != 0;
    }

    internal void Write(Utf8JsonWriter w)
    {
        w.WriteStartObject();
        w.WriteStartArray("cell");
        foreach (var value in new[] { stepX,stepY,left,bottom,right,top }) w.WriteNumberValue(value);
        w.WriteEndArray();
        w.WriteStartArray("clips");
        foreach (var clip in clips)
        {
            w.WriteStartArray();
            w.WriteNumberValue(clip.Parent);
            DoclingJson.WritePath(w,clip.Path);
            w.WriteEndArray();
        }
        w.WriteEndArray();
        w.WriteStartArray("marks");
        foreach (var s in shapes)
        {
            w.WriteStartArray();
            w.WriteNumberValue(s.X1); w.WriteNumberValue(s.Y1);
            w.WriteNumberValue(s.X2); w.WriteNumberValue(s.Y2);
            w.WriteNumberValue(s.Rgb); w.WriteNumberValue(s.StrokeWidth);
            w.WriteBooleanValue(s.Filled); w.WriteNumberValue(s.Paint?.Clip ?? 0);
            if (s.Path != null) DoclingJson.WritePath(w,s.Path);
            if (s.Paint is { } paint)
            {
                if (s.Path == null) w.WriteNullValue();
                w.WriteNumberValue(paint.Opacity);
                w.WriteNumberValue(paint.Order);
            }
            w.WriteEndArray();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    internal static PdfTile Read(JsonElement data,ref int budget)
    {
        static InvalidDataException Invalid() => new("Invalid PDF tile.");
        static double N(JsonElement a,int i) => double.IsFinite(a[i].GetDouble()) ? a[i].GetDouble() : throw Invalid();
        if (!data.TryGetProperty("cell",out var cell) || cell.GetArrayLength() != 6 ||
            !data.TryGetProperty("clips",out var paths) || paths.GetArrayLength() > 32 ||
            !data.TryGetProperty("marks",out var marks) || marks.GetArrayLength() is 0 or > 128 ||
            (budget -= marks.GetArrayLength()) < 0) throw Invalid();
        var clips = new List<DocumentClip>();
        foreach (var pair in paths.EnumerateArray())
        {
            if (pair.GetArrayLength() != 2) throw Invalid();
            clips.Add(new(DoclingJson.ReadPath(pair[1],ref budget),pair[0].GetInt32()));
        }
        var shapes = new List<DocumentShape>();
        foreach (var m in marks.EnumerateArray())
        {
            if (m.GetArrayLength() is not (8 or 9 or 11)) throw Invalid();
            double opacity = m.GetArrayLength() == 11 ? N(m,9) : 1;
            int order = m.GetArrayLength() == 11 ? m[10].GetInt32() : shapes.Count+1;
            if (opacity is < 0 or > 1 || order < 0) throw Invalid();
            shapes.Add(new(N(m,0),N(m,1),N(m,2),N(m,3),m[4].GetInt32()&0xffffff,N(m,5),m[6].GetBoolean())
            {
                Paint = new(order,opacity,"Normal",m[7].GetInt32()),
                Path = m.GetArrayLength() >= 9 && m[8].ValueKind != JsonValueKind.Null ? DoclingJson.ReadPath(m[8],ref budget) : null
            });
        }
        var result = new PdfTile(N(cell,0),N(cell,1),N(cell,2),N(cell,3),N(cell,4),N(cell,5),shapes,clips);
        return result.Valid() ? result : throw Invalid();
    }
}
