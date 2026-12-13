using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

namespace Dnet.Docling;

// Detached DER SignedData with one issuer-and-serial signer. Only verify
// the signed bytes. No network, root store or certificate trust decision.
internal static class PdfCms
{
    private const string TstInfo = "1.2.840.113549.1.9.16.1.4";
    private const string Data = "1.2.840.113549.1.7.1";
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";
    private const string Sha384 = "2.16.840.1.101.3.4.2.2";
    private const string Sha512 = "2.16.840.1.101.3.4.2.3";
    private const string Rsa = "1.2.840.113549.1.1.1";
    private static readonly Asn1Tag Context = new(TagClass.ContextSpecific,0,true);

    private static void Check(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid detached PDF signature.");
    }

    private static string Algorithm(AsnReader parent)
    {
        var alg = parent.ReadSequence();
        string oid = alg.ReadObjectIdentifier();
        if (alg.HasData)
        {
            if (!alg.PeekTag().HasSameClassAndValue(Asn1Tag.Null)) throw new NotSupportedException();
            alg.ReadNull();
        }
        alg.ThrowIfNotEmpty();
        return oid;
    }

    internal sealed record Verified(ReadOnlyMemory<byte> Certificate,byte[] Signature,AsnReader? Unsigned,DateTimeOffset? Time,
        bool CertificateBound,bool SigningTime,string DigestName,string? ImprintDigest,string? TimestampPolicy);

