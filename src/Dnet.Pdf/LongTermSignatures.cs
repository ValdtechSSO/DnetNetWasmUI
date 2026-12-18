using Dnet.Docling;
using System.Formats.Asn1;
using System.Security.Cryptography;

namespace Dnet.Pdf;

/// <summary>DER certificates, certificate revocation lists and OCSP responses supplied by the caller.
/// These are candidate evidence. Only policy anchors are trusted.</summary>
public sealed record PdfDssEvidence(IReadOnlyList<byte[]> Certificates,IReadOnlyList<byte[]> Crls,IReadOnlyList<byte[]> Ocsp);

public sealed partial class PdfDocument
{
    /// <summary>Appends a CAdES approval with a claimed UTC signing time. The caller supplies detached DER CMS
    /// with a certificate binding and without a CMS signingTime attribute.</summary>
    public static byte[] AppendCadesSignature(ReadOnlySpan<byte> original,string name,DateTimeOffset claimedTime,
        PdfCmsSigner signer,int capacity = 32768) =>
        Open(original).AddSignature(name,signer,capacity,true,false,claimedTime);

    /// <summary>Appends a CAdES approval with an embedded signature timestamp. The second callback receives
    /// the raw signature value as its first span and an empty second span. It returns an RFC 3161 DER token.
    /// Requires single-signer DER CMS without pre-existing unsigned attributes. Verify the resulting evidence.</summary>
    public static byte[] AppendTimestampedSignature(ReadOnlySpan<byte> original,string name,DateTimeOffset claimedTime,
        PdfCmsSigner signer,PdfCmsSigner timestamp,int capacity = 32768)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(timestamp);
        return AppendCadesSignature(original,name,claimedTime,(first,last)=>
            TimestampCms(signer(first,last),timestamp,capacity),capacity);
    }

    private static byte[] TimestampCms(byte[] cms,PdfCmsSigner timestamp,int capacity)
    {
        if (cms.Length>capacity) throw Invalid();
        const string signedData="1.2.840.113549.1.7.2";
        var explicitData=new Asn1Tag(TagClass.ContextSpecific,0,true);
        var unsigned=new Asn1Tag(TagClass.ContextSpecific,1,true);
        var reader=new AsnReader(cms,AsnEncodingRules.DER);
        var envelope=reader.ReadSequence();
        reader.ThrowIfNotEmpty();
        if (envelope.ReadObjectIdentifier()!=signedData) throw Invalid();
        var wrapper=envelope.ReadSequence(explicitData);
        envelope.ThrowIfNotEmpty();
        var data=wrapper.ReadSequence();
        wrapper.ThrowIfNotEmpty();
        var output=new AsnWriter(AsnEncodingRules.DER);
        output.PushSequence();
        output.WriteObjectIdentifier(signedData);
        output.PushSequence(explicitData);
        output.PushSequence();
        void Transfer(AsnReader r) => output.WriteEncodedValue(r.ReadEncodedValue().Span);
        Transfer(data); // version
        Transfer(data); // digest algorithms
        Transfer(data); // encapsulated content info
        if (data.PeekTag()==explicitData) Transfer(data); // certificates
        if (data.PeekTag()==unsigned) Transfer(data); // revocations
        var signers=data.ReadSetOf();
        data.ThrowIfNotEmpty();
        var signer=signers.ReadSequence();
        signers.ThrowIfNotEmpty();
        output.PushSetOf();
        output.PushSequence();
        Transfer(signer); // version
        Transfer(signer); // signer identifier
        Transfer(signer); // digest algorithm
        if (signer.PeekTag()!=explicitData) throw Invalid();
        Transfer(signer); // keep signed attributes byte-for-byte
        Transfer(signer); // signature algorithm
        var signature=signer.ReadOctetString();
        signer.ThrowIfNotEmpty();
        output.WriteOctetString(signature);
        byte[] token=timestamp(signature,[]);
        if (token.Length>capacity-cms.Length) throw Invalid();
        var check=new AsnReader(token,AsnEncodingRules.DER);
        if (check.ReadSequence().ReadObjectIdentifier()!=signedData) throw Invalid();
        check.ThrowIfNotEmpty();
        output.PushSetOf(unsigned);
        output.PushSequence();
        output.WriteObjectIdentifier("1.2.840.113549.1.9.16.2.14");
        output.PushSetOf();
        output.WriteEncodedValue(token);
        output.PopSetOf();
        output.PopSequence();
        output.PopSetOf(unsigned);
        output.PopSequence();
        output.PopSetOf();
        output.PopSequence();
        output.PopSequence(explicitData);
        output.PopSequence();
        return output.Encode();
    }

    /// <summary>Creates a DER RFC 3161 SHA-256 request for a new document seal.
    /// Use the same input, name, evidence order and capacity with SealArchive and return
    /// the TSA's DER token from its callback. No placeholder PDF leaves this method.</summary>
    public static byte[] CreateArchiveTimestampRequest(ReadOnlySpan<byte> original,string timestampName,
        PdfDssEvidence evidence,int capacity=32768)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        var doc=Open(original);
        if (!doc.HasSignatures) throw new InvalidOperationException("Expected a signed document.");
        byte[] bytes=doc.PrepareSignature(timestampName,capacity,true,true,null,evidence,null,out var slot);
        var (start,end)=slot.Prepare(bytes);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(bytes.AsSpan(0,start));
        hash.AppendData(bytes.AsSpan(end));
        return TimestampRequest(hash.GetHashAndReset());
    }

    private static byte[] TimestampRequest(byte[] sha256)
    {
        var request=new AsnWriter(AsnEncodingRules.DER);
        using (request.PushSequence())
        {
            request.WriteInteger(1);
            using (request.PushSequence())
            {
                using (request.PushSequence())
                {
                    request.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1");
                    request.WriteNull();
                }
                request.WriteOctetString(sha256);
            }
            request.WriteBoolean(true);
        }
        return request.Encode();
    }

    /// <summary>Extends the DSS and adds a nonvisual RFC 3161 document timestamp covering it in the same revision.
    /// Requires a signature timestamp. Returns only if all seals and the named signature verify under the
    /// supplied offline policy. This is an
    /// evidence check, not a regulatory or qualified-signature determination.</summary>
    public static byte[] SealArchive(ReadOnlySpan<byte> original,string signatureName,string timestampName,
        PdfDssEvidence evidence,PdfCmsSigner timestamp,PdfArchivePolicy policy,out PdfArchiveReport report,int capacity = 32768)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentException.ThrowIfNullOrWhiteSpace(signatureName);
        var doc = Open(original);
        if (!doc.HasSignatures) throw new InvalidOperationException("Expected a signed document.");
        var bytes = doc.AddSignature(timestampName,timestamp,capacity,true,true,evidence:evidence);
        report = DocumentConverter.ValidatePdfArchiveWithPolicy(bytes,signatureName,policy,maxBytes:MaxBytes);
        if (report.Status!="evidence-verified")
            throw new InvalidDataException("Archive evidence was not verified. "+report.Reason);
        if (!report.Proofs.Any(p=>p.Kind=="signature-timestamp"))
            throw new InvalidDataException("The selected signature lacks a verified signature timestamp.");
        return bytes;
    }

    internal static IReadOnlyList<byte[]> SplitEvidence(byte[] bundle)
    {
        var input=new AsnReader(bundle,AsnEncodingRules.DER);
        var entries=new List<byte[]>();
        while (input.HasData)
        {
            if (entries.Count==64 || input.PeekTag()!=Asn1Tag.Sequence) throw Invalid();
            entries.Add(input.ReadEncodedValue().ToArray());
        }
        return entries;
    }

    private void ExtendDss(PdfDssEvidence evidence)
    {
        var dss = catalog.Get("/DSS") is object originalStore ? Copy(Dictionary(originalStore)) : new Dict();
        int remaining = 8*1024*1024, count = 64;
        AddEntries("/Certs",evidence.Certificates);
        AddEntries("/CRLs",evidence.Crls);
        AddEntries("/OCSPs",evidence.Ocsp);
        Edit(root)["/DSS"]=Add(dss);

        void AddEntries(string key,IReadOnlyList<byte[]> items)
        {
            List<object> array = dss.Get(key) is object entry ? new(Resolve(entry) as List<object> ?? throw Invalid()) : [];
            if ((count-=array.Count)<0) throw Invalid();
            foreach (var bytes in items)
            {
                if (--count<0 || bytes.Length<2 || bytes[0]!=0x30 || (remaining-=bytes.Length)<0)
                    throw new InvalidDataException("Invalid or oversized DSS evidence.");
                array.Add(StreamObject(new Dict(),bytes.ToArray()));
            }
            if (array.Count>0) dss[key]=array;
        }
    }
}
