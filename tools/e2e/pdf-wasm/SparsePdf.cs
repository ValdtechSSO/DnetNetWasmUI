using System;
using System.IO;
using System.Text;

// Two real pages and a virtual 192 MiB content stream on the first.
// Never allocate the skipped data, even inside browser tests.
internal sealed class SparsePdf : Stream
{
    private const int Size=192*1024*1024;
    private readonly byte[] head,tail;
    internal int BytesRead { get; private set; }

    internal SparsePdf()
    {
        var text=new StringBuilder("%PDF-1.7\n");
        var offsets=new int[7];
        int gap=0;
        void Add(int id,string body)
        {
            offsets[id]=text.Length+gap;
            text.Append($"{id} 0 obj\n{body}\nendobj\n");
        }
        Add(1,"<< /Type /Catalog /Pages 2 0 R >>");
        Add(2,"<< /Type /Pages /Count 2 /MediaBox [0 0 300 200] /Kids [3 0 R 5 0 R] >>");
        Add(3,"<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>");
        offsets[4]=text.Length;
        text.Append($"4 0 obj\n<< /Length {Size} >>\nstream\n");
        head=Encoding.ASCII.GetBytes("prefix"+text);
        gap=text.Length+Size;
        text.Clear().Append("\nendstream\nendobj\n");
        Add(5,"<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>");
        const string ops="0 0 1 rg 0 0 300 200 re f";
        Add(6,$"<< /Length {ops.Length} >>\nstream\n{ops}\nendstream");
        int xref=text.Length+gap;
        text.Append("xref\n0 7\n0000000000 65535 f \n");
        for (int i=1;i<7;i++) text.Append($"{offsets[i]:D10} 00000 n \n");
        tail=Encoding.ASCII.GetBytes(text.Append($"trailer\n<< /Root 1 0 R /Size 7 >>\nstartxref\n{xref}\n%%EOF\n").ToString());
        Position=6;
    }

    public override long Position { get; set; }
    public override long Length=>head.Length+Size+tail.Length;
    public override bool CanSeek=>true;
    public override bool CanRead=>true;
    public override bool CanWrite=>false;
    public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
    public override int Read(Span<byte> buffer)
    {
        int count=(int)Math.Min(buffer.Length,Length-Position);
        BytesRead+=count;
        if (BytesRead>128*1024) throw new InvalidOperationException("Unexpected full scan.");
        for (int i=0;i<count;i++,Position++)
            buffer[i]=Position<head.Length ? head[Position] :
                Position<head.Length+Size ? (byte)' ' : tail[Position-head.Length-Size];
        return count;
    }
    public override void Flush() { }
    public override long Seek(long offset,SeekOrigin origin)=>Position=offset+(origin==SeekOrigin.Begin ? 0 : origin==SeekOrigin.End ? Length : Position);
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
}
