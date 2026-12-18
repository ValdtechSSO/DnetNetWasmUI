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

    internal readonly record struct RsaScheme(HashAlgorithmName Digest,bool Pss);

    // RFC 4055: an absent PSS digest or mask implies SHA-1, which is outside
    // this profile. Require matching SHA-2 MGF1 and a digest-length salt.
    internal static RsaScheme SignatureAlgorithm(AsnReader parent,HashAlgorithmName? cmsDigest = null)
    {
        var alg = parent.ReadSequence();
        string oid = alg.ReadObjectIdentifier();
        bool pss = oid == "1.2.840.113549.1.1.10";
        HashAlgorithmName digest;
        if (pss)
        {
            var parameters = alg.ReadSequence();
            var hash = parameters.ReadSequence(Context);
            digest = Digest(Algorithm(hash));
            hash.ThrowIfNotEmpty();
            var mask = parameters.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,1,true));
            var mgf = mask.ReadSequence();
            if (mgf.ReadObjectIdentifier() != "1.2.840.113549.1.1.8" || Digest(Algorithm(mgf)) != digest)
                throw new NotSupportedException();
            mgf.ThrowIfNotEmpty();
            mask.ThrowIfNotEmpty();
            var salt = parameters.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,2,true));
            if (!salt.TryReadInt32(out int size) || size != (digest == HashAlgorithmName.SHA256 ? 32 :
                    digest == HashAlgorithmName.SHA384 ? 48 : 64)) throw new NotSupportedException();
            salt.ThrowIfNotEmpty();
            // The default trailerField (1) must be omitted in DER.
            parameters.ThrowIfNotEmpty();
        }
        else
        {
            digest = oid switch
            {
                Rsa when cmsDigest.HasValue => cmsDigest.Value,
                "1.2.840.113549.1.1.11" => HashAlgorithmName.SHA256,
                "1.2.840.113549.1.1.12" => HashAlgorithmName.SHA384,
                "1.2.840.113549.1.1.13" => HashAlgorithmName.SHA512,
                _ => throw new NotSupportedException()
            };
            if (alg.HasData) alg.ReadNull();
        }
        alg.ThrowIfNotEmpty();
        if (cmsDigest.HasValue && digest != cmsDigest.Value) throw new NotSupportedException();
        return new(digest,pss);
    }

    internal sealed record Verified(ReadOnlyMemory<byte> Certificate,byte[] Signature,AsnReader? Unsigned,DateTimeOffset? Time,
        bool CertificateBound,bool SigningTime,string DigestName,string? ImprintDigest,string? TimestampPolicy,bool Pss,
        string? CertificateDigest,List<string>? RequiredChain,ReadOnlyMemory<byte> Token,bool UnorderedCertificates);

    private sealed record ChainBinding(byte[] Identifier,ReadOnlyMemory<byte> Issuer,ReadOnlyMemory<byte> Serial)
    {
        internal string? CertificateId { get; set; }
    }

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
        ReadOnlyMemory<byte>? tsaName = null;
        byte[] digest;
        if (timestamp)
        {
            Check(version == 3);
            var wrapperContent = payload.ReadSequence(Context);
            var content = wrapperContent.ReadOctetString();
            wrapperContent.ThrowIfNotEmpty();
            time = CheckImprint(content,hash,out policy,out imprint,out tsaName);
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
        (HashAlgorithmName Algorithm,byte[] Bytes)? certificateHash = null;
        bool signingTime = false;
        List<ChainBinding>? bindings=null;
        byte[]? legacyIdentifier=null;
        if (signer.PeekTag().HasSameClassAndValue(Context))
            digest = SignedAttributes(signer,digest,timestamp,issuer,serial,out certificateHash,out signingTime,out bindings,out legacyIdentifier);
        if (timestamp && certificateHash == null && legacyIdentifier == null) throw new NotSupportedException();
        var scheme = SignatureAlgorithm(signer,digestName);
        var signature = signer.ReadOctetString();
        var unsigned = signer.HasData ? signer.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific,1,true)) : null;
        signer.ThrowIfNotEmpty();

        ReadOnlyMemory<byte>? certificate = null;
        int remaining = 32;
        bool unordered=false;
        ReadOnlyMemory<byte> previous=default;
        while (certificates.HasData)
        {
            if (--remaining < 0) throw new NotSupportedException();
            var der = certificates.PeekEncodedValue();
            if (previous.Span.SequenceCompareTo(der.Span)>0) unordered=true;
            previous=der;
            var cert = certificates.ReadSequence();
            var body = cert.ReadSequence();
            if (body.PeekTag().HasSameClassAndValue(Context)) body.ReadSequence(Context);
            var number = body.ReadIntegerBytes();
            body.ReadSequence(); // certificate signature algorithm
            var distinguishedName = body.ReadEncodedValue();
            if (!number.Span.SequenceEqual(serial.Span) || !distinguishedName.Span.SequenceEqual(issuer.Span))
            {
                if (bindings!=null)
                {
                    foreach (var binding in bindings)
                    {
                        if (!number.Span.SequenceEqual(binding.Serial.Span) ||
                            !distinguishedName.Span.SequenceEqual(binding.Issuer.Span)) continue;
                        Check(binding.CertificateId==null && SHA1.HashData(der.Span).AsSpan().SequenceEqual(binding.Identifier));
                        binding.CertificateId=Convert.ToHexString(SHA256.HashData(der.Span));
                    }
                }
                intermediates?.Add(der);
                continue;
            }
            Check(certificate == null);
            body.ReadSequence(); // validity
            var subject = body.ReadEncodedValue();
            if (tsaName.HasValue) Check(tsaName.Value.Span.SequenceEqual(subject.Span));
            var spki = body.ReadSequence();
            if (Algorithm(spki) != Rsa) throw new NotSupportedException();
            byte[] key = spki.ReadBitString(out int unused);
            Check(unused == 0);
            spki.ThrowIfNotEmpty();
            cert.ReadSequence();
            cert.ReadBitString(out _);
            cert.ThrowIfNotEmpty();
            VerifyRsa(key,signature,digest,scheme);
            // RFC 5816 allows both attributes. Check each independently against the
            // same signer. SHA-1 is confined to the legacy certificate identifier.
            if (legacyIdentifier!=null)
                Check(SHA1.HashData(der.Span).AsSpan().SequenceEqual(legacyIdentifier));
            if (certificateHash is { } bindingHash)
                Check(Hash(bindingHash.Algorithm,der.ToArray()).AsSpan().SequenceEqual(bindingHash.Bytes));
            certificate = der;
        }
        return new(certificate ?? throw new InvalidDataException("Missing signer certificate."),signature,unsigned,time,
            certificateHash != null || legacyIdentifier!=null,signingTime,digestName.Name!,imprint,policy,scheme.Pss,
            certificateHash?.Algorithm.Name ?? (legacyIdentifier!=null ? "SHA1" : null),bindings?.ConvertAll(b=>b.CertificateId ??
                throw new InvalidDataException("Missing timestamp chain certificate.")),timestamp ? contents[..length] : default,unordered);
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
    private static DateTimeOffset CheckImprint(byte[] data,Func<HashAlgorithmName,byte[]> hash,out string policy,out string imprintDigest,
        out ReadOnlyMemory<byte>? tsaName)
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
        tsaName = null;
        if (info.HasData && info.PeekTag().HasSameClassAndValue(Context))
        {
            // RFC 3161 section 2.4.2. A directoryName must identify the TSA
            // that signed the token, independently of ESSCertIDv2.
            var name = info.ReadSequence(Context);
            var directory = new Asn1Tag(TagClass.ContextSpecific,4,true);
            if (!name.PeekTag().HasSameClassAndValue(directory)) throw new NotSupportedException();
            var value = name.ReadSequence(directory);
            tsaName = value.ReadEncodedValue();
            value.ThrowIfNotEmpty();
            name.ThrowIfNotEmpty();
        }
        if (info.HasData) throw new NotSupportedException(); // timestamp extensions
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
        ReadOnlyMemory<byte> issuer,ReadOnlyMemory<byte> serial,out (HashAlgorithmName Algorithm,byte[] Bytes)? certificateHash,out bool signingTime,
        out List<ChainBinding>? chain,out byte[]? legacyIdentifier)
    {
        legacyIdentifier=null;
        chain=null;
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
            else if (oid == "1.2.840.113549.1.9.16.2.47" || timestamp && oid == "1.2.840.113549.1.9.16.2.12")
            {
                var binding = values.ReadSequence();
                var certificates = binding.ReadSequence();
                var first = certificates.ReadSequence();
                bool legacy=oid=="1.2.840.113549.1.9.16.2.12";
                if (legacy)
                {
                    Check(legacyIdentifier==null);
                    legacyIdentifier=first.ReadOctetString();
                    Check(legacyIdentifier.Length==20);
                }
                else
                {
                    Check(certificateHash==null);
                    var hash=first.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence) ? Digest(Algorithm(first)) : HashAlgorithmName.SHA256;
                    certificateHash=(hash,first.ReadOctetString());
                }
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
                // Accept the ordered full intermediate list used by legacy TSAs.
                // Require both an identifier and issuer/serial for each CA and
                // constrain the subsequent trust walk to these exact certificates.
                while (timestamp && certificates.HasData)
                {
                    if (!legacy || chain?.Count>=11) throw new NotSupportedException();
                    var item=certificates.ReadSequence();
                    var id=item.ReadOctetString();
                    Check(id.Length==20);
                    var identifier=item.ReadSequence();
                    var names=identifier.ReadSequence();
                    var directory=names.ReadSequence(new Asn1Tag(TagClass.ContextSpecific,4,true));
                    (chain ??= []).Add(new(id,directory.ReadEncodedValue(),identifier.ReadIntegerBytes()));
                    directory.ThrowIfNotEmpty();
                    names.ThrowIfNotEmpty();
                    identifier.ThrowIfNotEmpty();
                    item.ThrowIfNotEmpty();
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

    // Public operation only. No private-key operations in WASM.
    internal static void VerifyRsa(byte[] key,byte[] signature,byte[] digest,RsaScheme scheme)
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
        if (scheme.Pss)
        {
            // RFC 8017 section 9.1.2. The modulus check above fixes emBits to 8*k-1.
            var encoded = new byte[modulus.Length];
            message.CopyTo(encoded,encoded.Length-message.Length);
            Check(encoded[^1] == 0xbc && (encoded[0]&128) == 0);
            int length = digest.Length;
            var db = encoded.AsSpan(0,encoded.Length-length-1);
            var h = encoded.AsSpan(db.Length,length);
            byte[] seed = new byte[length+4];
            h.CopyTo(seed);
            for (int i = 0; i < db.Length; i += length)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(seed.AsSpan(length),i/length);
                var mask = Hash(scheme.Digest,seed);
                for (int j = 0; j < mask.Length && i+j < db.Length; j++) db[i+j] ^= mask[j];
            }
            db[0] &= 127;
            int delimiter = db.Length-length-1;
            Check(!db[..delimiter].ContainsAnyExcept((byte)0) && db[delimiter] == 1);
            byte[] input = new byte[8+2*length];
            digest.CopyTo(input,8);
            db[^length..].CopyTo(input.AsSpan(8+length));
            Check(CryptographicOperations.FixedTimeEquals(h,Hash(scheme.Digest,input)));
            return;
        }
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