    internal static Verified Verify(ReadOnlyMemory<byte> contents,Func<HashAlgorithmName,byte[]> hash,
        List<ReadOnlyMemory<byte>>? intermediates,bool timestamp)
    {
        var envelope = new AsnReader(contents,AsnEncodingRules.DER);
        int length = envelope.PeekEncodedValue().Length;
        Check(!contents.Span[length..].ContainsAnyExcept((byte)0));
        var info = envelope.ReadSequence();
        if (info.ReadObjectIdentifier() != "1.2.840.113549.1.7.2") throw new NotSupportedException();
        var wrapper = info.ReadSequence(Context);
        var signed = wrapper.ReadSequence();
        wrapper.ThrowIfNotEmpty();
        info.ThrowIfNotEmpty();
        if (!signed.TryReadInt32(out int version) || version is not (1 or 3)) throw new NotSupportedException();
        var algorithms = signed.ReadSetOf();
        string algorithm = Algorithm(algorithms);
        if (algorithms.HasData) throw new NotSupportedException();
        var digestName = Digest(algorithm);
        var payload = signed.ReadSequence();
        Check(payload.ReadObjectIdentifier() == (timestamp ? TstInfo : Data));
        DateTimeOffset? time = null;
        string? policy = null, imprint = null;
        byte[] digest;
        if (timestamp)
        {
            Check(version == 3);
            var wrapperContent = payload.ReadSequence(Context);
            var content = wrapperContent.ReadOctetString();
            wrapperContent.ThrowIfNotEmpty();
            time = CheckImprint(content,hash,out policy,out imprint);
            digest = Hash(digestName,content);
        }
        else digest = hash(digestName);
        payload.ThrowIfNotEmpty();
        if (!signed.PeekTag().HasSameClassAndValue(Context)) throw new NotSupportedException();
        // OpenSSL's PKCS#7 timestamp encoder puts the TSA first. Only the
        // unsigned certificate bag may be unordered. Signed attributes stay DER.
        var certificates = signed.ReadSetOf(timestamp,Context);
        if (signed.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific,1,true)))
            signed.ReadEncodedValue();
        var signers = signed.ReadSetOf();
        signed.ThrowIfNotEmpty();
        var signer = signers.ReadSequence();
        if (signers.HasData || !signer.TryReadInt32(out int signerVersion) || signerVersion != 1)
            throw new NotSupportedException();
        var id = signer.ReadSequence();
        var issuer = id.ReadEncodedValue();
        var serial = id.ReadIntegerBytes();
        id.ThrowIfNotEmpty();
        Check(Algorithm(signer) == algorithm);
        byte[]? certificateHash = null;
        bool signingTime = false;
        if (signer.PeekTag().HasSameClassAndValue(Context))
            digest = SignedAttributes(signer,digest,timestamp,issuer,serial,out certificateHash,out signingTime);
        if (timestamp && certificateHash == null) throw new NotSupportedException();
        string signatureOid = Algorithm(signer);
        if (signatureOid != Rsa && signatureOid != (algorithm switch
            {
                Sha256 => "1.2.840.113549.1.1.11", Sha384 => "1.2.840.113549.1.1.12", _ => "1.2.840.113549.1.1.13"
            })) throw new NotSupportedException();
        var signature = signer.ReadOctetString();
        var unsigned = signer.HasData ? signer.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific,1,true)) : null;
        signer.ThrowIfNotEmpty();

        ReadOnlyMemory<byte>? certificate = null;
        int remaining = 32;
        while (certificates.HasData)
        {
            if (--remaining < 0) throw new NotSupportedException();
            var der = certificates.PeekEncodedValue();
            var cert = certificates.ReadSequence();
            var body = cert.ReadSequence();
            if (body.PeekTag().HasSameClassAndValue(Context)) body.ReadSequence(Context);
            var number = body.ReadIntegerBytes();
            body.ReadSequence(); // certificate signature algorithm
            var distinguishedName = body.ReadEncodedValue();
            if (!number.Span.SequenceEqual(serial.Span) || !distinguishedName.Span.SequenceEqual(issuer.Span))
            {
                intermediates?.Add(der);
                continue;
            }
            Check(certificate == null);
            body.ReadSequence(); // validity
            body.ReadSequence(); // subject
            var spki = body.ReadSequence();
            if (Algorithm(spki) != Rsa) throw new NotSupportedException();
            byte[] key = spki.ReadBitString(out int unused);
            Check(unused == 0);
            spki.ThrowIfNotEmpty();
            cert.ReadSequence();
            cert.ReadBitString(out _);
            cert.ThrowIfNotEmpty();
            VerifyRsa(key,signature,digest);
            if (certificateHash != null) Check(SHA256.HashData(der.Span).AsSpan().SequenceEqual(certificateHash));
            certificate = der;
        }
        return new(certificate ?? throw new InvalidDataException("Missing signer certificate."),signature,unsigned,time,
            certificateHash != null,signingTime,digestName.Name!,imprint,policy);
    }

    private static HashAlgorithmName Digest(string oid) => oid switch
    {
        Sha256 => HashAlgorithmName.SHA256, Sha384 => HashAlgorithmName.SHA384, Sha512 => HashAlgorithmName.SHA512,
        _ => throw new NotSupportedException()
    };

    internal static byte[] Hash(HashAlgorithmName name,byte[] bytes) =>
        name == HashAlgorithmName.SHA256 ? SHA256.HashData(bytes) :
        name == HashAlgorithmName.SHA384 ? SHA384.HashData(bytes) : SHA512.HashData(bytes);

    // RFC 3161 messageImprint covers the original PDF byte ranges for a
    // DocTimeStamp, or the outer signature octets for a signature time stamp.
    private static DateTimeOffset CheckImprint(byte[] data,Func<HashAlgorithmName,byte[]> hash,out string policy,out string imprintDigest)
    {
        var der = new AsnReader(data,AsnEncodingRules.DER);
        var info = der.ReadSequence();
        der.ThrowIfNotEmpty();
        Check(info.TryReadInt32(out int version) && version == 1);
        policy = info.ReadObjectIdentifier();
        var imprint = info.ReadSequence();
        var algorithm = Digest(Algorithm(imprint));
        imprintDigest = algorithm.Name!;
        var expected = hash(algorithm);
        Check(CryptographicOperations.FixedTimeEquals(imprint.ReadOctetString(),expected));
        imprint.ThrowIfNotEmpty();
        info.ReadIntegerBytes();
        var time = info.ReadGeneralizedTime();
        if (info.HasData && info.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
        {
            var accuracy = info.ReadSequence();
            if (accuracy.HasData && accuracy.PeekTag().HasSameClassAndValue(Asn1Tag.Integer))
                Check(accuracy.TryReadInt32(out int seconds) && seconds >= 0);
            for (int i = 0; i < 2; i++)
            {
                var tag = new Asn1Tag(TagClass.ContextSpecific,i);
                if (accuracy.HasData && accuracy.PeekTag().HasSameClassAndValue(tag))
                    Check(accuracy.TryReadInt32(out int value,tag) && value is >= 1 and <= 999);
            }
            accuracy.ThrowIfNotEmpty();
        }
        if (info.HasData && info.PeekTag().HasSameClassAndValue(Asn1Tag.Boolean)) info.ReadBoolean();
        if (info.HasData && info.PeekTag().HasSameClassAndValue(Asn1Tag.Integer)) info.ReadIntegerBytes();
        if (info.HasData) throw new NotSupportedException(); // TSA name and extensions
        return time;
    }

    internal static ReadOnlyMemory<byte> TimestampToken(AsnReader attributes)
    {
        ReadOnlyMemory<byte> token = default;
        int budget = 128;
        while (attributes.HasData)
        {
            Check(--budget >= 0);
            var attribute = attributes.ReadSequence();
            if (attribute.ReadObjectIdentifier() != "1.2.840.113549.1.9.16.2.14") continue;
            Check(token.IsEmpty);
            var values = attribute.ReadSetOf();
            token = values.ReadEncodedValue();
            values.ThrowIfNotEmpty();
            attribute.ThrowIfNotEmpty();
        }
        return token;
    }

    private static byte[] SignedAttributes(AsnReader signer,byte[] digest,bool timestamp,
        ReadOnlyMemory<byte> issuer,ReadOnlyMemory<byte> serial,out byte[]? certificateHash,out bool signingTime)
    {
        signingTime = false;
        certificateHash = null;
        // RFC 5652 section 5.4 signs the DER SET OF tag, not the implicit [0].
        var encoded = signer.PeekEncodedValue().ToArray();
        var attributes = signer.ReadSetOf(Context);
        bool hasDigest = false, hasType = false;
        int budget = 128;
        while (attributes.HasData)
        {
            Check(--budget >= 0);
            var attribute = attributes.ReadSequence();
            string oid = attribute.ReadObjectIdentifier();
            var values = attribute.ReadSetOf();
            attribute.ThrowIfNotEmpty();
            if (oid == "1.2.840.113549.1.9.4")
            {
                Check(!hasDigest && CryptographicOperations.FixedTimeEquals(values.ReadOctetString(),digest));
                hasDigest = true;
            }
            else if (oid == "1.2.840.113549.1.9.3")
            {
                Check(!hasType && values.ReadObjectIdentifier() == (timestamp ? TstInfo : Data));
                hasType = true;
            }
            else if (oid == "1.2.840.113549.1.9.5")
            {
                signingTime = true;
                continue;
            }
            else if (oid == "1.2.840.113549.1.9.16.2.47")
            {
                Check(certificateHash == null);
                var binding = values.ReadSequence();
                var certificates = binding.ReadSequence();
                var first = certificates.ReadSequence();
                if (first.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence) && Algorithm(first) != Sha256)
                    throw new NotSupportedException();
                certificateHash = first.ReadOctetString();
                if (first.HasData)
                {
                    var identifier = first.ReadSequence();
                    var names = identifier.ReadSequence();
                    var directory = names.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,4,true));
                    Check(directory.ReadEncodedValue().Span.SequenceEqual(issuer.Span));
                    Check(identifier.ReadIntegerBytes().Span.SequenceEqual(serial.Span));
                    directory.ThrowIfNotEmpty();
                    names.ThrowIfNotEmpty();
                    identifier.ThrowIfNotEmpty();
                }
                if (first.HasData || certificates.HasData || binding.HasData) throw new NotSupportedException();
            }
            else continue;
            values.ThrowIfNotEmpty();
        }
        Check(hasType && hasDigest);
        encoded[0] = 0x31;
        return digest.Length switch
        {
            32 => SHA256.HashData(encoded), 48 => SHA384.HashData(encoded), _ => SHA512.HashData(encoded)
        };
    }

    // Public operation only. Compare the entire EMSA-PKCS1-v1_5 encoding
    // including padding and DigestInfo. No private-key operations in WASM.
    internal static void VerifyRsa(byte[] key,byte[] signature,byte[] digest)
    {
        var reader = new AsnReader(key,AsnEncodingRules.DER);
        var pair = reader.ReadSequence();
        reader.ThrowIfNotEmpty();
        var modulus = pair.ReadIntegerBytes().Span;
        Check((modulus[0]&128) == 0);
        if (modulus[0] == 0) modulus = modulus[1..];
        if (modulus.Length is < 256 or > 512 || (modulus[0]&128) == 0 ||
            !pair.TryReadInt32(out int exponent) || exponent != 65537) throw new NotSupportedException();
        pair.ThrowIfNotEmpty();
        Check(signature.Length == modulus.Length && (modulus[^1]&1) == 1);
        var n = new BigInteger(modulus,true,true);
        var s = new BigInteger(signature,true,true);
        Check(s < n);
        var message = BigInteger.ModPow(s,exponent,n).ToByteArray(true,true);
        var expected = new byte[modulus.Length-1]; // leading 00 omitted by BigInteger
        expected[0] = 1;
        byte[] prefix = Convert.FromHexString(digest.Length switch
        {
            32 => "3031300D060960864801650304020105000420",
            48 => "3041300D060960864801650304020205000430",
            _ => "3051300D060960864801650304020305000440"
        });
        int start = expected.Length-prefix.Length-digest.Length;
        expected.AsSpan(1,start-2).Fill(255);
        prefix.CopyTo(expected,start);
        digest.CopyTo(expected,expected.Length-digest.Length);
        Check(CryptographicOperations.FixedTimeEquals(message,expected));
    }
}
