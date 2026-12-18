using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Docling;

// Only reachable through the opt-in .NET entry point. The browser build
// verifies detached signatures without loading a platform certificate store.
internal sealed class PdfTrust : IDisposable
{
    private readonly X509Certificate2Collection roots = [];
    private readonly DateTime time;

    private readonly PdfRevocation? revocations;

    internal PdfTrust(IReadOnlyList<byte[]> trustedRoots,DateTimeOffset verificationTime,IReadOnlyList<byte[]>? revocationLists)
    {
        time = verificationTime.UtcDateTime;
        if (revocationLists != null) revocations = new PdfRevocation(revocationLists,verificationTime);
        if (trustedRoots.Count is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(trustedRoots));
        int budget = 4*1024*1024;
        try
        {
            foreach (var bytes in trustedRoots)
            {
                if (bytes == null || (budget -= bytes.Length) < 0) throw new ArgumentException("Invalid root certificate.",nameof(trustedRoots));
                var root = X509CertificateLoader.LoadCertificate(bytes);
                roots.Add(root);
                if (!root.RawDataMemory.Span.SequenceEqual(bytes) ||
                    root.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault()?.CertificateAuthority != true)
                    throw new ArgumentException("Expected a DER CA certificate.",nameof(trustedRoots));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private readonly X509Certificate2Collection embedded = [];

    internal void AddEvidence(string type,ReadOnlyMemory<byte> bytes)
    {
        if (type != "/Certs") { revocations?.Add(bytes); return; }
        try
        {
            var certificate = X509CertificateLoader.LoadCertificate(bytes.Span);
            if (certificate.RawDataMemory.Span.SequenceEqual(bytes.Span)) embedded.Add(certificate);
            else certificate.Dispose();
        }
        catch (CryptographicException) { }
    }

    internal (string Chain,string? Revocation) Check(ReadOnlyMemory<byte> signer,IReadOnlyList<ReadOnlyMemory<byte>> intermediates,
        DateTimeOffset? timestamp,IReadOnlyList<string>? requiredChain)
    {
        string? revocation = revocations == null ? null : "unknown";
        string status = CheckChain(signer,intermediates,timestamp,requiredChain,ref revocation);
        return (status,revocation);
    }

    private string CheckChain(ReadOnlyMemory<byte> signer,IReadOnlyList<ReadOnlyMemory<byte>> intermediates,
        DateTimeOffset? timestamp,IReadOnlyList<string>? requiredChain,ref string? revocation)
    {
        var extra = new X509Certificate2Collection();
        try
        {
            using var leaf = X509CertificateLoader.LoadCertificate(signer.Span);
            if (!leaf.RawDataMemory.Span.SequenceEqual(signer.Span)) return "untrusted";
            const X509KeyUsageFlags signing = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation;
            if (leaf.Extensions.OfType<X509BasicConstraintsExtension>().Any(e => e.CertificateAuthority) ||
                leaf.Extensions.OfType<X509KeyUsageExtension>().Any(e => (e.KeyUsages & signing) == 0)) return "usage-invalid";
            var instant = timestamp?.UtcDateTime ?? time;
            if (instant > time || instant < leaf.NotBefore.ToUniversalTime() || instant > leaf.NotAfter.ToUniversalTime()) return "time-invalid";
            const string tsa = "1.3.6.1.5.5.7.3.8";
            var usages = leaf.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
            if (timestamp != null && (usages == null || !usages.Critical || usages.EnhancedKeyUsages.Count != 1 ||
                usages.EnhancedKeyUsages[0].Value != tsa)) return "usage-invalid";
            if (timestamp == null && usages?.EnhancedKeyUsages.Cast<Oid>().Any(o=>o.Value == tsa) == true) return "usage-invalid";
            using var chain = new X509Chain();
            var policy = chain.ChainPolicy;
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.AddRange(roots);
            policy.VerificationTime = instant;
            if (timestamp != null) policy.ApplicationPolicy.Add(new Oid(tsa));
            policy.DisableCertificateDownloads = true;
            policy.RevocationMode = X509RevocationMode.NoCheck;
            foreach (var cert in intermediates) extra.Add(X509CertificateLoader.LoadCertificate(cert.Span));
            policy.ExtraStore.AddRange(extra);
            policy.ExtraStore.AddRange(embedded);
            if (!chain.Build(leaf) || chain.ChainElements.Count < 2) return "untrusted";
            if (requiredChain!=null)
            {
                if (chain.ChainElements.Count!=requiredChain.Count+2) return "untrusted";
                for (int i=0;i<requiredChain.Count;i++)
                    if (chain.ChainElements[i+1].Certificate.GetCertHashString(HashAlgorithmName.SHA256)!=requiredChain[i])
                        return "untrusted";
            }
            var anchor = chain.ChainElements[^1].Certificate.RawDataMemory;
            foreach (var root in roots)
            {
                if (!anchor.Span.SequenceEqual(root.RawDataMemory.Span)) continue;
                if (revocations == null) return "trusted";
                revocation = revocations.Check(chain);
                return revocation switch { "good" => "trusted", "revoked" => "revoked", _ => "revocation-unknown" };
            }
            return "untrusted";
        }
        catch (NotSupportedException) { return "unavailable"; }
        catch (CryptographicException) { return "untrusted"; }
        finally
        {
            foreach (var cert in extra) cert.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var root in roots) root.Dispose();
        foreach (var cert in embedded) cert.Dispose();
    }
}
