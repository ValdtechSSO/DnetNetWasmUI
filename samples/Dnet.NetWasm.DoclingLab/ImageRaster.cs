using System;
using Dnet.Photon;

namespace DoclingLab;

// Sample the decoded resource in its own pixel grid, including when a PDF
// placement or its grayscale soft mask has a different resolution.
internal readonly struct ImageRaster(PhotonImage image, bool interpolate)
{
    internal (int Rgb,int Alpha) Sample(double u, double v)
    {
        int width = image.Width, height = image.Height;
        var pixels = image.Pixels;
        if (!interpolate)
        {
            int px = Math.Min(width-1,(int)(u*width)), py = Math.Min(height-1,(int)(v*height));
            int i = (py*width+px)*4;
            return ((pixels[i]<<16) | (pixels[i+1]<<8) | pixels[i+2],pixels[i+3]);
        }
        double x = Math.Clamp(u*width-.5,0,width-1);
        double y = Math.Clamp(v*height-.5,0,height-1);
        int x0 = (int)x, y0 = (int)y;
        int a = (y0*width+x0)*4, b = a+(x0 < width-1 ? 4 : 0);
        int c = a+(y0 < height-1 ? width*4 : 0), d = c+(b-a);
        double tx = x-x0, ty = y-y0;
        // Interpolate premultiplied components to avoid dark transparent edges.
        double wa = (1-tx)*(1-ty)*pixels[a+3], wb = tx*(1-ty)*pixels[b+3];
        double wc = (1-tx)*ty*pixels[c+3], wd = tx*ty*pixels[d+3];
        double alpha = wa+wb+wc+wd;
        if (alpha < .5) return (0,0);
        int rgb = 0;
        for (int i = 0; i < 3; i++)
            rgb = (rgb<<8) | (int)Math.Round((wa*pixels[a+i]+wb*pixels[b+i]+wc*pixels[c+i]+wd*pixels[d+i])/alpha);
        return (rgb,(int)Math.Round(alpha));
    }
}
