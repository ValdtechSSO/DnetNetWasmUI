using System.IO.Compression;
using System.Text;
using System.Xml;
using Dnet.Image;
using Dnet.Image.Pdf;
using Dnet.Image.Vector;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImageAddonTests
{
    private static byte[] Pixel(RgbaImage image, int x, int y) =>
        image.Pixels.Slice(4 * (y * image.Width + x), 4).ToArray();

    [Fact]
    public void Svg_viewbox_and_inherited_styles_survive_normalization()
    {
        var scene = SvgDocument.Parse("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100px" height="50" viewBox="1 2 10 10">
              <g transform="translate(1 2) scale(2)" fill="#abc" fill-rule="evenodd">
                <path d="M0 0H5V5H0Z M1 1H4V4H1Z"/>
                <rect x="2" y="2" width="1" height="1" style="fill:#ab1020;fill-opacity:0.5"/>
              </g>
            </svg>
            """);
        var image = scene.Render();
        Assert.Equal(0, Pixel(image, 24, 1)[3]);
        Assert.Equal(new byte[] { 170, 187, 204, 255 }, Pixel(image, 26, 1));
        Assert.Equal(0, Pixel(image, 40, 15)[3]);
        Assert.Equal(new byte[] { 171, 16, 32, 128 }, Pixel(image, 50, 25));
        Assert.Equal(image.Pixels.ToArray(), SvgDocument.Parse(scene.ToSvg()).Render().Pixels.ToArray());
    }

    [Fact]
    public void Svg_shapes_roundtrip_at_another_resolution()
    {
        var scene = SvgDocument.Parse("""
            <svg viewBox="0 0 64 48">
            <g stroke="red" stroke-width="2" fill="none" transform="rotate(15 32 24)">
              <polyline points="0,0 6,12 16,3"/>
              <ellipse cx="22" cy="12" rx="8" ry="3"/>
              <line x2="64" y2="48"/>
              <path d="M10 10 Q28 5 38 27 T58 40"/>
            </g>
            <polygon points="5,30 15,28 18,34" fill="#abc9"/>
            <circle cx="32" cy="24" r="6" fill="blue"/>
            </svg>
            """);
        var image = scene.Render(128, 96);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(image, 64, 48));
        Assert.Equal(image.Pixels.ToArray(), SvgDocument.Parse(scene.ToSvg()).Render(128, 96).Pixels.ToArray());
    }

    [Fact]
    public void Svg_from_image_keeps_a_snapshot_and_paths_remain_editable()
    {
        var source = new RgbaImage([1, 2, 3, 255, 4, 5, 6, 128], 2, 1);
        var scene = SvgDocument.FromImage(source);
        Channels.Invert(source);
        scene.AddPath("M0 0H1V1H0Z", new Rgba(11, 12, 13, 255));
        string svg = scene.ToSvg();
        Assert.Contains("data:image/png;base64,", svg);
        Assert.Contains("<path", svg);
        var image = SvgDocument.Parse(svg).Render();
        Assert.Equal(new byte[] { 11, 12, 13, 255, 4, 5, 6, 128 }, image.Pixels.ToArray());
        var hidden = new RgbaImage([1, 2, 3, 0], 1, 1);
        var copy = SvgDocument.Parse(SvgDocument.FromImage(hidden).ToSvg()).Render();
        Assert.Equal(hidden.Pixels.ToArray(), copy.Pixels.ToArray());
    }

    [Theory]
    [InlineData("<script/>")]
    [InlineData("<use href='http://example.org/a.svg'/>")]
    [InlineData("<image width='1' height='1' href='file:///a'/>")]
    [InlineData("<g onclick='alert(1)'/>")]
    [InlineData("<g style='fill:url(#id)'/>")]
    [InlineData("<g style='background:url(https://example.org)'/>")]
    public void Svg_rejects_unsupported_or_active_content(string content) =>
        Assert.Throws<NotSupportedException>(() => SvgDocument.Parse("<svg viewBox='0 0 1 1'>" + content + "</svg>"));

    [Fact]
    public void Svg_rejects_dtd_invalid_dimensions_and_unsafe_paths()
    {
        Assert.Throws<XmlException>(() => SvgDocument.Parse("<!DOCTYPE svg [<!ENTITY x 'test'>]><svg/>"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgDocument(4096, 4097));
        Assert.Throws<FormatException>(() => SvgDocument.Parse("<svg viewBox='0 0 NaN 12'/>"));
        Assert.Throws<FormatException>(() => new SvgDocument(1, 1).AddPath("M0 0\" onclick=\"x", null));
    }

    [Fact]
    public void Pdf_preserves_rgb_alpha_dimensions_and_every_cross_reference()
    {
        var image = new RgbaImage([1, 2, 3, 0, 4, 5, 6, 128], 2, 1);
        var doc = new PdfDocument();
        doc.AddPage(image, 36);
        Channels.Invert(image);
        doc.AddPage(new RgbaImage([2, 3, 4, 255], 1, 1), new PdfPageSize(120, 80, 10));
        Assert.Equal(2, doc.PageCount);
        var bytes = doc.Encode();
        using var output = new MemoryStream();
        doc.Save(output);
        Assert.True(output.CanWrite);
        Assert.Equal(bytes, output.ToArray());
        var text = Encoding.Latin1.GetString(bytes);
        Assert.Contains("/MediaBox [0 0 4 2]", text);
        Assert.Contains("60 0 0 60 30 10 cm", text);
        Assert.Contains("/Count 2", text);
        Assert.Equal(1, text.Split("/SMask").Length - 1);
        int xref = int.Parse(text.Split("startxref\n")[1].Split('\n')[0]);
        string[] lines = text[xref..].Split('\n');
        Assert.Equal("xref", lines[0]);
        int count = int.Parse(lines[1].Split(' ')[1]);
        for (int i = 1; i < count; i++)
            Assert.StartsWith($"{i} 0 obj\n", text[int.Parse(lines[i + 2][..10])..]);

        byte[] Plane(string colour)
        {
            int offset = text.IndexOf("stream\n", text.IndexOf(colour, StringComparison.Ordinal), StringComparison.Ordinal) + 7;
            using var stream = new MemoryStream(bytes, offset, bytes.Length - offset);
            using var zlib = new ZLibStream(stream, CompressionMode.Decompress);
            using var raw = new MemoryStream();
            zlib.CopyTo(raw);
            return raw.ToArray();
        }
        Assert.Equal(new byte[] { 0, 128 }, Plane("/DeviceGray"));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6 }, Plane("/DeviceRGB"));
    }

    [Fact]
    public void Pdf_checks_page_geometry_and_stream_origin()
    {
        var doc = new PdfDocument();
        var image = new RgbaImage([1, 2, 3, 255], 1, 1);
        Assert.Throws<InvalidOperationException>(() => doc.Encode());
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddPage(image, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.AddPage(image, new PdfPageSize(5, 5, 3)));
        doc.AddPage(image, PdfPageSize.Letter);
        using var output = new MemoryStream { Position = 2 };
        Assert.Throws<ArgumentException>(() => doc.Save(output));
        Assert.DoesNotContain("/SMask", Encoding.ASCII.GetString(doc.Encode()));
    }
}
