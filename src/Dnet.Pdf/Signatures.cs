namespace Dnet.Pdf;

/// <summary>Returns a detached DER CMS signature over the concatenation of the two supplied ranges.</summary>
public delegate byte[] PdfCmsSigner(ReadOnlySpan<byte> before,ReadOnlySpan<byte> after);

public sealed partial class PdfDocument
{
    // The writer records exact offsets. Never search untrusted content for a marker string.
    private sealed class SignatureSlot(int capacity)
    {
        private int ranges, start, end;

        public void Write(Output output)
        {
            output.Raw("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 "u8);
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
        var copy = Open(Save());
        var slot = new SignatureSlot(capacity);
        var field = copy.Add(new Dict { ["/Type"]="/Annot", ["/Subtype"]="/Widget", ["/FT"]="/Sig",
            ["/T"]="(approval", ["/F"]="132", ["/P"]=copy.pages[0], ["/V"]=copy.Add(slot),
            ["/Rect"]=new List<object>{"0","0","0","0"} });
        copy.ArrayEntry(0,"/Annots",copy.annotations).Add(field);
        copy.Edit(copy.root)["/AcroForm"] = new Dict { ["/Fields"]=new List<object>{field}, ["/SigFlags"]="3" };
        byte[] bytes = copy.Save();
        slot.Complete(bytes,signer);
        return bytes;
    }
}
