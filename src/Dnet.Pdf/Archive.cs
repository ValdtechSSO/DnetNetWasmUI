using System.Buffers.Binary;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    internal byte[] SaveRasterArchive(ReadOnlySpan<byte> srgb)
    {
        SetOutputIntent(srgb);
        const string xmp = """
            <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"
                                 pdfaid:part="2" pdfaid:conformance="B"/>
              </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """;
        catalog["/Metadata"] = StreamObject(new Dict { ["/Type"]="/Metadata", ["/Subtype"]="/XML" },
            Encoding.UTF8.GetBytes(xmp));
        return Save();
    }

    private void SetOutputIntent(ReadOnlySpan<byte> srgb)
    {
        if (srgb.Length is <132 or >4194304 || BinaryPrimitives.ReadUInt32BigEndian(srgb)!=srgb.Length ||
            !srgb.Slice(36,4).SequenceEqual("acsp"u8) || !srgb.Slice(16,4).SequenceEqual("RGB "u8) ||
            srgb[8] is not (2 or 4)) throw new ArgumentException("Expected an sRGB ICC profile.",nameof(srgb));
        catalog["/OutputIntents"] = new List<object> { new Dict
        {
            ["/Type"]="/OutputIntent", ["/S"]="/GTS_PDFA1", ["/OutputConditionIdentifier"]="(sRGB IEC61966-2.1",
            ["/DestOutputProfile"]=StreamObject(new Dict { ["/N"]="3" },srgb.ToArray())
        }};
        NewIdentifier();
    }

    private void NewIdentifier()
    {
        string id = "("+Encoding.Latin1.GetString(Guid.NewGuid().ToByteArray());
        fileId = new List<object>{id,id};
    }
}
