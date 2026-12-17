using System.Buffers.Binary;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    private bool printExchange;

    internal static void ValidatePrintNames(string title,string condition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(condition);
        static bool InvalidText(string text) => text.Length>4096 || text.Any(c=>char.IsControl(c) ||
            char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF');
        if (InvalidText(title) || InvalidText(condition)) throw new ArgumentException("Expected a printable title and printing condition.");
    }

    internal static bool PrintProfile(ReadOnlySpan<byte> profile) =>
        profile.Length is >=132 and <=16777216 && BinaryPrimitives.ReadUInt32BigEndian(profile)==profile.Length &&
        profile.Slice(12,8).SequenceEqual("prtrCMYK"u8) && profile.Slice(36,4).SequenceEqual("acsp"u8);

    // Called only on controlled CMYK content from the raster exporter or press authoring API.
    internal byte[] SavePrint(string title,string condition,ReadOnlySpan<byte> profile,double bleed)
    {
        printExchange = true;
        SetTitle(title);
        var now = DateTimeOffset.UtcNow;
        string created = "(D:"+now.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+"Z";
        string iso = now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture);
        var properties = Dictionary(info);
        properties["/CreationDate"] = properties["/ModDate"] = created;
        properties["/Trapped"] = "/False";
        properties["/GTS_PDFXVersion"] = "(PDF/X-4";
        foreach (var pageId in pages)
        {
            var page = Dictionary(pageId);
            var media = Box(page["/MediaBox"]);
            page["/BleedBox"] = media.Array();
            page["/TrimBox"] = new PdfBox(bleed,bleed,media.Width-2*bleed,media.Height-2*bleed).Array();
        }
        catalog["/OutputIntents"] = new List<object>{ new Dict
        {
            ["/Type"]="/OutputIntent", ["/S"]="/GTS_PDFX", ["/OutputConditionIdentifier"]="(Custom",
            ["/OutputCondition"]=Text(condition), ["/Info"]=Text(condition),
            ["/DestOutputProfile"]=StreamObject(new Dict{["/N"]="4"},profile.ToArray())
        }};
        string safeTitle = title.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;");
        string xml = $"""
            <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:pdfxid="http://www.npes.org/pdfx/ns/id/"
                  xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"
                  xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/" xmlns:dc="http://purl.org/dc/elements/1.1/"
                  pdfxid:GTS_PDFXVersion="PDF/X-4" pdf:Trapped="False"
                  xmp:CreateDate="{iso}" xmp:ModifyDate="{iso}" xmp:MetadataDate="{iso}"
                  xmpMM:DocumentID="uuid:{Guid.NewGuid():D}" xmpMM:InstanceID="uuid:{Guid.NewGuid():D}" xmpMM:VersionID="1"
                  xmpMM:RenditionClass="default">
                  <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{safeTitle}</rdf:li></rdf:Alt></dc:title>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """;
        catalog["/Metadata"]=StreamObject(new Dict{["/Type"]="/Metadata",["/Subtype"]="/XML"},Encoding.UTF8.GetBytes(xml));
        NewIdentifier();
        return Save();
    }
}
