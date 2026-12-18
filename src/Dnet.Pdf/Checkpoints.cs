using System.Security.Cryptography;

namespace Dnet.Pdf;

// Little-endian, length-prefixed UTF-8. Never deserialize types, identities or capabilities.
// The digest detects corruption only. Hosts must authenticate and protect the entire checkpoint.
internal static class PdfCheckpoint
{
    internal const int Limit=128*1024*1024;
    private static readonly UTF8Encoding Utf8=new(false,true);

    internal static byte[] Write(string format,Action<BinaryWriter> payload)
    {
        using var buffer=new MemoryStream();
        using var writer=new BinaryWriter(buffer,Utf8,true);
        writer.Write(Encoding.ASCII.GetBytes(format));
        payload(writer);
        if (buffer.Length>Limit-32) throw new InvalidOperationException("Checkpoint too large.");
        writer.Write(SHA256.HashData(buffer.GetBuffer().AsSpan(0,(int)buffer.Length)));
        return buffer.ToArray();
    }

    internal static T Read<T>(byte[] bytes,string format,Func<BinaryReader,T> payload)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length<format.Length+32 || bytes.Length>Limit ||
            !bytes.AsSpan().StartsWith(Encoding.ASCII.GetBytes(format)) ||
            !SHA256.HashData(bytes.AsSpan(..^32)).AsSpan().SequenceEqual(bytes.AsSpan(^32..)))
            throw new InvalidDataException("Invalid checkpoint header or digest.");
        using var input=new MemoryStream(bytes,format.Length,bytes.Length-format.Length-32,false);
        using var reader=new BinaryReader(input,Utf8);
        try
        {
            var result=payload(reader);
            if (input.Position!=input.Length) throw new InvalidDataException("Unexpected checkpoint data.");
            return result;
        }
        catch (Exception ex) when (ex is EndOfStreamException or ArgumentException)
        {
            throw new InvalidDataException("Malformed checkpoint.",ex);
        }
    }

    internal static void WriteText(BinaryWriter writer,string value)
    {
        if (writer.BaseStream.Position>Limit-32) throw new InvalidOperationException("Checkpoint too large.");
        byte[] bytes=Utf8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    internal static byte[] ReadBytes(BinaryReader reader,int maximum)
    {
        int length=reader.ReadInt32();
        if (length<0 || length>maximum || length>reader.BaseStream.Length-reader.BaseStream.Position)
            throw new InvalidDataException("Invalid checkpoint length.");
        return reader.ReadBytes(length);
    }

    internal static string ReadText(BinaryReader reader,int maximum)
    {
        var value=Utf8.GetString(ReadBytes(reader,maximum*3));
        if (value.Length>maximum) throw new InvalidDataException("Checkpoint text too long.");
        return value;
    }
}

public sealed partial class PdfHistory
{
    /// <summary>Exports the full retained timeline including redo targets and potentially removed content.
    /// The 128 MiB checkpoint is neither encrypted nor authenticated. Protect it separately.</summary>
    public byte[] ExportCheckpoint()
    {
        EnsureIdle();
        if (RetainedBytes+47L+versions.Sum(item=>16+Encoding.UTF8.GetByteCount(item.Version.Label))>PdfCheckpoint.Limit)
            throw new InvalidOperationException("Checkpoint too large.");
        return PdfCheckpoint.Write("DNET-H1",writer=>
        {
            writer.Write(versions.Count);
            writer.Write(index);
            foreach (var item in versions)
            {
                writer.Write(item.Version.Id);
                PdfCheckpoint.WriteText(writer,item.Version.Label);
                writer.Write(item.Data.Length);
                writer.Write(item.Data);
            }
        });
    }

    /// <summary>Restores an independently authenticated checkpoint. The host supplies fresh retention limits.
    /// Each PDF is opened before the history is returned. The input array is not retained.</summary>
    public static PdfHistory FromCheckpoint(byte[] checkpoint,int maxVersions=16,int maxBytes=64*1024*1024) =>
        PdfCheckpoint.Read(checkpoint,"DNET-H1",reader=>
        {
            int count=reader.ReadInt32(),selected=reader.ReadInt32();
            if (count is <1 or >1024 || count>maxVersions || (uint)selected>=count) throw new InvalidDataException();
            var history=new PdfHistory(maxVersions,maxBytes);
            long previous=0;
            int remaining=maxBytes;
            for (int i=0;i<count;i++)
            {
                long id=reader.ReadInt64();
                string label=PdfCheckpoint.ReadText(reader,256);
                if (id<=previous || string.IsNullOrWhiteSpace(label)) throw new InvalidDataException();
                var bytes=PdfCheckpoint.ReadBytes(reader,remaining);
                remaining-=bytes.Length;
                int pages=PdfDocument.OpenRevision(bytes).PageCount;
                history.versions.Add(new(new(id,label,pages,bytes.Length),bytes));
                previous=id;
            }
            history.index=selected;
            history.next=previous;
            history.RetainedBytes=maxBytes-remaining;
            return history;
        });
}

