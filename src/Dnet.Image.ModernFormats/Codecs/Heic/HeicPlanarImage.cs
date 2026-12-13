// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeicPlanarImage : HeifPlanarImage
{
    public const int BandOverlap = 2;

    private readonly Av1Plane?[] _planes = new Av1Plane?[3];
    private readonly int[] _rowOrigins = new int[3];
    private HevcPicture? _picture;

    private HeicPlanarImage(in HeifBitstreamFormat format, int width, int height)
    {
        Format = format;
        Width = width;
        Height = height;
    }

    public override HeifBitstreamFormat Format { get; }

    public override int Width { get; }

    public override int Height { get; }

    public static HeicPlanarImage FromPicture(AllocationScope scope, HevcPicture picture, in HeifBitstreamFormat format)
    {
        // A picture decoded for a window holds its first rows only
        var sps = picture.Sps;
        var height = Math.Min(sps.OutputHeight, picture.DecodedHeight - sps.OutputTop);
        if (sps.OutputLeft is 0 && sps.OutputTop is 0)
            return new HeicPlanarImage(format, sps.OutputWidth, height) { _picture = picture };

        try
        {
            var image = Create(scope, format, sps.OutputWidth, height);
            image.CopyPicture(picture, 0, 0);
            return image;
        }
        finally
        {
            picture.Release();
        }
    }

    public static HeicPlanarImage Create(AllocationScope scope, in HeifBitstreamFormat format, int width, int height)
    {
        var image = new HeicPlanarImage(format, width, height);
        try
        {
            for (var plane = 0; plane < format.PlaneCount; plane++)
            {
                var subX = plane > 0 ? format.SubsamplingX : 0;
                var subY = plane > 0 ? format.SubsamplingY : 0;
                image._planes[plane] = Av1Plane.Create(scope, (width + subX) >> subX, (height + subY) >> subY, alignment: 1);
            }
        }
        catch
        {
            image.Dispose();
            throw;
        }

        return image;
    }

    public static HeicPlanarImage CreateBand(AllocationScope scope, in HeifBitstreamFormat format, int width, int height, int tileHeight)
    {
        var image = new HeicPlanarImage(format, width, height);
        try
        {
            for (var plane = 0; plane < format.PlaneCount; plane++)
            {
                var subX = plane > 0 ? format.SubsamplingX : 0;
                var subY = plane > 0 ? format.SubsamplingY : 0;
                image._planes[plane] = Av1Plane.Create(scope, (width + subX) >> subX, BandOverlap + ((tileHeight + subY) >> subY), alignment: 1);
                image._rowOrigins[plane] = -BandOverlap;
            }
        }
        catch
        {
            image.Dispose();
            throw;
        }

        return image;
    }

    public void BeginTileRow(int top)
    {
        for (var plane = 0; plane < PlaneCount; plane++)
        {
            var subY = plane > 0 ? Format.SubsamplingY : 0;
            var target = GetPlane(plane);
            for (var row = 0; row < BandOverlap; row++)
            {
                target.GetRow(target.Height - BandOverlap + row).CopyTo(target.GetRow(row));
            }

            _rowOrigins[plane] = (top >> subY) - BandOverlap;
        }
    }

    public void CopyPicture(HevcPicture picture, int x, int y)
    {
        var sps = picture.Sps;
        for (var plane = 0; plane < picture.PlaneCount; plane++)
        {
            var subX = plane > 0 ? Format.SubsamplingX : 0;
            var subY = plane > 0 ? Format.SubsamplingY : 0;
            var source = picture.GetPlane(plane);
            var target = GetPlane(plane);
            var left = sps.OutputLeft >> subX;
            var top = sps.OutputTop >> subY;
            var width = (sps.OutputWidth + subX) >> subX;
            var height = Math.Min((sps.OutputHeight + subY) >> subY, (picture.DecodedHeight - sps.OutputTop + subY) >> subY);
            for (var row = 0; row < height; row++)
            {
                source.Samples.Slice(((top + row) * source.Stride) + left, width).CopyTo(target.Samples[((((y >> subY) - _rowOrigins[plane] + row) * target.Stride) + (x >> subX))..]);
            }
        }
    }

    public override Av1Plane GetPlane(int plane) => _picture?.GetPlane(plane) ?? _planes[plane] ?? throw new ObjectDisposedException(nameof(HeicPlanarImage));

    public override Span<ushort> GetRow(int plane, int y) => GetPlane(plane).GetRow(y - _rowOrigins[plane]);

    protected override void Dispose(bool disposing)
    {
        if (!disposing)
            return;

        _picture?.Release();
        _picture = null;
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i]?.Dispose();
            _planes[i] = null;
        }
    }
}
