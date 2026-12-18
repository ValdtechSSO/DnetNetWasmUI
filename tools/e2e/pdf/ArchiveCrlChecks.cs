using Dnet.Docling;
using Dnet.Pdf;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

internal static class ArchiveCrlChecks
{
    private static Asn1Tag Tag(int n)=>new(TagClass.ContextSpecific,n,true);
    private static void Directory(AsnWriter target,X500DistinguishedName name)
    {
        using (target.PushSequence(Tag(4))) target.WriteEncodedValue(name.RawData);
    }

    private static void Uri(AsnWriter writer)
    {
        using (writer.PushSequence(Tag(0)))
        using (writer.PushSequence(Tag(0)))
            writer.WriteCharacterString(UniversalTagNumber.IA5String,"https://issuer.invalid/list",
                new Asn1Tag(TagClass.ContextSpecific,6));
    }

    private static byte[] List(X509Certificate2 issuer,int number,X509Certificate2 leaf,int? reason=null,
        int? basis=null,X500DistinguishedName? entryIssuer=null)
    {
        var der=new AsnWriter(AsnEncodingRules.DER);
        var now=DateTimeOffset.UtcNow;
        void Algorithm()
        {
            using (der.PushSequence())
            {
                der.WriteObjectIdentifier("1.2.840.113549.1.1.11");
                der.WriteNull();
            }
        }
        void Extension(string oid,bool critical,Action<AsnWriter> write)
        {
            var value=new AsnWriter(AsnEncodingRules.DER);
            write(value);
            using (der.PushSequence())
            {
                der.WriteObjectIdentifier(oid);
                if (critical) der.WriteBoolean(true);
                der.WriteOctetString(value.Encode());
            }
        }
        using (der.PushSequence())
        {
            der.WriteInteger(1);
            Algorithm();
            der.WriteEncodedValue(issuer.SubjectName.RawData);
            der.WriteUtcTime(now);
            der.WriteUtcTime(now.AddHours(1));
            if (reason!=null)
            {
                using (der.PushSequence())
                using (der.PushSequence())
                {
                    der.WriteIntegerUnsigned(leaf.SerialNumberBytes.Span);
                    der.WriteUtcTime(now);
                    using (der.PushSequence())
                    {
                        Extension("2.5.29.21",false,w=>w.WriteEnumeratedValue((X509RevocationReason)reason.Value));
                        if (entryIssuer!=null) Extension("2.5.29.29",true,w=>
                        {
                            using (w.PushSequence()) Directory(w,entryIssuer);
                        });
                    }
                }
            }
            using (der.PushSequence(Tag(0)))
            using (der.PushSequence())
            {
                Extension("2.5.29.20",false,w=>w.WriteInteger(number));
                if (basis.HasValue) Extension("2.5.29.27",true,w=>w.WriteInteger(basis.Value));
                if (entryIssuer!=null) Extension("2.5.29.28",true,w=>
                {
                    using (w.PushSequence())
                    {
                        Uri(w);
                        w.WriteBoolean(true,new Asn1Tag(TagClass.ContextSpecific,4));
                    }
                });
            }
        }
        byte[] body=der.Encode();
        using var key=issuer.GetRSAPrivateKey()!;
        der.Reset();
        using (der.PushSequence())
        {
            der.WriteEncodedValue(body);
            Algorithm();
            der.WriteBitString(key.SignData(body,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }
        return der.Encode();
    }

    internal static void Verify(string folder,byte[] original,byte[] signed,PdfCmsSigner issue,PdfCmsSigner timestamp,
        PdfArchivePolicy policy,PdfDssEvidence evidence)
    {
        string PathOf(string name)=>Path.Combine(folder,name);
        using var root=X509Certificate2.CreateFromPemFile(PathOf("root.pem"),PathOf("root.key"));
        using var leaf=X509Certificate2.CreateFromPemFile(PathOf("approval.pem"),PathOf("approval.key"));
        var complete=List(root,4,leaf);
        var delta=List(root,5,leaf,1,4);
        void Check(string expected,params byte[][] lists)
        {
            var review=PdfDocument.ReviewSignatures(signed,[root.RawData],lists).Single();
            if (review.Revocation!=expected) throw new InvalidDataException($"Expected {expected}, got {review.Revocation}.");
        }
        Check("good",complete);
        Check("unknown",delta);
        Check("revoked",delta,complete);
        Check("revoked",complete,delta);
        Check("good",List(root,4,leaf,6),List(root,5,leaf,8,4));
        Check("revoked",List(root,4,leaf,1),List(root,5,leaf,8,4));
        delta[^1]^=1;
        Check("good",complete,delta);

        // A separate leaf explicitly names an indirect CRL signer. The same
        // serial under an unrelated issuer must never revoke this leaf.
        using var key=RSA.Create(2048);
        var now=DateTimeOffset.UtcNow;
        var signer=new CertificateRequest("CN=Status",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        signer.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.CrlSign,true));
        using var publicCert=signer.Create(root,now,now.AddHours(1),[11]);
        using var delegated=publicCert.CopyWithPrivateKey(key);
        using var approvalKey=leaf.GetRSAPrivateKey()!;
        var request=new CertificateRequest("CN=Delegated approval",approvalKey,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var points=new AsnWriter(AsnEncodingRules.DER);
        using (points.PushSequence())
        using (points.PushSequence())
        {
            Uri(points);
            using (points.PushSequence(Tag(2))) Directory(points,delegated.SubjectName);
        }
        request.CertificateExtensions.Add(new X509Extension("2.5.29.31",points.Encode(),false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        using var approval=request.Create(root,now,now.AddHours(1),[12]);
        var file=PathOf("approval.pem");
        var prior=File.ReadAllBytes(file);
        byte[] pdf;
        try
        {
            File.WriteAllText(file,approval.ExportCertificatePem());
            pdf=PdfDocument.AppendTimestampedSignature(original,"indirect",now,issue,timestamp);
        }
        finally { File.WriteAllBytes(file,prior); }
        var proofs=evidence with {Certificates=[..evidence.Certificates,publicCert.RawData,approval.RawData]};
        PdfDssEvidence WithIssuer(X500DistinguishedName name)=>proofs with {
            Crls=[..proofs.Crls,List(delegated,7,approval,1,entryIssuer:name)] };
        byte[] Seal(PdfDssEvidence store)=>PdfDocument.SealArchive(pdf,"indirect","seal",store,timestamp,policy,out _);
        _=Seal(WithIssuer(new X500DistinguishedName("CN=Other")));
        foreach (var bad in new[]{proofs,WithIssuer(root.SubjectName)})
        {
            try { _=Seal(bad); }
            catch (InvalidDataException ex) when (ex.Message.Contains("not verified",StringComparison.Ordinal)) { continue; }
            throw new InvalidDataException("Accepted missing or revoked indirect evidence.");
        }
        Console.WriteLine("Delta and delegated indirect CRLs verified with signed and negative controls.");
    }
}
