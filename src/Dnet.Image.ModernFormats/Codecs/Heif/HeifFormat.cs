// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class HeifFormat
{
    public const uint Ftyp = 0x66747970;

    public const uint Meta = 0x6D657461;

    public const uint Moov = 0x6D6F6F76;

    public const uint Mdat = 0x6D646174;

    public const uint Free = 0x66726565;

    public const uint Skip = 0x736B6970;

    public const uint Uuid = 0x75756964;

    public const uint Moof = 0x6D6F6F66;

    public const uint Mvex = 0x6D766578;

    public const uint Trex = 0x74726578;

    public const uint Traf = 0x74726166;

    public const uint Tfhd = 0x74666864;

    public const uint Tfdt = 0x74666474;

    public const uint Trun = 0x7472756E;

    public const uint Hdlr = 0x68646C72;

    public const uint Pitm = 0x7069746D;

    public const uint Iloc = 0x696C6F63;

    public const uint Iinf = 0x69696E66;

    public const uint Infe = 0x696E6665;

    public const uint Iref = 0x69726566;

    public const uint Iprp = 0x69707270;

    public const uint Ipco = 0x6970636F;

    public const uint Ipma = 0x69706D61;

    public const uint Idat = 0x69646174;

    public const uint Pict = 0x70696374;

    public const uint Ispe = 0x69737065;

    public const uint Pixi = 0x70697869;

    public const uint Av1C = 0x61763143;

    public const uint Colr = 0x636F6C72;

    public const uint Irot = 0x69726F74;

    public const uint Imir = 0x696D6972;

    public const uint Clap = 0x636C6170;

    public const uint Pasp = 0x70617370;

    public const uint AuxC = 0x61757843;

    public const uint A1op = 0x61316F70;

    public const uint Lsel = 0x6C73656C;

    public const uint A1lx = 0x61316C78;

    public const uint Clli = 0x636C6C69;

    public const uint Mdcv = 0x6D646376;

    public const uint Cclv = 0x63636C76;

    public const uint Nclx = 0x6E636C78;

    public const uint Prof = 0x70726F66;

    public const uint RICC = 0x72494343;

    public const uint Av01 = 0x61763031;

    public const uint Grid = 0x67726964;

    public const uint Iden = 0x6964656E;

    public const uint Iovl = 0x696F766C;

    public const uint Exif = 0x45786966;

    public const uint Mime = 0x6D696D65;

    public const uint Dimg = 0x64696D67;

    public const uint Auxl = 0x6175786C;

    public const uint Cdsc = 0x63647363;

    public const uint Prem = 0x7072656D;

    public const uint Thmb = 0x74686D62;

    public const uint Avif = 0x61766966;

    public const uint Avis = 0x61766973;

    public const uint Mif1 = 0x6D696631;

    public const uint Msf1 = 0x6D736631;

    public const uint Miaf = 0x6D696166;

    public const uint MA1B = 0x4D413142;

    public const uint MA1A = 0x4D413141;

    public const uint Heic = 0x68656963;

    public const uint Heix = 0x68656978;

    public const uint Heim = 0x6865696D;

    public const uint Heis = 0x68656973;

    public const uint Hevc = 0x68657663;

    public const uint Hevx = 0x68657678;

    public const uint Hevm = 0x6865766D;

    public const uint Hevs = 0x68657673;

    public const uint Hvc1 = 0x68766331;

    public const uint Hev1 = 0x68657631;

    public const uint HvcC = 0x68766343;

    public const uint Mvhd = 0x6D766864;

    public const uint Trak = 0x7472616B;

    public const uint Tkhd = 0x746B6864;

    public const uint Tref = 0x74726566;

    public const uint Edts = 0x65647473;

    public const uint Elst = 0x656C7374;

    public const uint Mdia = 0x6D646961;

    public const uint Mdhd = 0x6D646864;

    public const uint Minf = 0x6D696E66;

    public const uint Stbl = 0x7374626C;

    public const uint Stsd = 0x73747364;

    public const uint Stts = 0x73747473;

    public const uint Stsc = 0x73747363;

    public const uint Stsz = 0x7374737A;

    public const uint Stz2 = 0x73747A32;

    public const uint Stco = 0x7374636F;

    public const uint Co64 = 0x636F3634;

    public const uint Auxi = 0x61757869;

    public const uint Auxv = 0x61757876;

    public const uint Iso8 = 0x69736F38;

    public const uint Vmhd = 0x766D6864;

    public const uint Dinf = 0x64696E66;

    public const uint Dref = 0x64726566;

    public const uint Url = 0x75726C20;

    public const uint Ctts = 0x63747473;

    public const uint Stss = 0x73747373;

    public const uint Ccst = 0x63637374;

    public const uint Tmap = 0x746D6170;

    public static ReadOnlySpan<byte> AlphaAuxiliaryType => "urn:mpeg:mpegB:cicp:systems:auxiliary:alpha"u8;

    public static ReadOnlySpan<byte> HevcAlphaAuxiliaryType => "urn:mpeg:hevc:2015:auxid:1"u8;

    public static ReadOnlySpan<byte> XmpContentType => "application/rdf+xml"u8;

    public static string ToText(uint code)
    {
        Span<char> text = stackalloc char[4];
        for (var i = 0; i < 4; i++)
        {
            var c = (char)((code >> (24 - (8 * i))) & 0xFF);
            text[i] = c is >= ' ' and < (char)127 ? c : '?';
        }

        return new string(text);
    }
}
