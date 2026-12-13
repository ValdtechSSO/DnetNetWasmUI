namespace Dnet.Docling;

/// <summary>Converts in-memory documents locally. The file name selects the reader.</summary>
public static class DocumentConverter
{
    /// <summary>Streams plain-text paragraphs from a caller-owned reader without buffering the document.
    /// Newlines are normalized to LF. The limit applies to a single paragraph.</summary>
    public static async IAsyncEnumerable<DocumentBlock> ReadTextBlocksAsync(TextReader reader, int maxParagraphChars = 1_048_576,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (maxParagraphChars < 1) throw new ArgumentOutOfRangeException(nameof(maxParagraphChars));
        var buffer = new char[16384];
        var paragraph = new System.Text.StringBuilder();
        bool cr = false, newline = false;
        int n;
        while ((n = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < n; i++)
            {
                char ch = buffer[i];
                if (cr && ch == '\n') { cr = false; continue; }
                cr = ch == '\r';
                if (cr || ch == '\n')
                {
                    if (newline && paragraph.Length > 0)
                    {
                        string value = paragraph.ToString();
                        paragraph.Clear();
                        if (!string.IsNullOrWhiteSpace(value)) yield return new(BlockKind.Paragraph, value) { Literal = true };
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                    newline = true;
                    continue;
                }
                if (newline && paragraph.Length > 0) paragraph.Append('\n');
                newline = false;
                if (paragraph.Length >= maxParagraphChars) throw new InvalidDataException("Text paragraph exceeds the configured limit.");
                paragraph.Append(ch);
            }
        }
        if (paragraph.Length > 0 && !string.IsNullOrWhiteSpace(paragraph.ToString()))
            yield return new(BlockKind.Paragraph, paragraph.ToString()) { Literal = true };
    }

    /// <summary>Reads CSV or TSV incrementally with quoted fields, escaped quotes and normalized line endings.
    /// Bounds each row independently and leaves the caller's reader open.</summary>
    public static async IAsyncEnumerable<IReadOnlyList<string>> ReadDelimitedRowsAsync(TextReader reader,
        char delimiter = ',', int maxRowChars = 1_048_576,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (delimiter is '\r' or '\n' or '"') throw new ArgumentOutOfRangeException(nameof(delimiter));
        if (maxRowChars <= 0) throw new ArgumentOutOfRangeException(nameof(maxRowChars));
        var buffer = new char[16384];
        var row = new List<string>();
        var value = new System.Text.StringBuilder();
        bool cr = false, quoted = false, closed = false;
        int length = 0, n;
        while ((n = await reader.ReadAsync(buffer.AsMemory(),cancellationToken).ConfigureAwait(false)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int i = 0; i < n; i++)
            {
                char ch = buffer[i];
                if (ch == '\n' && cr) { cr = false; continue; }
                cr = ch == '\r';
                if (cr) ch = '\n';
                if ((ch != '\n' || quoted) && ++length > maxRowChars) throw new InvalidDataException("Row length limit.");
                if (quoted)
                {
                    if (ch == '"') { quoted = false; closed = true; }
                    else value.Append(ch);
                }
                else if (ch == delimiter || ch == '\n')
                {
                    if (row.Count >= 250000) throw new InvalidDataException("Column limit.");
                    row.Add(value.ToString());
                    value.Clear();
                    closed = false;
                    if (ch != '\n') continue;
                    yield return row.AsReadOnly();
                    cancellationToken.ThrowIfCancellationRequested();
                    length = 0;
                    row = [];
                }
                else if (closed && ch == '"') { value.Append(ch); quoted = true; closed = false; }
                else if (closed) throw new InvalidDataException("Invalid character following closing quote.");
                else if (ch == '"' && value.Length == 0) quoted = true;
                else value.Append(ch);
            }
        }
        if (quoted) throw new InvalidDataException("Unterminated quoted field.");
        if (length != 0)
        {
            if (row.Count >= 250000) throw new InvalidDataException("Column limit.");
            row.Add(value.ToString());
            yield return row.AsReadOnly();
        }
    }

    /// <summary>Reads a local document. The file extension determines the reader.</summary>
    public static DoclingDocument Convert(byte[] bytes, string fileName) => Convert(bytes, fileName, 32 * 1024 * 1024);

    /// <summary>Opens an Adobe.PubSec s5 AES-256 PDF. The local certificate provider unwraps each
    /// CMS envelope, returning null for an unmatched recipient or a new 24-byte seed and permissions
    /// buffer. Ownership of that buffer transfers to the reader, which clears it after use.</summary>
    public static DoclingDocument ConvertCertificatePdf(byte[] bytes,string fileName,
        Func<ReadOnlyMemory<byte>,byte[]?> unwrap,int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(unwrap);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        var copy = bytes.ToArray();
        try
        {
            var document = PdfReader.Read(copy,unlock:(security,_) => new PdfSecurity(security,unwrap));
            document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'),fileName.LastIndexOf('\\'))+1)..];
            return document;
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(copy); }
    }

    /// <summary>Opens a PDF locally with the supplied user or owner password. Pass an empty string
    /// for a document with an empty user password. The document and exports do not retain the password.</summary>
    /// <exception cref="UnauthorizedAccessException">The password was not accepted.</exception>
    /// <exception cref="System.Security.SecurityException">The file disallows extraction for this user.</exception>
    public static DoclingDocument ConvertProtectedPdf(byte[] bytes,string fileName,string password,int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(password);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        return OpenProtectedBuffer(bytes.ToArray(),fileName,password);
    }

    /// <summary>Reads a password-protected PDF into a private, bounded buffer and leaves the input open.
    /// Progress and cancellation apply to input reads before local decryption and parsing.</summary>
    public static async Task<DoclingDocument> ConvertProtectedPdfAsync(Stream input,string fileName,string password,
        int maxBytes = 32 * 1024 * 1024,IProgress<long>? progress = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(password);
        var data = await ReadInputAsync(input,maxBytes,progress,cancellationToken).ConfigureAwait(false);
        return OpenProtectedBuffer(data,fileName,password);
    }

    private static DoclingDocument OpenProtectedBuffer(byte[] data,string fileName,string password)
    {
        var document = PdfReader.ReadProtected(data,password);
        document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'),fileName.LastIndexOf('\\'))+1)..];
        return document;
    }

    /// <summary>Indexes a digital PDF once, then decodes one page per iteration.
    /// Image indices are local to the returned page. Keep the input unchanged during enumeration.
    /// Repeated margin classification and document-wide metadata require full conversion.</summary>
    public static IEnumerable<(DocumentPage Page,IReadOnlyList<DocumentBlock> Blocks,IReadOnlyList<DocumentImage> Images)>
        ReadPdfPages(byte[] bytes,int maxBytes = 32 * 1024 * 1024,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        return PdfReader.ReadPages(new PdfInput(bytes),cancellationToken);
    }

    /// <summary>Indexes a seekable PDF from the current position using a 32 KiB window.
    /// Decodes referenced streams on demand. Enumeration owns the stream position until disposal,
    /// then restores it and leaves the stream open. Protected files require a separate conversion.</summary>
    public static IEnumerable<(DocumentPage Page,IReadOnlyList<DocumentBlock> Blocks,IReadOnlyList<DocumentImage> Images)>
        ReadPdfPages(Stream input,int maxBytes = 128 * 1024 * 1024,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        CheckLimit(maxBytes);
        if (!input.CanRead || !input.CanSeek) throw new ArgumentException("Expected a readable seekable PDF.",nameof(input));
        long start = input.Position, length = input.Length-start;
        if (length < 0 || length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        try
        {
            var source = new PdfInput(input,start,(int)length,cancellationToken);
            foreach (var page in PdfReader.ReadPages(source,cancellationToken)) yield return page;
        }
        finally { input.Position = start; }
    }

    /// <summary>Checks verified PDF signers against caller-supplied DER root certificates on platforms
    /// with X509Chain support. The signature metadata entry ending in .chain reports the path result
    /// independently of .coverage and .integrity. Uses the supplied time or current UTC time.
    /// Timestamp paths use the signed time. Revocation and legal identity checks are excluded.</summary>
    public static DoclingDocument ConvertPdfWithTrust(byte[] bytes,string fileName,IReadOnlyList<byte[]> trustedRoots,
        DateTimeOffset? verificationTime = null,int maxBytes = 32 * 1024 * 1024) =>
        VerifyPdf(bytes,fileName,trustedRoots,null,verificationTime,maxBytes);

    /// <summary>Checks PDF signer and timestamp paths with explicit DER roots and local DER CRLs or issuer-signed OCSP responses.
    /// Requires current, signed evidence for every non-root certificate to report a trusted path.
    /// Missing evidence produces an unknown revocation result. No downloads or OCSP lookups are performed.</summary>
    public static DoclingDocument ConvertPdfWithEvidence(byte[] bytes,string fileName,IReadOnlyList<byte[]> trustedRoots,
        IReadOnlyList<byte[]> revocationLists,DateTimeOffset? verificationTime = null,int maxBytes = 32 * 1024 * 1024) =>
        VerifyPdf(bytes,fileName,trustedRoots,revocationLists ?? throw new ArgumentNullException(nameof(revocationLists)),
            verificationTime,maxBytes);

    /// <summary>Checks signatures and document timestamps with explicit DER roots, caller evidence and the PDF DSS.
    /// Embedded certificates may only serve as intermediates. A valid timestamp and embedded evidence alone
    /// do not establish PAdES-LT or PAdES-LTA conformance.</summary>
    public static DoclingDocument ConvertPdfWithEmbeddedEvidence(byte[] bytes,string fileName,IReadOnlyList<byte[]> trustedRoots,
        IReadOnlyList<byte[]>? additionalEvidence = null,DateTimeOffset? verificationTime = null,int maxBytes = 32 * 1024 * 1024) =>
        VerifyPdf(bytes,fileName,trustedRoots,additionalEvidence ?? [],verificationTime,maxBytes,true);

    /// <summary>Checks an offline chain of PDF document timestamps over a named detached signature
    /// using only embedded evidence and caller-selected roots. Reports evidence separately from policy compliance.
    /// Uses a managed, restricted RSA chain builder with no platform trust store. The signature name is the field path without the signature prefix.
    /// The optional acceptProof policy can reject a verified CMS algorithm or timestamp policy at its proof horizon.</summary>
    public static PdfArchiveReport ValidatePdfArchive(byte[] bytes,string signatureName,IReadOnlyList<byte[]> trustedRoots,
        DateTimeOffset? verificationTime = null,int maxBytes = 32 * 1024 * 1024,Func<PdfArchiveProof,bool>? acceptProof = null)
    {
        ArgumentNullException.ThrowIfNull(trustedRoots);
        if (trustedRoots.Count is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(trustedRoots));
        var anchors = trustedRoots.Select(root=>new PdfArchiveAnchor(root,DateTimeOffset.MinValue,DateTimeOffset.MaxValue)).ToArray();
        return ValidatePdfArchiveWithPolicy(bytes,signatureName,new(anchors,AcceptProof:acceptProof),verificationTime,maxBytes);
    }

    /// <summary>Checks sealed revisions with role-specific historical roots and optional evidence freshness limits.
    /// The caller supplies trust history. This does not certify PAdES-LTA conformance.</summary>
    public static PdfArchiveReport ValidatePdfArchiveWithPolicy(byte[] bytes,string signatureName,PdfArchivePolicy policy,
        DateTimeOffset? verificationTime = null,int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(signatureName);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(policy.Anchors);
        if (policy.Anchors.Count is < 1 or > 32 || policy.MaxEvidenceAge <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(policy));
        policy = policy with { Anchors = policy.Anchors.ToArray() };
        var acceptProof = policy.AcceptProof;
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        var report = PdfReader.ValidateArchive(bytes,signatureName,policy,verificationTime ?? DateTimeOffset.UtcNow);
        if (acceptProof != null && report.Status == "evidence-verified" && !report.Proofs.All(acceptProof))
            return report with { Status = "indeterminate", Reason = "proof-policy-rejected" };
        return report;
    }

    private static DoclingDocument VerifyPdf(byte[] bytes,string fileName,IReadOnlyList<byte[]> trustedRoots,
        IReadOnlyList<byte[]>? revocationLists,DateTimeOffset? verificationTime,int maxBytes,bool embedded = false)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(trustedRoots);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        using var trust = new PdfTrust(trustedRoots,verificationTime ?? DateTimeOffset.UtcNow,revocationLists);
        var document = PdfReader.Read(bytes,checkChain:trust.Check,addEvidence:embedded ? trust.AddEvidence : null);
        document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'),fileName.LastIndexOf('\\'))+1)..];
        return document;
    }

    /// <summary>Appends an incremental AcroForm or standalone bound XFA dataset revision to a copy of an unsigned, unencrypted PDF.
    /// The output retains all previous values. Use full field names and export values from PdfFields.
    /// This operation cannot redact data. Hybrid or unbound XFA, nonzero object generations and signed files are unsupported.</summary>
    public static byte[] WritePdfFields(byte[] bytes,IReadOnlyDictionary<string,string> values,int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(values);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        if (values.Count > 10000) throw new ArgumentException("Too many field values.",nameof(values));
        return PdfReader.WriteFields(bytes,values);
    }

    /// <summary>Rebuilds an unencrypted PDF snapshot with values for editable fields, keyed by their full names.
    /// Use the export values in PdfFields for choices and buttons. The original bytes and signatures are not rewritten.</summary>
    public static DoclingDocument ConvertPdfWithFields(byte[] bytes,string fileName,
        IReadOnlyDictionary<string,string> values,int maxBytes = 32 * 1024 * 1024) =>
        ConvertPdfForm(bytes,fileName,values,null,maxBytes);

    private static DoclingDocument ConvertPdfForm(byte[] bytes,string fileName,IReadOnlyDictionary<string,string> values,
        IReadOnlyDictionary<string,byte[]>? fonts,int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(values);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        if (values.Count > 10000) throw new ArgumentException("Too many field values.",nameof(values));
        var document = PdfReader.Read(bytes,fields:values,fonts:fonts);
        document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'),fileName.LastIndexOf('\\'))+1)..];
        return document;
    }

    /// <summary>Rebuilds an editable PDF view with local TrueType fonts for regenerated field appearances.
    /// The supplied faces are used for rendering and are never embedded in an exported form.</summary>
    public static DoclingDocument ConvertPdfWithFields(byte[] bytes,string fileName,IReadOnlyDictionary<string,string> values,
        IReadOnlyDictionary<string,byte[]> fonts,int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        return ConvertPdfForm(bytes,fileName,values,fonts,maxBytes);
    }

    /// <summary>Uses caller-supplied TrueType fonts for missing PDF glyphs. Keys are face names.
    /// Embedded outlines take precedence, followed by exact names, family aliases, style and Unicode coverage.
    /// Supply at most 32 faces and 64 MiB total. No system font lookup or network access occurs.</summary>
    public static DoclingDocument ConvertPdfWithFonts(byte[] bytes, string fileName,
        IReadOnlyDictionary<string,byte[]> fonts, int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(fonts);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        var document = PdfReader.Read(bytes,fonts:fonts);
        document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'), fileName.LastIndexOf('\\')) + 1)..];
        return document;
    }

    /// <summary>Reads a PDF with optional TrueType or CFF2 outline adjustments keyed by font name and four-character axis tag.
    /// Use the FontAxes on a first conversion to discover supported coordinates. Values are clamped to each axis range.
    /// Text positions and advances still come from the PDF.</summary>
    public static DoclingDocument ConvertPdf(byte[] bytes, string fileName,
        IReadOnlyDictionary<(string Font, string Tag), double> fontVariations, int maxBytes = 32 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(fontVariations);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        foreach (var value in fontVariations.Values)
            if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(fontVariations));
        var document = PdfReader.Read(bytes,fontVariations);
        document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'), fileName.LastIndexOf('\\')) + 1)..];
        return document;
    }

