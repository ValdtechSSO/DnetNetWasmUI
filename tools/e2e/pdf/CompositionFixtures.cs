using System.Globalization;
using System.Text;

internal static class CompositionFixtures
{
    private static string Stream(string attributes,string ops) =>
        $"<< {attributes} /Length {ops.Length} >>\nstream\n{ops}\nendstream";

    private static byte[] Build(string catalog,string page,params string[] extra)
    {
        string[] objects=[$"<< /Type /Catalog /Pages 2 0 R {catalog} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 180] {page} >>",..extra];
        var pdf=new StringBuilder("%PDF-1.7\n");
        var xref=new StringBuilder($"xref\n0 {objects.Length+1}\n0000000000 65535 f \n");
        for (int i=0;i<objects.Length;i++)
        {
            xref.Append(pdf.Length.ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            pdf.Append($"{i+1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int start=pdf.Length;
        pdf.Append(xref).Append($"trailer\n<< /Size {objects.Length+1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }

    internal static byte[] OrderForm(string inputAttributes="")
    {
        const string validation="AFRange_Validate(true,1,true,99);";
        static string Action(string code) =>
            $"<< /S /JavaScript /JS <{Convert.ToHexString(Encoding.ASCII.GetBytes(code))}> >>";
        static string Field(string name,int y,string value,string actions) =>
            $"<< /Type /Annot /Subtype /Widget /FT /Tx /Rect [20 {y} 210 {y+20}] /P 3 0 R /T ({name}) /V ({value}) {actions} >>";
        return Build("/AcroForm << /Fields [4 0 R 5 0 R 6 0 R 7 0 R] /CO [7 0 R 6 0 R] >>",
            "/Resources << >> /Annots [4 0 R 5 0 R 6 0 R 7 0 R]",
            Field("qty",140,"2",$"/AA << /K {Action("event.value = event.value.trim();")} /V {Action(validation)} >>"),
            Field("price",110,"125.50",inputAttributes),
            Field("invoice",80,"0",$"/Ff 1 /AA << /C << /S /JavaScript /JS 8 0 R >> /F {Action("AFNumber_Format(2,0,0,0,'$',true);")} >>"),
            Field("net",50,"0",$"/Ff 1 /AA << /C {Action("AFSimple_Calculate('PRD',['qty','price']);")} >>"),
            Stream("","event.value = util.printf('%.2f',this.getField('net').value * 1.2);"));
    }

    internal static byte[] Vertical() => Build("", """
        /Contents 4 0 R /Resources << /Font << /V << /Type /Font /Subtype /Type0 /Encoding /Identity-V /ToUnicode 5 0 R
        /DescendantFonts [<< /Subtype /CIDFontType2 /DW 1000 /W2 [1 [-1500 500 880]] >>] >> >> >>
        """,Stream("","BT /V 12 Tf 100 130 Td <00010002> Tj ET"),
        Stream("","2 beginbfchar <0001> <0041> <0002> <0042> endbfchar"));

    internal static byte[] Patterns() => Build("", """
        /Contents 4 0 R /Resources << /Pattern << /Simple 5 0 R /Cells 6 0 R >>
            /Shading << /Net 7 0 R >> /XObject << /Photo 8 0 R >> >>
        """,Stream("", """
        q /Pattern cs /Simple scn 0 0 100 80 re f Q
        q /Pattern cs /Cells scn 100 0 100 80 re f Q
        q 1 0 0 1 10 90 cm /Net sh Q
        q 0 60 -60 0 280 10 cm /Photo Do Q
        """),
        Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /XStep 20 /YStep 20 /BBox [0 0 20 20] /Resources << >>",
            "1 0 0 rg 0 0 10 10 re f"),
        Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /XStep 20 /YStep 20 /BBox [0 0 20 20] /Resources << >>",
            "0 0 1 rg 0 0 15 15 re 4 4 6 6 re f*"),
        Stream("/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 255 0 255 0 1 0 1 0 1]",
            Encoding.Latin1.GetString(new byte[]{0,0,0,255,0,0, 0,80,0,0,255,0, 0,0,80,0,0,255})),
        Stream("/Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /Width 2 /Height 1 /BitsPerComponent 8 /SMask 9 0 R",
            Encoding.Latin1.GetString(new byte[]{0,255,0,255,0,0})),
        Stream("/Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 2 /Height 1 /BitsPerComponent 8",
            Encoding.Latin1.GetString(new byte[]{255,128})));

    internal static byte[] Layers() => Build("", """
        /Contents 4 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >> >>
        /ExtGState << /Blend << /ca 0.6 /CA 0.8 /BM /Multiply >> /Mask << /SMask << /S /Alpha /G 5 0 R >> >> >>
        /XObject << /Tile 6 0 R >> /Shading << /Ramp 7 0 R >> >>
        """,Stream("", """
        q 0.8 0.9 1 rg 0 0 300 180 re f Q
        q BT /F 26 Tf 20 130 Td (BEHIND) Tj ET Q
        q 1 0 0 rg 46 122 42 36 re f Q
        q 1 0 0 1 170 100 cm /Blend gs /Tile Do Q
        q /Mask gs 0 0 1 rg 0 0 100 80 re f Q
        q 120 10 150 45 re W n /Ramp sh Q
        q 0 0 0 RG 3 w 1 J 1 j 20 88 m 90 88 l 100 96 l S Q
        q /Blend gs 0.2 0.1 0.9 rg 0 0 0 RG 0.5 w BT /F 16 Tf 2 Tr 130 72 Td (Outline) Tj ET Q
        """),
        Stream("/Subtype /Form /BBox [0 0 100 80] /Group << /S /Transparency /I true /CS /DeviceRGB >> /Resources << >>",
            "1 g 10 10 40 55 re f"),
        Stream("/Subtype /Form /BBox [0 0 110 70] /Group << /S /Transparency /I true /K true /CS /DeviceRGB >> /Resources << >>",
            "1 0 0 rg 0 0 65 50 re f 0 1 0 rg 30 20 70 40 re f"),
        "<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [120 10 270 10] /Extend [true true] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >>");
}
