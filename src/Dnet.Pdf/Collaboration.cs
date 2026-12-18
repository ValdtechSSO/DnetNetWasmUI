namespace Dnet.Pdf;

/// <summary>Permissions assigned by the trusted host for one connection.</summary>
public enum PdfReviewRole
{
    /// <summary>Read the current file and review log.</summary>
    Viewer,
    /// <summary>Also start and reply to discussions.</summary>
    Reviewer,
    /// <summary>Also edit content and close or reopen discussions.</summary>
    Editor
}

/// <summary>Operations that preserve page and existing annotation indices.</summary>
public enum PdfReviewAction
{
    /// <summary>Start a new thread.</summary>
    Comment,
    /// <summary>Reply to an open thread.</summary>
    Reply,
    /// <summary>Close an open thread.</summary>
    Resolve,
    /// <summary>Resume a closed thread.</summary>
    Reopen,
    /// <summary>Replace occurrences of Before with Text.</summary>
    ReplaceText,
    /// <summary>Place text at the lower left of the supplied area.</summary>
    AddText,
    /// <summary>Rotate clockwise by a quarter turn.</summary>
    Rotate
}

/// <summary>One change on a zero-based page. Thread is the revision that started a discussion.
/// Optional comment and text coordinates are in unrotated PDF user space.</summary>
public sealed record PdfReviewChange(PdfReviewAction Action,int Page,string Text="",int Thread=0,string Before="",PdfBox? Area=null);

/// <summary>Accepted change, with identity assigned at connection time.</summary>
public sealed record PdfReviewRevision(int Number,string Author,PdfReviewChange Change);

/// <summary>Isolated PDF and ordered log at the same revision.</summary>
public sealed record PdfReviewSnapshot(byte[] Bytes,IReadOnlyList<PdfReviewRevision> Revisions)
{
    /// <summary>Expected revision for the next change.</summary>
    public int Revision => Revisions.Count;
}

/// <summary>Single in-memory authority for one shared PDF. Keep this object on the trusted side.
/// Authenticate users before connecting them. The log may contain earlier text.</summary>
public sealed partial class PdfCollaboration
{
    private readonly object gate=new();
    private readonly int maxBytes,maxChanges;
    private readonly List<PdfReviewRevision> log=[];
    private readonly Dictionary<int,(int Position,bool Closed)> threads=[];
    private byte[] current;

    /// <summary>Starts at revision zero. The file size limit applies separately to every saved PDF.</summary>
    public PdfCollaboration(ReadOnlySpan<byte> pdf,int maxBytes=64*1024*1024,int maxChanges=4096)
        : this(pdf,maxBytes,maxChanges,null) { }

    internal static PdfCollaboration FromWorker(byte[] owned) => new(owned,64*1024*1024,4096,owned);

    private PdfCollaboration(ReadOnlySpan<byte> pdf,int maxBytes,int maxChanges,byte[]? owned,PdfDocument? parsed=null)
    {
        if (maxBytes<1 || pdf.Length>maxBytes) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        if (maxChanges is <1 or >100000) throw new ArgumentOutOfRangeException(nameof(maxChanges));
        this.maxBytes=maxBytes;
        this.maxChanges=maxChanges;
        current=owned ?? pdf.ToArray();
        var document=parsed ?? PdfDocument.OpenRevision(current);
        if (document.HasSignatures) throw new NotSupportedException("Signed PDF.");
        PageCount=document.PageCount;
    }

    // Only the single-threaded Web SDK worker borrows the immutable revision.
    // Public readers still receive private copies of both the PDF and log.
    internal byte[] WorkerBytes => current;

    /// <summary>Page count is stable across all supported review operations.</summary>
    public int PageCount { get; }

    /// <summary>Issues a revocable handle. Never expose this factory to untrusted clients.</summary>
    public Client Connect(string author,PdfReviewRole role)
    {
        CheckAuthor(author);
        if (role is not (PdfReviewRole.Viewer or PdfReviewRole.Reviewer or PdfReviewRole.Editor))
            throw new ArgumentOutOfRangeException(nameof(role));
        return new(this,author,role);
    }