    /// <summary>Reads an Office, OpenDocument or EPUB archive directly from a seekable stream.
    /// The entire stream represents the archive. Restores its position and leaves it open.</summary>
    public static DoclingDocument ConvertPackage(Stream input,string fileName,int maxBytes = 32 * 1024 * 1024) =>
        ReadPackage(input,fileName,maxBytes,null);

    /// <summary>Measures Office preview text with local TrueType fonts keyed by face name.
    /// Uses the same seekable input and size limits as ConvertPackage. No fonts are installed.</summary>
    public static DoclingDocument ConvertPackageWithFonts(Stream input,string fileName,IReadOnlyDictionary<string,byte[]> fonts,
        int maxBytes = 32 * 1024 * 1024) => ReadPackage(input,fileName,maxBytes,fonts ?? throw new ArgumentNullException(nameof(fonts)));

    private static DoclingDocument ReadPackage(Stream input,string fileName,int maxBytes,IReadOnlyDictionary<string,byte[]>? fonts)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fileName);
        CheckLimit(maxBytes);
        if (!input.CanRead || !input.CanSeek) throw new ArgumentException("Expected a readable seekable stream.",nameof(input));
        if (input.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        string ext = fileName[(fileName.LastIndexOf('.')+1)..].ToLowerInvariant();
        if (ext is not ("docx" or "xlsx" or "pptx" or "epub" or "odt" or "ods" or "odp"))
            throw new NotSupportedException("Unsupported archive format.");
        long position = input.Position;
        try
        {
            var result = Package.Read(input,ext,fonts);
            result.Name = fileName[(Math.Max(fileName.LastIndexOf('/'),fileName.LastIndexOf('\\'))+1)..];
            return result;
        }
        finally { input.Position = position; }
    }

    // Both the Lab's immutable file windows and the in-memory fast path start at offset zero.
    internal static DoclingDocument ConvertWindowed(Stream input,string fileName,int maxBytes,
        IReadOnlyDictionary<string,byte[]>? fonts = null)
    {
        CheckLimit(maxBytes);
        if (!input.CanRead || !input.CanSeek || input.Position != 0 || input.Length > maxBytes)
            throw new InvalidDataException("Invalid input window.");
        string ext = fileName[(fileName.LastIndexOf('.')+1)..].ToLowerInvariant();
        var result = ext switch
        {
            "pdf" => PdfReader.Read(new PdfInput(input,0,(int)input.Length,default),fonts:fonts),
            "txt" or "text" => TextInputs.ReadLines(input,null),
            "csv" or "tsv" => TextInputs.ReadLines(input,ext == "csv" ? ',' : '\t'),
            _ => ReadPackage(input,fileName,maxBytes,fonts)
        };
        result.Name = fileName[(Math.Max(fileName.LastIndexOf('/'),fileName.LastIndexOf('\\'))+1)..];
        return result;
    }

    /// <summary>Reads an input stream in bounded pieces. A progress callback reports bytes read before parsing.
    /// Eligible memory streams can be parsed directly when progress and cancellation are unused.
    /// Leaves the stream open. Decompression limits still apply.</summary>
    public static async Task<DoclingDocument> ConvertAsync(Stream input, string fileName, int maxBytes = 32 * 1024 * 1024,
        IProgress<long>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fileName);
        // Preserve the asynchronous path for external streams, progress and cancellation.
        if (input is MemoryStream { CanSeek:true, CanRead:true, Position:0 } && progress == null &&
            !cancellationToken.CanBeCanceled && fileName[(fileName.LastIndexOf('.')+1)..].ToLowerInvariant()
                is "docx" or "pptx" or "xlsx" or "odt" or "ods" or "odp" or "epub" or "pdf" or "txt" or "text" or "csv" or "tsv")
        {
            CheckLimit(maxBytes);
            if (input.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
            try { return ConvertWindowed(input,fileName,maxBytes); }
            finally { input.Position = input.Length; }
        }
        var data = await ReadInputAsync(input,maxBytes,progress,cancellationToken).ConfigureAwait(false);
        return Convert(data,fileName,maxBytes);
    }

    private static async Task<byte[]> ReadInputAsync(Stream input,int maxBytes,IProgress<long>? progress,
        CancellationToken cancellationToken)
    {
        CheckLimit(maxBytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (input.CanSeek)
        {
            long length = input.Length-input.Position;
            if (length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
            if (length > 0)
            {
                var data = new byte[(int)length];
                int offset = 0;
                while (offset < data.Length)
                {
                    int read = await input.ReadAsync(data.AsMemory(offset,Math.Min(65536,data.Length-offset)),cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0) throw new EndOfStreamException();
                    offset += read;
                    progress?.Report(offset);
                    cancellationToken.ThrowIfCancellationRequested();
                }
                return data;
            }
        }
        using var buffer = new MemoryStream();
        byte[] part = new byte[65536];
        int count;
        while ((count = await input.ReadAsync(part.AsMemory(0, Math.Min(part.Length, maxBytes - (int)buffer.Length + 1)), cancellationToken)
            .ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + count > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
            buffer.Write(part, 0, count);
            progress?.Report(buffer.Length);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return buffer.ToArray();
    }

    private static void CheckLimit(int maxBytes)
    {
        if (maxBytes is <= 0 or > 128 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(maxBytes));
    }

    /// <summary>Converts a document with an explicit input byte limit of up to 128 MiB.</summary>
    public static DoclingDocument Convert(byte[] bytes, string fileName, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        CheckLimit(maxBytes);
        if (bytes.Length > maxBytes) throw new InvalidDataException("Input exceeds the configured byte limit.");
        string extension = fileName[(fileName.LastIndexOf('.') + 1)..].ToLowerInvariant();
        var document = extension switch
        {
            "md" or "markdown" => MarkdownReader.Read(TextInputs.Decode(bytes)),
            "txt" or "text" => TextInputs.Plain(TextInputs.Decode(bytes)),
            "html" or "htm" or "xhtml" => TextInputs.Html(TextInputs.Decode(bytes)),
            "csv" or "tsv" => TextInputs.Delimited(bytes, extension == "csv" ? ',' : '\t'),
            "docx" or "xlsx" or "pptx" or "epub" or "odt" or "ods" or "odp" => Package.Read(bytes, extension),
            "pdf" => PdfReader.Read(bytes),
            "json" => DoclingJson.Read(bytes),
            "rtf" => AdditionalInputs.Rtf(bytes),
            "eml" => Envelope(AdditionalInputs.Mail(bytes)),
            "msg" => Envelope(MessageReader.Read(bytes)),
            "tex" or "latex" => AdditionalInputs.Scientific(TextInputs.Decode(bytes), true),
            "adoc" or "asciidoc" => AdditionalInputs.Scientific(TextInputs.Decode(bytes), false),
            _ => throw new NotSupportedException("Unsupported document format.")
        };
        if (document.Name.Length == 0) document.Name = fileName[(Math.Max(fileName.LastIndexOf('/'), fileName.LastIndexOf('\\')) + 1)..];
        return document;
    }

    private static DoclingDocument Envelope(DoclingDocument body)
    {
        var blocks = new List<DocumentBlock>();
        if (body.Metadata.TryGetValue("subject", out var subject)) blocks.Add(new(BlockKind.Heading, subject, 1));
        foreach (var field in new[] { "From", "To", "Date" })
            if (body.Metadata.TryGetValue(field.ToLowerInvariant(), out var value))
                blocks.Add(new(BlockKind.Paragraph, field + ": " + value.Replace("<", "&lt;").Replace(">", "&gt;")));
        blocks.AddRange(body.Blocks);
        return new(blocks, images: body.Images.ToList(), metadata: new(body.Metadata));
    }
}
