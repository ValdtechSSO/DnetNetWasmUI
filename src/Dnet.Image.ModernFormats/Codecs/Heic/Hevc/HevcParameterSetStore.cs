// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Security.Cryptography;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcParameterSetStore
{
    private const int DigestLength = 32;

    private readonly HevcVideoParameterSet?[] _vps = new HevcVideoParameterSet?[HevcConstants.MaxVpsCount];
    private readonly HevcSequenceParameterSet?[] _sps = new HevcSequenceParameterSet?[HevcConstants.MaxSpsCount];
    private readonly HevcPictureParameterSet?[] _pps = new HevcPictureParameterSet?[HevcConstants.MaxPpsCount];
    private readonly byte[] _vpsDigests = new byte[HevcConstants.MaxVpsCount * DigestLength];
    private readonly byte[] _spsDigests = new byte[HevcConstants.MaxSpsCount * DigestLength];
    private readonly byte[] _ppsDigests = new byte[HevcConstants.MaxPpsCount * DigestLength];

    public void CopyFrom(HevcParameterSetStore other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other._vps.CopyTo(_vps, 0);
        other._sps.CopyTo(_sps, 0);
        other._pps.CopyTo(_pps, 0);
        other._vpsDigests.CopyTo(_vpsDigests, 0);
        other._spsDigests.CopyTo(_spsDigests, 0);
        other._ppsDigests.CopyTo(_ppsDigests, 0);
    }

    public HevcVideoParameterSet? GetVps(int id) => _vps[id];

    public HevcSequenceParameterSet? GetSps(int id) => _sps[id];

    public HevcPictureParameterSet? GetPps(int id) => _pps[id];

    public void AddVps(ReadOnlySpan<byte> rbsp)
    {
        var vps = HevcVideoParameterSet.Parse(rbsp);
        if (IsNew(rbsp, _vpsDigests, vps.VideoParameterSetId, _vps[vps.VideoParameterSetId] is not null))
        {
            _vps[vps.VideoParameterSetId] = vps;
        }
    }

    public void AddSps(ReadOnlySpan<byte> rbsp)
    {
        var sps = HevcSequenceParameterSet.ParseRbsp(rbsp);
        if (IsNew(rbsp, _spsDigests, sps.SeqParameterSetId, _sps[sps.SeqParameterSetId] is not null))
        {
            _sps[sps.SeqParameterSetId] = sps;
        }
    }

    public void AddPps(ReadOnlySpan<byte> rbsp)
    {
        var pps = HevcPictureParameterSet.ParseRbsp(rbsp);
        if (IsNew(rbsp, _ppsDigests, pps.PicParameterSetId, _pps[pps.PicParameterSetId] is not null))
        {
            _pps[pps.PicParameterSetId] = pps;
        }
    }

    // Compares the content of a parameter set with the content of the one that has its identifier, by a digest of their
    // payloads, and remembers the digest of a new content
    private static bool IsNew(ReadOnlySpan<byte> rbsp, byte[] digests, int id, bool exists)
    {
        Span<byte> digest = stackalloc byte[DigestLength];
        SHA256.HashData(rbsp, digest);
        var stored = digests.AsSpan(id * DigestLength, DigestLength);
        if (exists && digest.SequenceEqual(stored))
            return false;

        digest.CopyTo(stored);
        return true;
    }
}