public sealed partial class PdfCollaboration
{
    /// <summary>Captures the PDF and ordered review log at one revision. Includes prior text.
    /// No connections, roles or retry keys are saved. Protect the checkpoint separately.</summary>
    public byte[] ExportCheckpoint()
    {
        lock (gate)
        {
            if (current.Length>PdfCheckpoint.Limit-47) throw new InvalidOperationException("Checkpoint too large.");
            return PdfCheckpoint.Write("DNET-R1",writer=>
            {
                writer.Write(current.Length);
                writer.Write(current);
                writer.Write(log.Count);
                foreach (var revision in log)
                {
                    PdfCheckpoint.WriteText(writer,revision.Author);
                    var (action,page,text,thread,before,area)=revision.Change;
                    writer.Write((int)action);
                    writer.Write(page);
                    writer.Write(thread);
                    PdfCheckpoint.WriteText(writer,text);
                    PdfCheckpoint.WriteText(writer,before);
                    writer.Write(area.HasValue);
                    if (area is PdfBox rect)
                    {
                        writer.Write(rect.X);
                        writer.Write(rect.Y);
                        writer.Write(rect.Width);
                        writer.Write(rect.Height);
                    }
                }
            });
        }
    }

    /// <summary>Resumes a trusted host checkpoint. Verifies discussion order against the saved PDF notes.
    /// Authenticate the checkpoint and reconnect participants with freshly assigned roles.</summary>
    public static PdfCollaboration FromCheckpoint(byte[] checkpoint,int maxBytes=64*1024*1024,int maxChanges=4096) =>
        PdfCheckpoint.Read(checkpoint,"DNET-R1",reader=>
        {
            var pdf=PdfCheckpoint.ReadBytes(reader,maxBytes);
            var doc=PdfDocument.OpenRevision(pdf);
            var room=new PdfCollaboration(pdf,maxBytes,maxChanges,pdf,doc);
            int count=reader.ReadInt32();
            if (count<0 || count>maxChanges) throw new InvalidDataException();
            var notes=new Dictionary<int,List<PdfReviewRevision>>();
            for (int i=1;i<=count;i++)
            {
                string author=PdfCheckpoint.ReadText(reader,128);
                CheckAuthor(author);
                var action=(PdfReviewAction)reader.ReadInt32();
                int page=reader.ReadInt32(),thread=reader.ReadInt32();
                if ((uint)page>=room.PageCount || action is <PdfReviewAction.Comment or >PdfReviewAction.Rotate)
                    throw new InvalidDataException();
                string text=PdfCheckpoint.ReadText(reader,4096),before=PdfCheckpoint.ReadText(reader,4096);
                PdfBox? area=reader.ReadByte() switch
                {
                    0=>null,
                    1=>new PdfBox(reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble()),
                    _=>throw new InvalidDataException()
                };
                var revision=new PdfReviewRevision(i,author,new(action,page,text,thread,before,area));
                room.log.Add(revision);
                if (action is PdfReviewAction.Comment or PdfReviewAction.Reply or PdfReviewAction.Resolve or PdfReviewAction.Reopen)
                {
                    if (!notes.TryGetValue(page,out var entries)) notes.Add(page,entries=[]);
                    entries.Add(revision);
                }
            }
            foreach (var (page,entries) in notes)
            {
                int position=doc.AnnotationCount(page)-entries.Count;
                if (position<0) throw new InvalidDataException();
                int first=position;
                using var actual=doc.Notes(page).SkipWhile(note=>note.Position<first).GetEnumerator();
                foreach (var entry in entries)
                {
                    var change=entry.Change;
                    int? reply=null;
                    if (change.Action==PdfReviewAction.Comment)
                        room.threads.Add(entry.Number,(position,false));
                    else
                    {
                        if (!room.threads.TryGetValue(change.Thread,out var root) ||
                            room.log[change.Thread-1].Change.Page!=page ||
                            root.Closed!=(change.Action==PdfReviewAction.Reopen)) throw new InvalidDataException();
                        reply=root.Position;
                        room.threads[change.Thread]=(root.Position,change.Action==PdfReviewAction.Resolve);
                    }
                    var message=change.Action switch
                    {
                        PdfReviewAction.Resolve=>"Resolved",
                        PdfReviewAction.Reopen=>"Reopened",
                        _=>change.Text
                    };
                    if (!actual.MoveNext() || actual.Current!=new PdfNote(position++,entry.Author,message,reply))
                        throw new InvalidDataException("Review notes disagree with the checkpoint.");
                }
            }
            return room;
        });
}
