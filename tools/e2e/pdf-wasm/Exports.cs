using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Docling;
using Dnet.Pdf;
using Dnet.Pdf.Rendering;

public static partial class Exports
{
    [JSExport("xfa")]
    public static string Xfa(byte[] face)
    {
        var session=PdfDocument.OpenXdpSession("""
            <template><subform layout="tb">
              <field name="name"/><field name="qty"/>
              <field name="total"><calculate><script>qty * 3</script></calculate></field>
            </subform></template>
            """u8,"<datasets><data><name>Test</name><qty>2</qty><total>6</total></data></datasets>"u8,
            new PdfXfaOptions(face));
        session.Apply(new Dictionary<string,string>{{"qty[0]","7"},{"name[0]","Αθήνα"}});
        var result=PdfDocument.Open(session.SaveDynamic()).OpenXfaSession(new PdfXfaOptions(face)).Current;
        var values=DocumentConverter.Convert(result.Document.Save(),"test.pdf").Metadata;
        return values["form."+result.FieldNames["name[0]"]]+" "+values["form."+result.FieldNames["total[0]"]];
    }

    [JSExport("press")]
    public static string Press(byte[] face,byte[] profile)
    {
        var press=PdfPressDocument.FlowRichText([face],[new([new("Invoice ",0,14),new("42")])],
            new(280,160,12,2,10));
        press.FillRectangle(0,new(12,12,45,20),new(0,.8,.2,0),"Orange",.75,true,.65);
        var bytes=press.Save("Proof","Synthetic test",profile,6);
        if (PdfDocument.Open(bytes).InspectPrint().Count!=0) return "print-check-failed";
        return DocumentConverter.Convert(bytes,"print.pdf").ToPlainText().Trim();
    }
}
