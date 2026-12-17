using System.Globalization;
using System.Text;

internal static class CompositionFixtures
{
    private static string Stream(string attributes,string ops) =>
        $"<< {attributes} /Length {ops.Length} >>\nstream\n{ops}\nendstream";

    private static byte[] Build(string catalog,string page,params string[] extra)
        => BuildPage(300,catalog,page,extra);

    private static byte[] BuildPage(int width,string catalog,string page,params string[] extra)
    {
        string[] objects=[$"<< /Type /Catalog /Pages 2 0 R {catalog} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} 180] {page} >>",..extra];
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

    internal const string LibraryScript="""
        let opened = 0;
        this.exported = 0;
        function sendPage(doc) {
            if (doc.getField('private') !== null) throw new Error();
            const code = doc.getField('number').valueAsString;
            const path = code + '-' + opened + '-' + (++doc.exported) + '.pdf';
            exportPage(doc, {nStart:doc.pageNum,nEnd:doc.pageNum,cPath:path});
        }
        """;
    internal const string PageScript="if (event.type==='Page' && event.name==='Open' && event.target===this) ++opened;";
    internal const string ButtonScript="if (event.type==='Field' && event.name==='Mouse Up' && event.target.name==='order.save') sendPage(this);";
    internal const string CloseScript="if (event.type==='Page' && event.name==='Close' && this.exported===2) saveCopy(this,'batch.pdf');";

    internal static byte[] ActionSequence(string attributes="",bool usePrimary=true)
    {
        static string Action(string code) =>
            $"<< /S /JavaScript /JS <{Convert.ToHexString(Encoding.ASCII.GetBytes(code))}> >>";
        string primary=usePrimary ? "/A "+Action(ButtonScript) : "/AA << /U "+Action(ButtonScript)+" >>";
        return Build("/Names << /JavaScript << /Names [(Setup) << /S /JavaScript /JS 9 0 R >>] >> >> "+
            "/AcroForm << /Fields [4 0 R 5 0 R 8 0 R] >>",
            $"/Contents 7 0 R /Resources << >> /Annots [6 0 R] /AA << /O {Action(PageScript)} /C {Action(CloseScript)} >>",
            $"<< /FT /Tx /T (number) /V (A17) {attributes} >>",
            "<< /T (order) /Kids [6 0 R] >>",
            $"<< /Subtype /Widget /Parent 5 0 R /FT /Btn /Ff 65536 /T (save) /Rect [20 25 80 75] {primary} >>",
            Stream("","0.1 0.6 0.5 rg 10 20 40 30 re f"),
            "<< /FT /Tx /T (private) /V (not-shared) >>",Stream("/Filter /ASCIIHexDecode",
                Convert.ToHexString(Encoding.ASCII.GetBytes(LibraryScript))+">"));
    }

    internal const string BatchScript="""
        const batch=app.trustedFunction(function(doc) {
            app.beginPriv();
            try {
                doc.saveAs('copy.pdf');
                doc.extractPages({nStart:0,nEnd:doc.numPages-1,cPath:'pages.pdf'});
                doc.exportAsXFDF({cPath:'values.xfdf'});
                doc.print(false,0,0);
            } finally { app.endPriv(); }
        });
        if (event.target===this && event.name==='Open') batch(this);
        """;

    internal static byte[] Automation(string extra="",string next="") => Build(
        "/AcroForm << /Fields [4 0 R] >> /OpenAction 5 0 R /AA << /WP << /S /JavaScript /JS (beforePrint) >> >> "+extra,
        "/Resources << >> /Annots [4 0 R 8 0 R]",
        "<< /Type /Annot /Subtype /Widget /FT /Tx /T (code) /V (A17) /Rect [20 25 80 75] /P 3 0 R /AS /Yes /AP << /N << /Yes 7 0 R >> >> >>",
        "<< /S /JavaScript /JS 6 0 R "+next+" >>",Stream("",BatchScript),
        Stream("/Subtype /Form /BBox [10 10 20 30] /Matrix [0 1 -1 0 30 0] /Resources << >>","1 0 0 rg 10 10 10 20 re f"),
        "<< /Type /Annot /Subtype /Stamp /F 36 /Rect [90 25 150 75] /AP << /N 9 0 R >> >>",
        Stream("/Subtype /Form /BBox [0 0 1 1] /Resources << >>","0 0 1 rg 0 0 1 1 re f"));

    internal static byte[] FilteredParts()
    {
        const string clip="q 10 10 280 160 re W n ";
        const string marks="0.08 0.4 0.7 rg 0 0 300 180 re f 1 0.5 0 rg 10 20 m 70 180 170 130 260 40 c f Q";
        using var buffer=new MemoryStream();
        using (var z=new System.IO.Compression.ZLibStream(buffer,System.IO.Compression.CompressionLevel.Fastest,true))
            z.Write(Encoding.ASCII.GetBytes(clip));
        return Build("","/Resources << >> /Contents [4 0 R 5 0 R]",
            Stream("/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor 1 >>]",
                Convert.ToHexString(buffer.ToArray())+">"),
            Stream("/Filter /RunLengthDecode",((char)(marks.Length-1))+marks+"\u0080"));
    }

    internal static byte[] ViewAnnotations() => Build("", """
        /Resources << >> /Annots [5 0 R 6 0 R] /Contents 4 0 R
        """,Stream("","0.9 0.96 1 rg 0 0 300 180 re f"),
        "<< /Type /Annot /Subtype /Stamp /F 28 /Rect [25 30 85 60] /AP << /N 7 0 R >> /P 3 0 R >>",
        "<< /Type /Annot /Subtype /Highlight /C [1 0.6 0] /Rect [20 80 220 120] /QuadPoints [20 120 220 120 20 80 220 80] /AA << /U << /S /JavaScript /JS (hidden) >> >> >>",
        Stream("/Subtype /Form /BBox [0 0 60 30] /Resources << >>","0.7 0 0 rg 0 0 60 30 re f"));

    internal static byte[] Vertical() => Build("", """
        /Contents 4 0 R /Resources << /Font << /V << /Type /Font /Subtype /Type0 /Encoding /Identity-V /ToUnicode 5 0 R
        /DescendantFonts [<< /Subtype /CIDFontType2 /DW 1000 /W2 [1 [-1500 500 880]] >>] >> >> >>
        """,Stream("","BT /V 12 Tf 100 130 Td <00010002> Tj ET"),
        Stream("","2 beginbfchar <0001> <0041> <0002> <0042> endbfchar"));

    internal static byte[] Curves(bool twoUp=false)
    {
        byte[] patch=[0, 0,0, 0,32, 0,64, 0,96, 32,128, 64,128, 96,96, 96,64, 96,32, 96,0, 64,0, 32,0,
            255,0,0, 0,255,0, 0,0,255, 255,255,255];
        const string paint="""
            q 10 40 m 8 168 120 186 157 93 c 90 40 14 17 10 40 c h W n /Glow sh Q
            q 1 0 0 1 185 50 cm /Patch sh Q
            q BT /F 26 Tf 7 Tr 10 145 Td (MASK) Tj ET /Glow sh Q
            q 105 0 0 25 170 10 cm /Photo Do Q
            """;
        const string label="\nBT /F 16 Tf 10 10 Td (DRAFT) Tj ET";
        string left=twoUp ? $"q {paint}{label} Q\n" : paint;
        string right=twoUp ? $"q 1 0 0 1 300 0 cm {paint}{label} Q" : label;
        return BuildPage(twoUp ? 600 : 300,"", """
            /Contents [4 0 R 5 0 R] /Resources <<
              /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >> >>
              /Shading << /Glow 6 0 R /Patch 7 0 R >> /XObject << /Photo 8 0 R >> >>
            """, Stream("",left),Stream("",right),
            "<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [40 94 0 55 110 110] /Extend [true true] /Function << /FunctionType 2 /Domain [0 1] /C0 [0.07 0.1 0.8] /C1 [1 0.85 0] /N 2.7 >> >>",
            Stream("/ShadingType 6 /ColorSpace /DeviceRGB /BitsPerFlag 8 /BitsPerCoordinate 8 /BitsPerComponent 8 /Decode [0 255 0 255 0 1 0 1 0 1]",
                Encoding.Latin1.GetString(patch)),
            Stream("/Type /XObject /Subtype /Image /ColorSpace /DeviceRGB /Width 1 /Height 1 /BitsPerComponent 8 /SMask 9 0 R",
                Encoding.Latin1.GetString(new byte[]{180,10,95})),
            Stream("/Type /XObject /Subtype /Image /ColorSpace /DeviceGray /Width 5 /Height 1 /BitsPerComponent 8",
                Encoding.Latin1.GetString(new byte[]{0,30,90,170,255})));
    }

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
