// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlModularImage : IDisposable
{
    internal const int MaxChannelCount = 1 << 16;
    internal const long MaxChannelMoves = 1 << 22;

    private long _channelMoves;

    public JpegXlModularImage(int bitDepth)
    {
        BitDepth = bitDepth;
    }

    public int BitDepth { get; }

    public List<JpegXlModularChannel> Channels { get; } = [];

    public int MetaChannelCount { get; set; }

    public List<JpegXlModularTransform> Transforms { get; } = [];

    public JpegXlWeightedPredictorHeader WeightedPredictor { get; set; } = JpegXlWeightedPredictorHeader.Default;

    public void AddChannel(int width, int height, int horizontalShift, int verticalShift)
    {
        EnsureCanInsert(Channels.Count, 1);
        Channels.Add(new JpegXlModularChannel(width, height, horizontalShift, verticalShift));
    }

    public void InsertChannel(int index, int width, int height, int horizontalShift, int verticalShift)
    {
        EnsureCanInsert(index, 1);

        // The channel is added, then moved to its place: the list owns it from the start
        Channels.Add(new JpegXlModularChannel(width, height, horizontalShift, verticalShift));
        var channel = Channels[^1];
        Channels.RemoveAt(Channels.Count - 1);
        Channels.Insert(index, channel);
    }

    public void InsertChannels(int index, JpegXlModularChannel[] channels)
    {
        EnsureCanInsert(index, channels.Length);
        Channels.InsertRange(index, channels);
    }

    public void Dispose()
    {
        foreach (var channel in Channels)
        {
            channel.Dispose();
        }

        Channels.Clear();
    }

    private void EnsureCanInsert(int index, int count)
    {
        _channelMoves += Channels.Count - index;
        if (Channels.Count + count > MaxChannelCount || _channelMoves > MaxChannelMoves)
            throw JpegXlFormat.Unsupported("The JPEG XL image has Modular transforms that add too many channels.", "Modular transforms that add too many channels");
    }
}
