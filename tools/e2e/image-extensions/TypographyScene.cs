using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.Typography;

namespace ImageExtensions;

internal static class TypographyScene
{
    internal static byte[] Render(FontFace font)
    {
        var paper = new Rgba(249, 246, 232, 255);
        var ink = new Rgba(19, 53, 56, 255);
        var coral = new Rgba(185, 66, 40, 255);
        var canvas = new DrawingCanvas(640, 360);
        canvas.FillRectangle(0, 0, 640, 360, paper);
        canvas.FillRectangle(36, 34, 24, 3, coral);
        var label = new TextStyle(15, coral) { LetterSpacing = 2.5f };
        canvas.DrawImage(Paragraph.Render("CUADERNO DE VIAJE", 400, label), 72, 26);
        canvas.DrawImage(Paragraph.Render("Nº 07", 100, label,
            new ParagraphOptions { Alignment = TextAlignment.Right }), 504, 26);
        var title = new TextStyle(65, ink) { Font = font, LetterSpacing = -1 };
        TextRun[] heading = [new("Café de montaña", title),
            new("  01", label with { BaselineShift = 30, LetterSpacing = 0 })];
        canvas.DrawImage(Paragraph.Render(heading, 568), 34, 55);
        var body = new TextStyle(24, ink) { Font = font, WordSpacing = 1 };
        TextRun[] paragraph = [
            new("A las siete", body with { Colour = coral, Underline = true }),
            new(" de la mañana, la niebla todavía cubría el valle. En la terraza, entre los pinos, el primer café del día sabía a leña y a naranja.", body)
        ];
        canvas.DrawImage(Paragraph.Render(paragraph, 546, new ParagraphOptions
        {
            Alignment = TextAlignment.Justify, LineGap = 4, MaxLines = 4, Ellipsis = true
        }), 36, 152);
        canvas.FillRectangle(36, 296, 568, 1, new Rgba(167, 182, 170, 255));
        canvas.DrawImage(Paragraph.Render("SIERRA NEVADA     /     2.100 M", 568, label with { FontSize = 14, Colour = ink }),
            36, 310);
        return canvas.Snapshot().Pixels.ToArray();
    }
}
