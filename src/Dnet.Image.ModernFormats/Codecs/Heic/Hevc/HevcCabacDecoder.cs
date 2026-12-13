// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcCabacDecoder
{
    private readonly byte[] _contexts = new byte[HevcContextLayout.Count];
    private byte[] _data = [];
    private int _position;
    private int _end;
    private HevcCabacEngine _engine;

    public Span<byte> Contexts => _contexts;

    public ref HevcCabacEngine Engine => ref _engine;

    public long BitPosition => ((long)_position << 3) - _engine.ExtraBits;

    public void InitializeContexts(int initType, int sliceQpY)
    {
        var initValues = initType switch
        {
            0 => HevcCabacTables.InitValues0,
            1 => HevcCabacTables.InitValues1,
            _ => HevcCabacTables.InitValues2,
        };
        var qp = Math.Clamp(sliceQpY, 0, 51);
        for (var i = 0; i < _contexts.Length; i++)
        {
            // Equations 9-4 to 9-6
            var initValue = initValues[i];
            var slopeIdx = initValue >> 4;
            var offsetIdx = initValue & 15;
            var m = (slopeIdx * 5) - 45;
            var n = (offsetIdx << 3) - 16;
            var preCtxState = Math.Clamp(((m * qp) >> 4) + n, 1, 126);
            var valMps = preCtxState <= 63 ? 0 : 1;
            var pStateIdx = valMps is not 0 ? preCtxState - 64 : 63 - preCtxState;
            _contexts[i] = (byte)((pStateIdx << 1) | valMps);
        }
    }

    public void Initialize(byte[] data, int position, int end)
    {
        _data = data;
        _position = position;
        _end = end;
        _engine.Range = 510;

        // ivlOffset is read_bits( 9 )
        (_engine.Offset, _engine.ExtraBits) = Refill(0, -9);
        if ((_engine.Offset >> _engine.ExtraBits) >= 510)
            throw HevcErrors.Invalid("the arithmetic codeword of a slice segment starts with a forbidden value.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int DecodeDecision(int ctxIdx) => _engine.DecodeDecision(_contexts, ctxIdx, this);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int DecodeBypass() => _engine.DecodeBypass(this);

    public int DecodeBypassBits(int count) => _engine.DecodeBypassBits(count, this);

    public int DecodeTerminate()
    {
        ref var engine = ref _engine;
        engine.Range -= 2;
        var scaledRange = (ulong)engine.Range << engine.ExtraBits;
        if (engine.Offset >= scaledRange)
        {
            // The last bit read into ivlOffset is rbsp_stop_one_bit or alignment_bit_equal_to_one, and the bit that an
            // encoder writes after pcm_flag (clause 9.3.5.6). It is checked in the data: a bypass bin may have changed it
            // in ivlOffset since it was read
            var lastBit = BitPosition - 1;
            if (((_data[(int)(lastBit >> 3)] >> (7 - (int)(lastBit & 7))) & 1) is 0)
                throw HevcErrors.Invalid("an arithmetic codeword does not end with a bit equal to 1.");

            return 1;
        }

        if (engine.Range < 256)
        {
            engine.Range <<= 1;
            if (--engine.ExtraBits < 0)
            {
                (engine.Offset, engine.ExtraBits) = Refill(engine.Offset, engine.ExtraBits);
            }
        }

        return 0;
    }

    public void SaveContexts(Span<byte> destination) => _contexts.CopyTo(destination);

    public void LoadContexts(ReadOnlySpan<byte> source) => source.CopyTo(_contexts);

    internal (ulong Offset, int ExtraBits) Refill(ulong offset, int extraBits)
    {
        do
        {
            if (_position >= _end)
                throw HevcErrors.Truncated();

            offset = (offset << 8) | _data[_position++];
            extraBits += 8;
        }
        while (extraBits < 0);

        return ReadAhead(offset, extraBits);
    }

    internal (ulong Offset, int ExtraBits) ReadAhead(ulong offset, int extraBits)
    {
        while (extraBits <= 32 && _position < _end)
        {
            offset = (offset << 8) | _data[_position++];
            extraBits += 8;
        }

        return (offset, extraBits);
    }
}
