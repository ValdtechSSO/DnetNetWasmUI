using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>A static form and the mapping from indexed XFA paths to flat AcroForm field names.</summary>
public sealed record PdfXfaImport(PdfDocument Document,IReadOnlyDictionary<string,string> FieldNames);

public sealed partial class PdfDocument
{
    /// <summary>Converts a UTF-8 XDP template and datasets to static AcroForm fields.
    /// Supports the bounded Docling layout and calculation subset. Scripts and unbound data are discarded.</summary>
    public static PdfXfaImport ImportXdp(ReadOnlySpan<byte> xdp,IReadOnlyDictionary<string,string>? values = null)
    {
        if (xdp.Length is <1 or >2097152) throw new ArgumentOutOfRangeException(nameof(xdp));
        var input=new PdfDocument();
        input.AddPage();
        input.catalog["/NeedsRendering"]="true";
        input.catalog["/AcroForm"]=new Dict{["/Fields"]=new List<object>(),["/XFA"]=input.StreamObject(new Dict(),xdp.ToArray())};
        return input.ConvertXfa(values);
    }

    /// <summary>Reflows dynamic XFA with optional values keyed by indexed paths. Returns an independent
    /// AcroForm document. Formula results become read-only values. No formula runs in the output.</summary>
    public PdfXfaImport ConvertXfa(IReadOnlyDictionary<string,string>? values = null)
    {
        if (catalog.Get("/AcroForm") is not object form || !Dictionary(form).ContainsKey("/XFA"))
            throw new NotSupportedException("Expected an XFA form.");
        var layout = PdfReader.XfaLayout(Save(),values);
        var media = Box(layout["/MediaBox"]);
        var result = new PdfDocument();
        var names = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (Dict page in (List<object>)layout["/Kids"])
        {
            int index=result.PageCount;
            result.AddPage(media.Width,media.Height);
            foreach (Dict item in (List<object>)page["/Annots"])
            {
                if (item.Get("/F") is "2" or "32") continue;
                var box=Box(item["/Rect"]);
                string value=PdfReader.FieldText(item.Get("/V")) ?? "";
                string? path=PdfReader.FieldText(item.Get("/T"));
                int.TryParse(item.Get("/Ff") as string,out int flags);
                if (path==null)
                {
                    if (value.Length>0) result.AddText(index,value.ReplaceLineEndings(" "),box.X,box.Y+2,
                        Math.Max(.1,Math.Min(11,Math.Min(box.Height*.8,box.Width/(value.Length*.6)))));
                    continue;
                }
                string name="xfa_"+I(names.Count+1);
                if (names.Count>=4096 || !names.TryAdd(path,name)) throw Invalid();
                switch (item.Get("/FT"))
                {
                    case "/Btn":
                        result.AddCheckBox(index,name,box,value=="Yes");
                        break;
                    case "/Ch":
                        var choices=(List<object>)item["/Opt"];
                        var pairs=choices.Cast<List<object>>().ToArray();
                        var labels=pairs.Select(pair=>PdfReader.FieldText(pair[1]) ?? throw Invalid()).ToArray();
                        int selected=Array.FindIndex(pairs,pair=>PdfReader.FieldText(pair[0])==value);
                        if (selected<0) throw new NotSupportedException("Missing choice value.");
                        result.AddChoiceField(index,name,box,labels,selected);
                        break;
                    case "/Tx":
                        result.AddTextField(index,name,box,value.ReplaceLineEndings(" "));
                        break;
                    default: throw Invalid();
                }
                var field=result.Dictionary(result.annotations[result.pages[index].Id][^1]);
                field["/TU"]=Text(path);
                field["/Ff"]=I(flags);
                if (item.Get("/MaxLen") is string limit) field["/MaxLen"]=limit;
                if (item.Get("/FT") is "/Ch" or "/Tx")
                {
                    field["/V"]=Text(value);
                    if (item.Get("/Opt") is List<object> options) field["/Opt"]=options;
                }
            }
        }
        return new(result,names);
    }
}
