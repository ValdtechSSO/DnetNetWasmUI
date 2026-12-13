using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dnet.Docling;

// Only reachable through the opt-in .NET entry point. The browser build
// verifies detached signatures without loading a platform certificate store.
internal sealed class PdfTrust : IDisposable
{
    private readonly X509Certificate2Collection roots = [];
    private readonly DateTime time;

    internal PdfTrust(IReadOnlyList<byte[]> trustedRoots,DateTimeOffset verificationTime)
    {
        time = verificationTime.UtcDateTime;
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

    internal string Check(ReadOnlyMemory<byte> signer,IReadOnlyList<ReadOnlyMemory<byte>> intermediates)
    {
        var extra = new X509Certificate2Collection();
        try
        {
            using var leaf = X509CertificateLoader.LoadCertificate(signer.Span);
            if (!leaf.RawDataMemory.Span.SequenceEqual(signer.Span)) return "untrusted";
            const X509KeyUsageFlags signing = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation;
            if (leaf.Extensions.OfType<X509BasicConstraintsExtension>().Any(e => e.CertificateAuthority) ||
                leaf.Extensions.OfType<X509KeyUsageExtension>().Any(e => (e.KeyUsages & signing) == 0)) return "usage-invalid";
            if (time < leaf.NotBefore.ToUniversalTime() || time > leaf.NotAfter.ToUniversalTime()) return "time-invalid";
            using var chain = new X509Chain();
            var policy = chain.ChainPolicy;
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.AddRange(roots);
            policy.VerificationTime = time;
            policy.DisableCertificateDownloads = true;
            policy.RevocationMode = X509RevocationMode.NoCheck;
            foreach (var cert in intermediates) extra.Add(X509CertificateLoader.LoadCertificate(cert.Span));
            policy.ExtraStore.AddRange(extra);
            if (!chain.Build(leaf) || chain.ChainElements.Count < 2) return "untrusted";
            var anchor = chain.ChainElements[^1].Certificate.RawDataMemory;
            foreach (var root in roots)
                if (anchor.Span.SequenceEqual(root.RawDataMemory.Span)) return "trusted";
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
    }
}
