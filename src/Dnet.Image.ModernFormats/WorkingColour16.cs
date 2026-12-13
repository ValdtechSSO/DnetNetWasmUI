using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    // One set per operation, shared by every frame. Arbitrary user profiles never
    // enter a global cache. Identical channels share the full precision tables.
    private sealed class WorkingIcc
    {
        internal readonly double[] Matrix;
        internal readonly double[][] Linear;
        internal readonly CurveEncoder16[] Encoders;

        internal WorkingIcc(MatrixProfile profile)
        {
            Matrix = profile.Matrix;
            Linear = new double[3][];
            Encoders = new CurveEncoder16[3];
            ToneCurve[] curves = [profile.Red, profile.Green, profile.Blue];
            for (int i = 0; i < curves.Length; i++)
            {
                int j = 0;
                while (curves[i] != curves[j]) j++;
                Linear[i] = i == j ? curves[i].Decode16() : Linear[j];
                Encoders[i] = i == j ? new CurveEncoder16(curves[i]) : Encoders[j];
            }
        }
    }

    private readonly struct WorkingColour
    {
        internal readonly byte Transfer;
        internal readonly WorkingIcc? Icc;

        internal WorkingColour(byte transfer, WorkingIcc? icc = null)
        {
            Transfer = transfer;
            Icc = icc;
        }

        internal ReadOnlySpan<double> Linear(int channel) =>
            Icc == null ? CicpTransfer.GetDecode16(Transfer) : Icc.Linear[channel];

        internal ushort Encode(int channel, double value) =>
            Icc != null ? Icc.Encoders[channel].Encode(value) :
            Transfer == CicpTransfer.Pq ? PqEncoder.Encode(value) :
            RoundSample(65535 * CicpTransfer.Encode(Transfer, value));

        internal bool SameCurve(int a, int b) => Icc == null || Icc.Linear[a] == Icc.Linear[b];
    }

    private WorkingColour WorkingSpace()
    {
        if (!Metadata.Icc.IsEmpty)
        {
            if (IsHdr) throw new NotSupportedException("An SDR matrix profile cannot override PQ or HLG.");
            try { return new WorkingColour(0, new WorkingIcc(MatrixProfile.Load(Metadata.Icc))); }
            catch (InvalidDataException e) { throw new NotSupportedException("Invalid embedded RGB matrix profile.", e); }
        }
        byte transfer = TransferOrSrgb;
        if (!CicpTransfer.IsSupported(transfer)) throw new NotSupportedException("Unsupported CICP transfer curve.");
        return new WorkingColour(transfer);
    }
}