    private static void CheckAuthor(string author)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(author);
        if (author.Length>128 || author.Any(char.IsControl)) throw new ArgumentException("Invalid author.",nameof(author));
    }

    /// <summary>One participant. A retry key is scoped to the lifetime of this connection.</summary>
    public sealed class Client : IDisposable
    {
        private readonly PdfCollaboration owner;
        private readonly string author;
        private readonly PdfReviewRole role;
        private readonly Dictionary<string,(int Expected,PdfReviewRevision Receipt)> requests=[];
        private bool disposed;

        internal Client(PdfCollaboration owner,string author,PdfReviewRole role) =>
            (this.owner,this.author,this.role)=(owner,author,role);

        /// <summary>Reads an independent copy of the current file and log.</summary>
        public PdfReviewSnapshot Read()
        {
            lock (owner.gate)
            {
                ObjectDisposedException.ThrowIf(disposed,this);
                return new(owner.current.ToArray(),owner.log.ToArray());
            }
        }

        /// <summary>Publishes exactly once for a given request and expected revision. A stale
        /// revision fails. Read again and reconcile before submitting a different request.</summary>
        public PdfReviewRevision Commit(int expectedRevision,string requestId,PdfReviewChange change)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
            ArgumentNullException.ThrowIfNull(change);
            if (requestId.Length>128) throw new ArgumentOutOfRangeException(nameof(requestId));
            lock (owner.gate)
            {
                ObjectDisposedException.ThrowIf(disposed,this);
                if (requests.TryGetValue(requestId,out var previous))
                    return previous.Expected==expectedRevision && previous.Receipt.Change==change
                        ? previous.Receipt : throw new InvalidOperationException("Request key reused.");
                if (role==PdfReviewRole.Viewer || role==PdfReviewRole.Reviewer &&
                    change.Action is not (PdfReviewAction.Comment or PdfReviewAction.Reply))
                    throw new UnauthorizedAccessException("Insufficient review permissions.");
                if (expectedRevision!=owner.log.Count) throw new InvalidOperationException("Revision conflict.");
                var receipt=owner.Apply(author,change);
                requests.Add(requestId,(expectedRevision,receipt));
                return receipt;
            }
        }

        /// <summary>Revokes this connection, including reads and retries.</summary>
        public void Dispose()
        {
            lock (owner.gate) { disposed=true; requests.Clear(); }
        }
    }

    private PdfReviewRevision Apply(string author,PdfReviewChange change)
    {
        if (log.Count>=maxChanges) throw new InvalidOperationException("Review log full.");
        var (action,page,text,thread,before,area)=change;
        if (text is null or { Length: >4096 } || before is null or { Length: >4096 })
            throw new ArgumentException("Invalid review text.");
        var doc=PdfDocument.OpenRevision(current);
        if ((uint)page>=(uint)doc.PageCount) throw new ArgumentOutOfRangeException(nameof(change));
        var crop=doc.Page(page).CropBox;
        var box=area ?? new PdfBox(crop.X+20,crop.Y+20,16,16);
        if (action is PdfReviewAction.Comment or PdfReviewAction.AddText &&
            !(box.X>=crop.X && box.Y>=crop.Y && box.Width>0 && box.Height>0 &&
              box.X+box.Width<=crop.X+crop.Width && box.Y+box.Height<=crop.Y+crop.Height))
            throw new ArgumentException("Position outside the page.");
        int number=log.Count+1,position=-1;
        switch (action)
        {
            case PdfReviewAction.Comment:
                ArgumentException.ThrowIfNullOrWhiteSpace(text);
                position=doc.AnnotationCount(page);
                doc.AddNote(page,box,text,author);
                break;
            case PdfReviewAction.Reply:
            case PdfReviewAction.Resolve:
            case PdfReviewAction.Reopen:
                if (!threads.TryGetValue(thread,out var root) || log[thread-1].Change.Page!=page ||
                    root.Closed!=(action==PdfReviewAction.Reopen))
                    throw new InvalidOperationException("Invalid thread or state.");
                if (action==PdfReviewAction.Reply) ArgumentException.ThrowIfNullOrWhiteSpace(text);
                position=root.Position;
                doc.ReplyToNote(page,position,action switch
                {
                    PdfReviewAction.Resolve => "Resolved",
                    PdfReviewAction.Reopen => "Reopened",
                    _ => text
                },author);
                break;
            case PdfReviewAction.Rotate: doc.RotatePage(page,90); break;
            case PdfReviewAction.AddText:
                ArgumentException.ThrowIfNullOrWhiteSpace(text);
                doc.AddText(page,text,box.X,box.Y);
                break;
            case PdfReviewAction.ReplaceText:
                ArgumentException.ThrowIfNullOrWhiteSpace(before);
                if (doc.ReplaceOccurrences(page,before,text)==0) throw new InvalidOperationException("Text not found.");
                break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
        var bytes=doc.Save();
        if (bytes.Length>maxBytes) throw new InvalidOperationException("Review PDF too large.");
        var revision=new PdfReviewRevision(number,author,change);
        if (action==PdfReviewAction.Comment) threads.Add(number,(position,false));
        if (action is PdfReviewAction.Resolve or PdfReviewAction.Reopen)
            threads[thread]=(position,action==PdfReviewAction.Resolve);
        current=bytes;
        log.Add(revision);
        return revision;
    }
}
