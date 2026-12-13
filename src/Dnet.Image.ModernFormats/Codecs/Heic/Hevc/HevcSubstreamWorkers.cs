// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcSubstreamWorkers : IDisposable
{
    private readonly AllocationScope _scope;
    private readonly List<HevcCabacDecoder> _cabac = [];
    private readonly List<HevcSliceScratch> _scratch = [];

    public HevcSubstreamWorkers(AllocationScope scope)
    {
        _scope = scope;
    }

    public AllocationScope Scope => _scope;

    public HevcCabacDecoder GetCabac(int worker) => _cabac[worker];

    public HevcSliceScratch GetScratch(int worker) => _scratch[worker];

    public void Prepare(int workers, bool inter)
    {
        while (_scratch.Count < workers)
        {
            _scratch.Add(new HevcSliceScratch(_scope));
            _cabac.Add(new HevcCabacDecoder());
        }

        if (inter)
        {
            for (var i = 0; i < workers; i++)
            {
                _scratch[i].RentInterBuffers();
            }
        }
    }

    public void Dispose()
    {
        foreach (var scratch in _scratch)
        {
            scratch.Dispose();
        }

        _scratch.Clear();
        _cabac.Clear();
    }
}
