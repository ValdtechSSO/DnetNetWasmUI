// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct HeifGridWindow(int FirstColumn, int FirstRow, int ColumnEnd, int RowEnd)
{
    public const int Margin = 2;

    public static HeifGridWindow All(HeifCodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new HeifGridWindow(0, 0, image.Columns, image.Rows);
    }

    public static HeifGridWindow Create(HeifCodedImage image, Rectangle area)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!image.IsGrid)
            return All(image);

        var tile = image.TileSize;
        var x0 = Math.Max(0, area.X - Margin);
        var y0 = Math.Max(0, area.Y - Margin);
        var x1 = Math.Min(image.Size.Width, area.Right + Margin);
        var y1 = Math.Min(image.Size.Height, area.Bottom + Margin);
        return new HeifGridWindow(x0 / tile.Width, y0 / tile.Height, ((x1 - 1) / tile.Width) + 1, ((y1 - 1) / tile.Height) + 1);
    }

    public int Columns => ColumnEnd - FirstColumn;

    public int Rows => RowEnd - FirstRow;

    public bool IsAll(HeifCodedImage image) => this == All(image);

    public int[] GetTiles(HeifCodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var tiles = new int[Columns * Rows];
        var i = 0;
        for (var row = FirstRow; row < RowEnd; row++)
        {
            for (var column = FirstColumn; column < ColumnEnd; column++)
            {
                tiles[i++] = (row * image.Columns) + column;
            }
        }

        return tiles;
    }

    public int GetX(HeifCodedImage image) => FirstColumn * image.TileSize.Width;

    public int GetY(HeifCodedImage image) => FirstRow * image.TileSize.Height;

    public Size GetCodedSize(HeifCodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new Size(
            Math.Min(image.Size.Width, ColumnEnd * image.TileSize.Width) - GetX(image),
            Math.Min(image.Size.Height, RowEnd * image.TileSize.Height) - GetY(image));
    }

    public Rectangle ToPlanes(HeifCodedImage image, Rectangle area) => new(area.X - GetX(image), area.Y - GetY(image), area.Width, area.Height);
}
