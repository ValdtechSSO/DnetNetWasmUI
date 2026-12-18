using Dnet.Docling;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace Dnet.Pdf;

/// <summary>Combined technical checks for one PAdES approval. ReportSha256 covers the UTF-8 XML
/// returned by the trusted provider. A pass establishes neither qualified status nor certification.</summary>
public sealed record PdfPadesLtaResult(string PdfSha256,PdfArchiveReport Archive,string? ReportSha256,string? Issue)
{
    /// <summary>Both the managed archive policy and independent LTA checks succeeded for every proof.</summary>
    public bool Passed => Archive.Status=="evidence-verified" && ReportSha256!=null && Issue==null;
}

public sealed partial class PdfDocument
{
    /// <summary>Checks sealed revisions and a trusted validator's ETSI TS 119 102-2 v1.4.1 XML
    /// for the same PDF. The callback must run a trusted archival validator on the exact bytes
    /// and validate its report schema. Never use XML supplied by the PDF or an untrusted caller.
    /// Supports one approval, a signature timestamp and one or more document timestamps.</summary>
    public static PdfPadesLtaResult ValidatePadesLta(ReadOnlySpan<byte> pdf,string signatureName,
        PdfArchivePolicy policy,Func<ReadOnlyMemory<byte>,string> trustedValidator,DateTimeOffset? verificationTime=null)
    {
        ArgumentNullException.ThrowIfNull(trustedValidator);
        if (pdf.Length>MaxBytes) throw Invalid();
        var snapshot=pdf.ToArray();
        string hash=Convert.ToHexStringLower(SHA256.HashData(snapshot));
        var archive=DocumentConverter.ValidatePdfArchiveWithPolicy(snapshot,signatureName,policy,verificationTime,MaxBytes);
        if (archive.Status!="evidence-verified") return new(hash,archive,null,archive.Reason);
        if (archive.Proofs.Count<3 || archive.Proofs[1].Kind!="signature-timestamp")
            return new(hash,archive,null,"missing-signature-timestamp");
        if (archive.Proofs.Any(p=>p.UnorderedCertificates))
            return new(hash,archive,null,"timestamp-certificate-order");
        string xml=trustedValidator(snapshot);
        if (xml is not {Length:>0 and <=8388608} || Convert.ToHexStringLower(SHA256.HashData(snapshot))!=hash)
            throw new InvalidDataException("Missing, oversized or mismatched LTA validation evidence.");
        string reportHash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));
        try { return new(hash,archive,reportHash,CheckLtaXml(xml,archive.Proofs)); }
        catch (Exception ex) when (ex is XmlException or FormatException)
        {
            throw new InvalidDataException("Malformed ETSI validation report.",ex);
        }
    }

    private static string? CheckLtaXml(string xml,IReadOnlyList<PdfArchiveProof> proofs)
    {
        XNamespace vr="http://uri.etsi.org/19102/v1.4.1#";
        XNamespace ds="http://www.w3.org/2000/09/xmldsig#";
        using var input=new StringReader(xml);
        using var reader=XmlReader.Create(input,new XmlReaderSettings
            { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8388608 });
        var root=XElement.Load(reader);
        static XElement One(XElement parent,XName name)
        {
            var nodes=parent.Elements(name).Take(2).ToArray();
            if (nodes.Length!=1) throw new InvalidDataException("Missing or duplicate ETSI element "+name.LocalName);
            return nodes[0];
        }
        static string Value(XElement node) => !node.HasElements && node.Value.Length>0 ? node.Value : throw Invalid();
        static string ReferenceId(XElement node) => (string?)node.Attribute("VOReference") is {Length:>0 and <=256} id ? id : throw Invalid();
        string Status(XElement report) => Value(One(One(report,vr+"SignatureValidationStatus"),vr+"MainIndication"));
        if (root.Name!=vr+"ValidationReport") throw new InvalidDataException("Unexpected validation report namespace.");
        var approval=One(root,vr+"SignatureValidationReport");
        if (Status(approval)!="urn:etsi:019102:mainindication:total-passed") return "external-signature";
        if (Value(One(One(approval,vr+"SignatureValidationProcess"),vr+"SignatureValidationProcessID"))!=
            "urn:etsi:019102:validationprocess:LTA") return "external-process";
        var attributes=One(approval,vr+"SignatureAttributes");
        var signature=Convert.FromBase64String(Value(One(One(approval,vr+"SignatureIdentifier"),ds+"SignatureValue")));
        if (Convert.ToBase64String(SHA256.HashData(signature))!=proofs[0].ValidationDigest ||
            Value(One(attributes,vr+"ByteRange"))!=proofs[0].ApprovalRange) return "external-approval-mismatch";
        if (Value(One(One(attributes,vr+"SubFilter"),vr+"SubFilterElement"))!="ETSI.CAdES.detached" ||
            !One(attributes,vr+"DSS").Elements().Any(e=>e.Name==vr+"CRLs" || e.Name==vr+"OCSPs"))
            return "external-profile";

        // DSS can report TOTAL_PASSED for the approval with indeterminate
        // timestamps. Require each referenced token to pass independently.
        var objects=new Dictionary<string,XElement>(StringComparer.Ordinal);
        int stamps=0;
        foreach (var item in One(root,vr+"SignatureValidationObjects").Elements(vr+"ValidationObject"))
        {
            if (objects.Count>=1024 || (string?)item.Attribute("id") is not {Length:>0 and <=256} id ||
                !objects.TryAdd(id,item)) throw Invalid();
            if (Value(One(item,vr+"ObjectType"))=="urn:etsi:019102:validationObject:timestamp") stamps++;
        }
        var references=attributes.Elements(vr+"SignatureTimeStamp").Concat(attributes.Elements(vr+"DocTimeStamp")).ToArray();
        if (stamps!=proofs.Count-1 || references.Length!=stamps ||
            attributes.Elements(vr+"SignatureTimeStamp").Count()!=1) return "external-timestamp-count";
        for (int i=0;i<references.Length;i++)
        {
            var id=ReferenceId(One(references[i],vr+"AttributeObject"));
            if (!objects.Remove(id,out var token) ||
                Value(One(token,vr+"ObjectType"))!="urn:etsi:019102:validationObject:timestamp")
                return "external-timestamp-reference";
            if (Status(One(token,vr+"ValidationReport"))!="urn:etsi:019102:mainindication:passed")
                return "external-timestamp";
            var digest=One(One(token,vr+"ValidationObjectRepresentation"),vr+"DigestAlgAndValue");
            if ((string?)One(digest,ds+"DigestMethod").Attribute("Algorithm")!="http://www.w3.org/2001/04/xmlenc#sha256" ||
                Value(One(digest,ds+"DigestValue"))!=proofs[i+1].ValidationDigest)
                return "external-timestamp-mismatch";
        }
        return null;
    }
}
