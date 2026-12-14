using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Dnet.NetWasm;

internal static class WebFontFixture
{
    internal static byte[] Wrap(byte[] source, bool version2)
    {
        static void Set16(byte[] b, int i, int n) => BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(i),(ushort)n);
        static void Set32(byte[] b, int i, int n) => BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(i),n);
        static byte[] Compress(byte[] input, bool brotli)
        {
            using var output = new MemoryStream();
            using (Stream encoder = brotli ? new BrotliStream(output,CompressionLevel.Fastest,true)
                : new ZLibStream(output,CompressionLevel.Fastest,true)) encoder.Write(input);
            return output.ToArray();
        }
        static void Length(Stream target, int value)
        {
            if (value >= 128) Length(target,value>>7);
            target.WriteByte((byte)((value&127)|128));
        }
        int count = BinaryPrimitives.ReadUInt16BigEndian(source.AsSpan(4));
        var header = new byte[version2 ? 48 : 44+count*20];
        Set32(header,0,version2 ? 0x774f4632 : 0x774f4646);
        Set32(header,4,65536);
        Set16(header,12,count);
        using var directory = new MemoryStream();
        using var payload = new MemoryStream();
        int size = 12+count*16;
        for (int i = 0; i < count; i++)
        {
            int p = 12+i*16;
            int start = BinaryPrimitives.ReadInt32BigEndian(source.AsSpan(p+8));
            int length = BinaryPrimitives.ReadInt32BigEndian(source.AsSpan(p+12));
            size += (length+3)&~3;
            byte[] data = source.AsSpan(start,length).ToArray();
            if (version2)
            {
                string tag = Encoding.ASCII.GetString(source,p,4);
                directory.WriteByte(tag is "glyf" or "loca" ? (byte)255 : (byte)63);
                directory.Write(source,p,4);
                Length(directory,length);
                directory.GetBuffer()[directory.Length-1] &= 127;
                payload.Write(data);
            }
            else
            {
                int row = 44+20*i;
                var packed = Compress(data,false);
                if (packed.Length >= length) packed = data;
                Array.Copy(source,p,header,row,4);
                Array.Copy(source,p+4,header,row+16,4);
                Set32(header,row+4,header.Length+(int)payload.Length);
                Set32(header,row+8,packed.Length);
                Set32(header,row+12,length);
                payload.Write(packed);
                while (payload.Length%4 != 0) payload.WriteByte(0);
            }
        }
        Set32(header,16,size);
        var bytes = version2 ? Compress(payload.ToArray(),true) : payload.ToArray();
        if (version2) Set32(header,20,bytes.Length);
        Set32(header,8,header.Length+(int)directory.Length+bytes.Length);
        return [.. header, .. directory.ToArray(), .. bytes];
    }
}
