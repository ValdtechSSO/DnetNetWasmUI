namespace Dnet.Pdf;

/// <summary>Retained edit snapshot. Identifiers are local to one history and never reused.</summary>
public sealed record PdfVersion(long Id,string Label,int PageCount,int Bytes);

/// <summary>Bounded, in-memory history of complete PDF snapshots. Old snapshots may contain
/// removed data. Discard history after sensitive edits. Checkpoints require trusted storage. No thread synchronization.</summary>
public sealed partial class PdfHistory
{
    private sealed record Snapshot(PdfVersion Version,byte[] Data);
    private readonly List<Snapshot> versions=[];
    private readonly int maxVersions,maxBytes;
    private long next;
    private int index;
    private bool editing;

    /// <summary>Starts with an independent copy of the input. The byte limit includes the current version.</summary>
    public PdfHistory(ReadOnlySpan<byte> pdf,int maxVersions=16,int maxBytes=64*1024*1024)
        : this(maxVersions,maxBytes)
    {
        CheckSize(pdf.Length);
        var doc=PdfDocument.Open(pdf);
        versions.Add(new(new(++next,"Original",doc.PageCount,pdf.Length),pdf.ToArray()));
        RetainedBytes=pdf.Length;
    }

    private PdfHistory(int maxVersions,int maxBytes)
    {
        if (maxVersions is <1 or >1024 || maxBytes<1) throw new ArgumentOutOfRangeException(nameof(maxVersions));
        this.maxVersions=maxVersions;
        this.maxBytes=maxBytes;
    }

    /// <summary>Current version metadata.</summary>
    public PdfVersion Current=>versions[index].Version;
    /// <summary>Retained versions, oldest first, including redo targets.</summary>
    public IReadOnlyList<PdfVersion> Versions=>versions.Select(v=>v.Version).ToArray();
    /// <summary>Total bytes in retained PDF snapshots.</summary>
    public int RetainedBytes { get; private set; }
    /// <summary>Whether an earlier version is retained.</summary>
    public bool CanUndo=>index>0;
    /// <summary>Whether a later version is retained.</summary>
    public bool CanRedo=>index+1<versions.Count;
    /// <summary>Returns a copy of the current file.</summary>
    public byte[] Save()=>versions[index].Data.ToArray();

    /// <summary>Applies an edit to a private working copy. Failure leaves the timeline unchanged.
    /// Committing a new edit discards redo targets and evicts the oldest snapshots as necessary.</summary>
    public PdfVersion Commit(string label,Action<PdfDocument> edit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(edit);
        if (label.Length>256) throw new ArgumentOutOfRangeException(nameof(label));
        EnsureIdle();
        var copy=PdfDocument.Open(versions[index].Data);
        editing=true;
        try { edit(copy); }
        finally { editing=false; }
        var bytes=copy.Save();
        CheckSize(bytes.Length);
        if (bytes.AsSpan().SequenceEqual(versions[index].Data)) return Current;
        if (next==long.MaxValue) throw new InvalidOperationException("Version identifiers exhausted.");
        while (CanRedo)
        {
            RetainedBytes-=versions[^1].Data.Length;
            versions.RemoveAt(versions.Count-1);
        }
        while (versions.Count>=maxVersions || RetainedBytes>maxBytes-bytes.Length)
        {
            RetainedBytes-=versions[0].Data.Length;
            versions.RemoveAt(0);
        }
        versions.Add(new(new(++next,label,copy.PageCount,bytes.Length),bytes));
        index=versions.Count-1;
        RetainedBytes+=bytes.Length;
        return Current;
    }

    /// <summary>Moves to the preceding version.</summary>
    public PdfVersion Undo()=>Move(-1);
    /// <summary>Moves to the next version.</summary>
    public PdfVersion Redo()=>Move(1);

    private void EnsureIdle()
    {
        if (editing) throw new InvalidOperationException("An edit is in progress.");
    }

    private PdfVersion Move(int delta)
    {
        EnsureIdle();
        if ((uint)(index+delta)>=versions.Count) throw new InvalidOperationException("No adjacent version.");
        index+=delta;
        return Current;
    }

    /// <summary>Selects a retained version while preserving the timeline until the next edit.</summary>
    public PdfVersion Restore(long id)
    {
        EnsureIdle();
        int position=versions.FindIndex(s=>s.Version.Id==id);
        if (position<0) throw new ArgumentOutOfRangeException(nameof(id));
        index=position;
        return Current;
    }

    private void CheckSize(int length)
    {
        if (length>maxBytes) throw new InvalidOperationException("Snapshot exceeds the byte limit.");
    }
}
