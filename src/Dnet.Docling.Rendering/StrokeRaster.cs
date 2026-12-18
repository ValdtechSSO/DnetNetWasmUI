using System;

namespace Dnet.Docling;

// Collect a stroke's coverage before compositing. Shared vertices must not
// darken where two segments of the same translucent path meet.
internal sealed class StrokeRaster(int width, int height, double scale, Action<int> spend, Action<int,int,int> blend,
    int originX, int originY, byte[] coverage)
{
    // One zeroed byte per pixel. Finish clears what it composites.
    internal byte[] Coverage => coverage;
    private readonly int[] first = new int[height], last = new int[height];
    private int top = int.MaxValue, bottom;
    private double radius;
    private int color;

    public void Begin(double pen, int rgb)
    {
        radius = Math.Clamp(pen*scale/2,.5,64);
        color = rgb;
    }

    public void Line(double x1, double y1, double x2, double y2)
    {
        x1 = x1 * scale - originX;
        y1 = y1 * scale - originY;
        x2 = x2 * scale - originX;
        y2 = y2 * scale - originY;
        if (!double.IsFinite(x1+y1+x2+y2)) return;
        double dx = x2-x1, dy = y2-y1, length = dx*dx+dy*dy;
        if (!double.IsFinite(length) || length == 0) return;
        double band = radius+.5;
        int yStart = (int)Math.Clamp(Math.Floor(Math.Min(y1,y2)-band),0,height);
        int yEnd = (int)Math.Clamp(Math.Ceiling(Math.Max(y1,y2)+band),0,height);
        spend(1+yEnd-yStart);
        for (int y = yStart; y < yEnd; y++)
        {
            // Restrict work to the part of this segment near the scan line.
            double v = y+.5-y1;
            double low = dy == 0 ? 0 : Math.Clamp((v-band)/dy,0,1);
            double high = dy == 0 ? 1 : Math.Clamp((v+band)/dy,0,1);
            int left = (int)Math.Clamp(Math.Floor(x1 + Math.Min(dx*low,dx*high)-band),0,width);
            int right = (int)Math.Clamp(Math.Ceiling(x1 + Math.Max(dx*low,dx*high)+band),0,width);
            if (left >= right) continue;
            spend(right-left);
            for (int x = left; x < right; x++)
            {
                double u = x+.5-x1;
                double t = Math.Clamp((u*dx+v*dy)/length,0,1);
                double a = u-t*dx, b = v-t*dy;
                double distance = Math.Sqrt(a*a+b*b);
                double amount = Math.Clamp(band-distance,0,1)-Math.Clamp(.5-radius-distance,0,1);
                int at = y*width+x;
                coverage[at] = (byte)Math.Max(coverage[at],Math.Round(255*amount));
            }
            top = Math.Min(top,y);
            bottom = Math.Max(bottom,y+1);
            first[y] = last[y] == 0 ? left : Math.Min(first[y],left);
            last[y] = Math.Max(last[y],right);
        }
    }

    public void Finish()
    {
        for (int y = top; y < bottom; y++)
        {
            if (last[y] == 0) continue;
            spend(last[y]-first[y]);
            for (int x = first[y]; x < last[y]; x++)
            {
                int at = y*width+x;
                if (coverage[at] != 0) blend(at*4,color,coverage[at]);
                coverage[at] = 0;
            }
            last[y] = 0;
        }
        top = height;
        bottom = 0;
    }
}
