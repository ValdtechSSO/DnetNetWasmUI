namespace Dnet.Pdf;

/// <summary>Returns a detached DER CMS signature over the concatenation of the two supplied ranges.</summary>
public delegate byte[] PdfCmsSigner(ReadOnlySpan<byte> before,ReadOnlySpan<byte> after);

public sealed partial class PdfDocument
{
    // The writer records exact offsets. Never search untrusted content for a marker string.
    private sealed class SignatureSlot(int capacity,bool timestamp)
    {
        private int ranges, start, end;

        public void Write(Output output)
        {
            output.Raw(timestamp ? "<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 /ByteRange [0 "u8
                : "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 "u8);
            ranges = output.Count;
            output.Raw("0000000000 0000000000 0000000000] /Contents "u8);
            start = output.Count;
            output.Raw("<"u8);
            Span<byte> block = stackalloc byte[512];
            block.Fill((byte)'0');
            for (int n=capacity*2;n>0;n-=block.Length) output.Raw(block[..Math.Min(n,block.Length)]);
            output.Raw(">"u8);
            end = output.Count;
            output.Raw(" >>"u8);
        }

        public void Complete(byte[] bytes,PdfCmsSigner signer)
        {
            if (start == 0) throw Invalid();
            Patch(0,start);
            Patch(11,end);
            Patch(22,bytes.Length-end);
            byte[] cms = signer(bytes.AsSpan(0,start),bytes.AsSpan(end));
            if (cms.Length < 2 || cms[0] != 0x30 || cms.Length > capacity)
                throw new InvalidDataException("Expected a DER CMS sequence within the reserved capacity.");
            Encoding.ASCII.GetBytes(Convert.ToHexString(cms),bytes.AsSpan(start+1,cms.Length*2));

            void Patch(int offset,int n)
            {
                if (!n.TryFormat(bytes.AsSpan(ranges+offset,10),out _,"D10",CultureInfo.InvariantCulture)) throw Invalid();
            }
        }
    }

    /// <summary>Signs a full copy with one invisible approval field. The caller supplies and validates the detached CMS.
    /// Requires an unsigned document without existing forms. This does not establish trust or PAdES conformance.</summary>
    public byte[] Sign(PdfCmsSigner signer,int capacity = 16384)
    {
        ArgumentNullException.ThrowIfNull(signer);
        if (capacity is < 1024 or > 1048576) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (catalog.ContainsKey("/AcroForm")) throw new NotSupportedException("Document already contains a form.");
        return Open(Save()).AddSignature("approval",signer,capacity,false,false);
    }

    /// <summary>Appends an approval signature to an uncertified PDF with no form or flat, unlocked fields.
    /// Preserves the exact source prefix. The caller must verify existing signatures and the returned CMS.</summary>
    public static byte[] AppendSignature(ReadOnlySpan<byte> original,string name,PdfCmsSigner signer,int capacity = 16384) =>
        Open(original).AddSignature(name,signer,capacity,true,false);

    /// <summary>Appends a document timestamp. The callback must return an RFC 3161 DER timestamp token for
    /// the concatenated ranges. Neither trust nor long-term validation is established by this operation.</summary>
    public static byte[] AppendTimestamp(ReadOnlySpan<byte> original,string name,PdfCmsSigner timestamp,int capacity = 16384) =>
        Open(original).AddSignature(name,timestamp,capacity,true,true);

    // Only private snapshots enter this mode. The caller never receives the writable instance.
    private bool appendingSignature;

    private byte[] AddSignature(string name,PdfCmsSigner signer,int capacity,bool append,bool timestamp)
    {
        ArgumentNullException.ThrowIfNull(signer);
        if (capacity is < 1024 or > 1048576) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (string.IsNullOrWhiteSpace(name) || name.Length>127 || name.Any(c=>c<' ' || c>'~' || c=='.'))
            throw new ArgumentException("Expected a flat ASCII field name.",nameof(name));
        var form = catalog.Get("/AcroForm") is object originalForm ? Copy(Dictionary(originalForm)) : new Dict();
        if (form.ContainsKey("/XFA") || objects.Values.OfType<Dict>().Any(d=>d.ContainsKey("/Lock") ||
            d.ContainsKey("/TransformMethod") || d.ContainsKey("/Reference") && d.ContainsKey("/ByteRange")))
            throw new NotSupportedException("Cannot append to XFA or restricted signatures.");
        List<object> fields = form.Get("/Fields") is object entry ?
            new(Resolve(entry) as List<object> ?? throw Invalid()) : [];
        foreach (object item in fields)
        {
            var existing = Dictionary(item);
            if (existing.ContainsKey("/Kids") || existing.ContainsKey("/Lock") ||
                Resolve(existing.Get("/T")) is not string key || !key.StartsWith('(') ||
                Resolve(existing.Get("/V")) is Dict value && value.ContainsKey("/Reference"))
                throw new NotSupportedException("Only flat, unlocked fields can be extended.");
            if (key=="("+name || key==Text(name)) throw new ArgumentException("Duplicate field name.",nameof(name));
        }
        appendingSignature = append;
        Writable();
        var slot = new SignatureSlot(capacity,timestamp);
        var field = Add(new Dict { ["/Type"]="/Annot", ["/Subtype"]="/Widget", ["/FT"]="/Sig",
            ["/T"]="("+name, ["/F"]="132", ["/P"]=pages[0], ["/V"]=Add(slot),
            ["/Rect"]=new List<object>{"0","0","0","0"} });
        ArrayEntry(0,"/Annots",annotations).Add(field);
        fields.Add(field);
        form["/Fields"] = fields;
        form["/SigFlags"] = "3";
        Edit(root)["/AcroForm"] = form;
        byte[] bytes = Save(append ? PdfSaveMode.Incremental : PdfSaveMode.Full);
        slot.Complete(bytes,signer);
        return bytes;
    }
}
