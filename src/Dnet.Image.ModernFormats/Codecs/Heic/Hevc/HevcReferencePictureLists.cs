// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcReferencePictureLists
{
    public const int MaxEntries = 16;

    private readonly HevcPicture?[] _pictures = new HevcPicture?[2 * MaxEntries];
    private readonly int[] _poc = new int[2 * MaxEntries];
    private readonly bool[] _isLongTerm = new bool[2 * MaxEntries];
    private readonly int[] _count = new int[2];

    public bool NoBackwardPredFlag { get; private set; }

    public HevcPicture? CollocatedPicture { get; set; }

    public int GetCount(int list) => _count[list];

    public HevcPicture GetPicture(int list, int refIdx) => _pictures[(list * MaxEntries) + refIdx]!;

    public int GetPoc(int list, int refIdx) => _poc[(list * MaxEntries) + refIdx];

    public bool IsLongTerm(int list, int refIdx) => _isLongTerm[(list * MaxEntries) + refIdx];

    public void Add(int list, HevcPicture picture, bool isLongTerm)
    {
        var index = (list * MaxEntries) + _count[list]++;
        _pictures[index] = picture;
        _poc[index] = picture.PicOrderCntVal;
        _isLongTerm[index] = isLongTerm;
    }

    public void Complete(int picOrderCntVal)
    {
        var noBackwardPred = true;
        for (var list = 0; list < 2; list++)
        {
            for (var i = 0; i < _count[list]; i++)
            {
                noBackwardPred &= _poc[(list * MaxEntries) + i] <= picOrderCntVal;
            }
        }

        NoBackwardPredFlag = noBackwardPred;
    }
}
