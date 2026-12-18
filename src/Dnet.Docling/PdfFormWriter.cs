using System.Globalization;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private bool hasGenerations;
    private object? trailerInfo, trailerId;
    private int trailerSize;

    private void RememberTrailer(Dict trailer)
    {
        trailerInfo = trailer.Get("/Info") ?? trailerInfo;
        trailerId = trailer.Get("/ID") ?? trailerId;
        if (int.TryParse(trailer.Get("/Size") as string,out int size)) trailerSize = Math.Max(size,trailerSize);
    }

    internal static byte[] WriteFields(byte[] original,IReadOnlyDictionary<string,string> values,
        IReadOnlyDictionary<string,Func<string,Func<string,string>,string>>? calculations=null,ScriptHost? host=null,bool refreshXfa=false)
    {
        if (!original.AsSpan().StartsWith("%PDF-"u8)) throw new InvalidDataException("Missing PDF header.");
        var reader = new PdfReader(new PdfInput(original)) { xfaHandlers=calculations,scriptHost=host };
        var catalog = reader.Index(null);
        if (values.Count == 0 && !refreshXfa) return original.ToArray();
        if (reader.Optional(catalog.Get("/AcroForm")) is not Dict form ||
            catalog.ContainsKey("/Perms") || reader.hasGenerations || reader.updateCount >= 64)
            throw new NotSupportedException("Cannot append a revision to this PDF.");
        object? originalPages = catalog.Get("/Pages");
        reader.ReadFields(catalog,values);
        if ((refreshXfa || form.ContainsKey("/XFA")) && reader.xfaFormulas == null)
            throw new NotSupportedException("Unsupported XFA layout.");
        if (reader.applied.Count != values.Count)
            throw new ArgumentException("Unknown or noneditable PDF field.",nameof(values));
        if (form.ContainsKey("/XFA"))
        {
            if (originalPages == null) throw new NotSupportedException("Unsupported XFA layout.");
            catalog["/Pages"] = originalPages;
            reader.UpdateDatasets(form,values);
        }
        return reader.AppendFormRevision(original,catalog,form);
    }

    private byte[] AppendFormRevision(byte[] original,Dict catalog,Dict form)
    {
        static NotSupportedException Unsupported() => new("Unsupported PDF form revision.");
        int end = original.AsSpan().LastIndexOf("%%EOF"u8), marker = bytes.PreviousIndex(end);
        if (marker < 0 || !int.TryParse(bytes.Text(marker+9,end-marker-9),out int previous) ||
            previous <= 0 || previous >= marker || !bytes.WhiteSpace(end+5)) throw Unsupported();

        // Locate the indirect owner even for inline widgets, field arrays and
        // an AcroForm dictionary stored directly inside the catalog.
        int root = 0, size = trailerSize, work = 1_000_000;
        var dirty = new HashSet<int>();
        var widgets = new List<(int Owner,Dict Widget)>();
        if (datasetRevision != null) dirty.Add(datasetId);
        foreach (var (id,value) in objects)
        {
            if (id <= 0 || id >= 100000) throw Unsupported();
            size = Math.Max(size,id+1);
            if (value == catalog) root = id;
            Inspect(value,id);
        }
        if (root == 0 || size > 100000 || dirty.Count == 0) throw Unsupported();

        void Inspect(object value,int owner)
        {
            if (--work < 0) throw Unsupported();
            if (value is List<object> array)
            {
                foreach (var item in array) Inspect(item,owner);
            }
            if (value is not Dict d) return;
            if (d.Get("/Type") is "/Sig" or "/DocTimeStamp" || d.ContainsKey("/ByteRange") ||
                d.Get("/FT") is "/Sig" && d.Get("/V") is not (null or "null")) throw Unsupported();
            if (datasetRevision == null && (d == form || changed.Contains(d))) dirty.Add(owner);
            if (d.Get("/Subtype") is "/Widget") widgets.Add((owner,d));
            foreach (var child in d.Values) Inspect(child,owner);
        }

        // Force regeneration of stale text appearances. Button widgets
        // instead select a named appearance, one state per radio option.
        foreach (var (id,widget) in widgets)
        {
            Dict? field = widget;
            for (int i = 0; i < 32 && field != null; i++,field = Optional(field.Get("/Parent")) as Dict)
            {
                if (!changed.Contains(field)) continue;
                dirty.Add(id);
                if (field.Get("/V") is string state && state.StartsWith('/'))
                {
                    var ap = Optional(widget.Get("/AP")) as Dict;
                    widget["/AS"] = Optional(ap?.Get("/N")) is Dict variants && !variants.ContainsKey(state) ? "/Off" : state;
                }
                else widget.Remove("/AP");
                break;
            }
        }
        if (datasetRevision == null) form["/NeedAppearances"] = "true";
        if (!form.ContainsKey("/DA") && !form.ContainsKey("/DR"))
        {
            // Give readers a usable default font for otherwise unstyled fields.
            var helvetica = new Dict { ["/Type"] = "/Font", ["/Subtype"] = "/Type1",
                ["/BaseFont"] = "/Helvetica", ["/Encoding"] = "/WinAnsiEncoding" };
            form["/DR"] = new Dict { ["/Font"] = new Dict { ["/Helv"] = helvetica } };
            form["/DA"] = "(/Helv 0 Tf 0 g";
        }
        foreach (var field in changed)
        {
            field.Remove("/RV");
            if (field.Get("/V") is string text && text.StartsWith('('))
                field["/V"] = "(\u00fe\u00ff"+Encoding.Latin1.GetString(Encoding.BigEndianUnicode.GetBytes(FieldText(text)!));
        }

        var revision = new StringBuilder("\n");
        var offsets = new List<(int Id,int Offset)>();
        foreach (int id in dirty.Order())
        {
            offsets.Add((id,checked(original.Length+revision.Length)));
            revision.Append(id).Append(" 0 obj\n");
            if (id == datasetId && datasetRevision != null)
            {
                revision.Append("<< /Length ").Append(datasetRevision.Length).Append(" >>\nstream\n")
                    .Append(Encoding.Latin1.GetString(datasetRevision)).Append("\nendstream");
            }
            else Write(objects[id]);
            revision.Append("\nendobj\n");
        }
        int xref = checked(original.Length+revision.Length);
        revision.Append("xref\n");
        foreach (var (id,offset) in offsets)
            revision.Append(id).Append(" 1\n").Append(offset.ToString("D10",CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        revision.Append("trailer\n<< /Size ").Append(size).Append(" /Root ").Append(root).Append(" 0 R /Prev ").Append(previous);
        if (trailerInfo is Reference info) { revision.Append(" /Info "); Write(info); }
        if (trailerId is List<object> { Count: 2 } ids && ids[0] is string first && first.StartsWith('('))
        {
            revision.Append(" /ID [");
            Write(first);
            revision.Append(" <").Append(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                Encoding.Latin1.GetBytes(revision.ToString())).AsSpan(0,16))).Append(">]");
        }
        revision.Append(" >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        byte[] output = new byte[checked(original.Length+revision.Length)];
        original.CopyTo(output,0);
        Encoding.Latin1.GetBytes(revision.ToString(),output.AsSpan(original.Length));
        return output;

        void Write(object value)
        {
            if (revision.Length > 16*1024*1024) throw Unsupported();
            switch (value)
            {
                case Dict { Offset: 0 } d:
                    revision.Append("<<");
                    foreach (var (key,item) in d)
                    {
                        revision.Append(' ').Append(key).Append(' ');
                        Write(item);
                    }
                    revision.Append(" >>");
                    break;
                case List<object> items:
                    revision.Append('[');
                    foreach (var item in items) { Write(item); revision.Append(' '); }
                    revision.Append(']');
                    break;
                case Reference reference:
                    revision.Append(reference.Id).Append(' ').Append(reference.Generation).Append(" R");
                    break;
                case string token when token.StartsWith('('):
                    if (token.Length > 4*1024*1024) throw Unsupported();
                    revision.Append('<').Append(Convert.ToHexString(Encoding.Latin1.GetBytes(token[1..]))).Append('>');
                    break;
                case string token when token.StartsWith('/'):
                    if (token.AsSpan(1).IndexOfAny("()<>[]{}/%\0\t\n\f\r ") >= 0) throw Unsupported();
                    revision.Append(token);
                    break;
                case string token when token is "true" or "false" or "null" ||
                    double.TryParse(token,NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out _):
                    revision.Append(token);
                    break;
                default: throw Unsupported();
            }
        }
    }
}
