namespace Dnet.Image.Typography;

/// <summary>Horizontal alignment of paragraph lines.</summary>
public enum TextAlignment
{
    /// <summary>Align ink with the left edge.</summary>
    Left,
    /// <summary>Centre the ink horizontally.</summary>
    Center,
    /// <summary>Align ink with the right edge.</summary>
    Right,
    /// <summary>Distribute spare width over spaces in automatically wrapped lines.</summary>
    Justify,
    /// <summary>Align with the leading edge of the paragraph.</summary>
    Start,
    /// <summary>Align with the trailing edge of the paragraph.</summary>
    End
}

/// <summary>Measure and render multiline text on transparent backgrounds.</summary>
public static partial class Paragraph
{
    /// <summary>Render explicit line breaks at a fixed width. Lines are clipped to the width before ink alignment. Blank lines retain their height.</summary>
    public static RgbaImage Render(string text, int width, float fontSize, Rgba colour,
        TextAlignment alignment = TextAlignment.Left, int lineGap = 0)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegative(lineGap);
        if (!float.IsFinite(fontSize) || fontSize <= 0 || fontSize > 4096)
            throw new ArgumentOutOfRangeException(nameof(fontSize));
        if (alignment is < TextAlignment.Left or > TextAlignment.End)
            throw new ArgumentOutOfRangeException(nameof(alignment));

        if (alignment is TextAlignment.Start or TextAlignment.End)
            return Render(text, width, new TextStyle(fontSize, colour),
                new ParagraphOptions { Alignment = alignment, LineGap = lineGap, Wrap = TextWrap.None });

        int lineHeight = (int)Math.Ceiling(fontSize * 1.25);
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int height = checked(lineHeight * lines.Length + lineGap * (lines.Length - 1));
        var result = new byte[checked(width * height * 4)];
        for (int index = 0; index < lines.Length; index++)
        {
            if (lines[index].Length == 0) continue;
            var line = RgbaImage.TakeOwnership(new byte[checked(width * lineHeight * 4)], width, lineHeight);
            Text.DrawText(line, lines[index], 0, (int)(fontSize / 8), fontSize);
            var mask = line.Pixels;
            int left = width, right = -1;
            for (int p = 3; p < mask.Length; p += 4)
            {
                if (mask[p] == 0) continue;
                int x = (p / 4) % width;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
            }
            if (right < left) continue;
            int extra = width - (right - left + 1);
            int offset = alignment switch
            {
                TextAlignment.Left or TextAlignment.Justify => 0,
                TextAlignment.Center => extra / 2,
                TextAlignment.Right => extra,
                _ => throw new ArgumentOutOfRangeException(nameof(alignment))
            };
            int top = index * lineHeight + index * lineGap;
            for (int y = 0; y < lineHeight; y++)
            for (int x = left; x <= right; x++)
            {
                byte alpha = (byte)((mask[(y * width + x) * 4 + 3] * colour.Alpha + 127) / 255);
                if (alpha == 0) continue;
                int dest = ((top + y) * width + offset + x - left) * 4;
                result[dest] = colour.Red;
                result[dest + 1] = colour.Green;
                result[dest + 2] = colour.Blue;
                result[dest + 3] = alpha;
            }
        }
        return RgbaImage.TakeOwnership(result, width, height);
    }
}
