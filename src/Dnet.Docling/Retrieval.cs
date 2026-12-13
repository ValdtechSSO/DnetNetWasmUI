using System.Text;
using System.Globalization;

namespace Dnet.Docling;

/// <summary>Hybrid chunking settings. The default unit is a word.</summary>
public sealed class ChunkOptions
{
    /// <summary>Upper bound in words or tokens including repeated table headers.</summary>
    public int MaxUnits { get; init; } = 256;
    /// <summary>Number of whole words or tokens to carry forward inside a prose section.</summary>
    public int Overlap { get; init; }
    /// <summary>Optional byte-pair encoder. Its merge vocabulary determines the token counts.</summary>
    public BpeTokenizer? Tokenizer { get; init; }
    /// <summary>Optional local function that counts model-specific tokens including pre-tokenization.
    /// Supply either this function or Tokenizer. A nonempty string must cost at least one unit.</summary>
    public Func<string,int>? TokenCounter { get; init; }
    /// <summary>Capacity kept free for an external prompt or special tokens. Excluded from the chunk's Units.</summary>
    public int ReservedUnits { get; init; }
    /// <summary>Prefer sentence endings when a section needs splitting.</summary>
    public bool Sentences { get; init; } = true;
    /// <summary>Repeat the column names on table continuations that can accommodate them.</summary>
    public bool RepeatHeaders { get; init; } = true;
}

/// <summary>Byte-pair encoder with a caller-provided list of UTF-8 merged strings, highest priority first.</summary>
public sealed class BpeTokenizer
{
    private readonly Dictionary<string, int> ranks = new(StringComparer.Ordinal);
    private readonly int longest;
    internal bool ByteOnly => ranks.Count == 0;

    /// <summary>Loads base64 byte tokens and integer merge ranks from tiktoken-style lines.
    /// The caller controls pre-tokenization and special tokens.</summary>
    public static BpeTokenizer FromRanks(TextReader input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var merges = new List<(string Key, int Rank)>();
        var seen = new HashSet<int>();
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        while (input.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            int space = line.IndexOf(' ');
            if (line.Length > 400 || space < 1 || !int.TryParse(line.AsSpan(space + 1), out int rank) ||
                rank < 0 || seen.Count >= 500000 || !seen.Add(rank)) throw new InvalidDataException("Invalid token rank.");
            byte[] bytes;
            try { bytes = Convert.FromBase64String(line[..space]); }
            catch (FormatException e) { throw new InvalidDataException("Invalid base64 token.", e); }
            string key = Encoding.Latin1.GetString(bytes);
            if (bytes.Length is < 1 or > 256 || !tokens.Add(key)) throw new InvalidDataException("Invalid or duplicate token.");
            if (bytes.Length > 1) merges.Add((key, rank));
        }
        return new BpeTokenizer(merges);
    }

    private BpeTokenizer(List<(string Key, int Rank)> merges)
    {
        foreach (var (key, rank) in merges)
        {
            ranks.Add(key, rank);
            longest = Math.Max(longest, key.Length);
        }
    }

    /// <summary>Initializes a byte vocabulary and adds the given ordered merges. Empty merges count individual UTF-8 bytes.</summary>
    public BpeTokenizer(IEnumerable<string> merges)
    {
        foreach (string merge in merges)
        {
            string key = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(merge));
            if (key.Length is < 2 or > 256 || !ranks.TryAdd(key, ranks.Count))
                throw new ArgumentException("Expected unique merges of 2 to 256 bytes.", nameof(merges));
            longest = Math.Max(longest, key.Length);
        }
    }

    /// <summary>Counts ordinary text using cl100k_base pre-tokenization.
    /// Load the matching ranks with FromRanks. Special token strings are treated as ordinary text.</summary>
    public int CountCl100K(string text) => CountPieces(text,false);

    /// <summary>Counts ordinary text with o200k_base Unicode boundaries and caller-supplied o200k_base ranks.</summary>
    public int CountO200K(string text) => CountPieces(text,true);

    private int CountPieces(string text,bool modern)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (ByteOnly) return Encoding.UTF8.GetByteCount(text);
        if (Encoding.UTF8.GetByteCount(text) > 1_000_000) throw new InvalidOperationException("BPE input too long.");
        int count = 0, start = 0;
        while (start < text.Length)
        {
            int end = Piece(text,start);
            count += Count(text[start..end]);
            start = end;
        }
        return count;

        int Piece(string text,int start)
        {
            Rune At(int i) => Rune.TryGetRuneAt(text,i,out var rune) ? rune : Rune.ReplacementChar;
            int Next(int i) => i+At(i).Utf16SequenceLength;
            bool Punctuation(int i) => !Rune.IsWhiteSpace(At(i)) && !Rune.IsLetter(At(i)) && !Rune.IsNumber(At(i));
            int i = start;
            int Contraction(int i)
            {
                if (i >= text.Length || text[i] != '\'' || i+1 >= text.Length) return i;
                if (char.ToLowerInvariant(text[i+1]) is 's' or 'd' or 'm' or 't') return i+2;
                if (i+2 < text.Length)
                {
                    var pair = text.AsSpan(i+1,2);
                    if (pair.Equals("ll",StringComparison.OrdinalIgnoreCase) || pair.Equals("ve",StringComparison.OrdinalIgnoreCase) ||
                        pair.Equals("re",StringComparison.OrdinalIgnoreCase)) return i+3;
                }
                return i;
            }
            if (!modern && Contraction(i) is int suffix && suffix != i) return suffix;
            if (Rune.IsNumber(At(i)))
            {
                for (int j = 0; j < 3 && i < text.Length && Rune.IsNumber(At(i)); j++) i = Next(i);
                return i;
            }
            if (!Rune.IsLetter(At(i)) && text[i] is not ('\r' or '\n')) i = Next(i);
            if (modern)
            {
                // Both letter classes include uncased scripts and combining marks.
                // The lowercase tail is mandatory in the first alternative.
                static bool Shared(UnicodeCategory c) => c is UnicodeCategory.OtherLetter or UnicodeCategory.ModifierLetter
                    or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
                int Word(int begin)
                {
                    int j = begin, shared = -1;
                    while (j < text.Length)
                    {
                        var c = Rune.GetUnicodeCategory(At(j));
                        if (Shared(c)) shared = Next(j);
                        else if (c is not (UnicodeCategory.UppercaseLetter or UnicodeCategory.TitlecaseLetter)) break;
                        j = Next(j);
                    }
                    int upper = j;
                    while (j < text.Length)
                    {
                        var c = Rune.GetUnicodeCategory(At(j));
                        if (c != UnicodeCategory.LowercaseLetter && !Shared(c)) break;
                        j = Next(j);
                    }
                    if (j == upper && shared >= 0) j = shared;
                    return j == begin ? begin : Contraction(j);
                }
                int end = Word(i);
                if (end > i) return end;
                if (i != start && Word(start) is int fallback && fallback > start) return fallback;
            }
            else if (i < text.Length && Rune.IsLetter(At(i)))
            {
                do i = Next(i); while (i < text.Length && Rune.IsLetter(At(i)));
                return i;
            }
            i = text[start] == ' ' ? start+1 : start;
            if (i < text.Length && Punctuation(i))
            {
                do i = Next(i); while (i < text.Length && Punctuation(i));
                while (i < text.Length && (text[i] is '\r' or '\n' || modern && text[i] == '/')) i++;
                return i;
            }
            i = start;
            int lastBreak = -1, last = start;
            while (i < text.Length && Rune.IsWhiteSpace(At(i)))
            {
                last = i;
                if (text[i] is '\r' or '\n') lastBreak = i+1;
                i = Next(i);
            }
            if (i == text.Length) return i;
            if (lastBreak >= 0) return lastBreak;
            return last > start ? last : Next(start);
        }
    }

    /// <summary>Counts tokens without adding special tokens or normalizing the input.</summary>
    public int Count(string text)
    {
        if (ranks.Count == 0) return Encoding.UTF8.GetByteCount(text);
        string bytes = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(text));
        int count = bytes.Length;
        if (count > 1_000_000) throw new InvalidOperationException("BPE input too long.");
        var next = new int[count + 1];
        var prev = new int[count + 1];
        var pairs = new PriorityQueue<(int Start, int Middle, int End), long>();
        for (int i = 0; i <= count; i++) { next[i] = i + 1; prev[i] = i - 1; }
        for (int i = 0; i < count - 1; i++) Add(i);
        while (pairs.TryDequeue(out var pair, out _))
        {
            var (i, j, k) = pair;
            if (next[i] != j || next[j] != k) continue;
            next[i] = k; next[j] = -1; prev[k] = i;
            count--;
            Add(prev[i]); Add(i);
        }
        return count;

        void Add(int i)
        {
            if (i < 0 || next[i] >= bytes.Length) return;
            int j = next[i], k = next[j];
            if (k - i <= longest && ranks.TryGetValue(bytes[i..k], out int rank))
                pairs.Enqueue((i, j, k), ((long)rank << 32) + i);
        }
    }
}

/// <summary>One retrieval window and its inclusive, zero-based source range.</summary>
public sealed record RetrievalChunk(string Id, string Text, int Units, IReadOnlyList<string> Headings,
    string Document, int FirstBlock, int LastBlock, int? PageNumber, DocumentBox? Box, string? Source);

public sealed partial class DoclingDocument
{
    /// <summary>Groups prose by heading and page, keeps fitting code and table blocks intact and budgets by words or BPE.</summary>
    public IReadOnlyList<RetrievalChunk> Chunk(ChunkOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Tokenizer != null && options.TokenCounter != null)
            throw new ArgumentException("Choose a single tokenizer.",nameof(options));
        if (options.MaxUnits is < 1 or > 65536 || options.ReservedUnits < 0 || options.ReservedUnits >= options.MaxUnits)
            throw new ArgumentOutOfRangeException(nameof(options));
        int limit = options.MaxUnits-options.ReservedUnits;
        if (options.Overlap < 0 || options.Overlap >= limit)
            throw new ArgumentOutOfRangeException(nameof(options));
        var markdown = MarkdownInput ? new MarkdownInline(Blocks) : null;
        var result = new List<RetrievalChunk>();
        var section = new StringBuilder();
        var offsets = new List<(int Start, int Index)>();
        var starts = new List<int>();
        bool byWords = options.Tokenizer == null && options.TokenCounter == null;
        bool additive = byWords || options.Tokenizer is { ByteOnly: true };
        long total = 0;
        string? source = null;
        int? page = null;
        int? parent = null;
        for (int i = 0; i < Blocks.Count; i++)
        {
            var block = Blocks[i];
            if (markdown?.Definition(block) == true) continue;
            if (page != block.PageNumber || source != block.Source || parent != block.ParentIndex ||
                block.Kind is BlockKind.Heading or BlockKind.Table or BlockKind.Code or BlockKind.Header or BlockKind.Footer) Flush();
            if (block.Kind is BlockKind.Heading or BlockKind.Header or BlockKind.Footer) continue;
            page = block.PageNumber; source = block.Source; parent = block.ParentIndex;
            if (block.Kind == BlockKind.Table)
            {
                string header = string.Join("\t", block.Rows[0]);
                var pending = new StringBuilder(header);
                int headerUnits = Count(header), used = headerUnits;
                int separator = byWords ? 0 : 1;
                for (int r = 1; r < block.Rows.Count; r++)
                {
                    string row = string.Join("\t", block.Rows[r]);
                    int units = Count(row);
                    int combined = additive ? used + separator + units : Count(pending.ToString() + "\n" + row);
                    if (combined <= limit)
                    {
                        pending.Append('\n').Append(row);
                        used = combined;
                        continue;
                    }
                    Split(pending.ToString(), i, false);
                    pending.Clear();
                    used = units;
                    if (options.RepeatHeaders)
                    {
                        int withHeader = additive ? headerUnits + separator + units : Count(header + "\n" + row);
                        if (withHeader <= limit) { pending.Append(header).Append('\n'); used = withHeader; }
                    }
                    pending.Append(row);
                }
                Split(pending.ToString(), i, false);
            }
            else if (block.Kind == BlockKind.Code) Split(block.Text, i, false);
            else
            {
                if (section.Length != 0) section.Append("\n\n");
                offsets.Add((section.Length, i));
                section.Append(block.Plain(markdown));
            }
        }
        Flush();
        return result;

        void Flush()
        {
            if (section.Length > 0) Split(section.ToString(), -1, true);
            section.Clear(); offsets.Clear();
        }

        int Count(string text)
        {
            if (options.TokenCounter is { } count)
            {
                int cost = count(text);
                if (cost < 0 || cost == 0 && text.Length != 0) throw new InvalidOperationException("Invalid token count.");
                return cost;
            }
            if (options.Tokenizer != null) return options.Tokenizer.Count(text);
            int n = 0;
            for (int i = 0; i < text.Length; i++)
                if (!char.IsWhiteSpace(text[i]) && (i == 0 || char.IsWhiteSpace(text[i - 1]))) n++;
            return n;
        }

        void Split(string text, int block, bool prose)
        {
            int cursor = 0, first = 0;
            while (cursor < text.Length)
            {
                while (cursor < text.Length && char.IsWhiteSpace(text[cursor])) cursor++;
                if (cursor >= text.Length) break;
                int next = cursor, end = cursor, sentence = -1, words = 0;
                starts.Clear();
                int bytes = 0;
                while (next < text.Length && (!byWords || words < limit))
                {
                    int stop = next;
                    while (stop < text.Length && !char.IsWhiteSpace(text[stop])) stop++;
                    if (options.Tokenizer is { ByteOnly: true }) bytes += Encoding.UTF8.GetByteCount(text.AsSpan(end, stop - end));
                    if (bytes > limit || !additive && Count(text[cursor..stop]) > limit)
                    {
                        if (next == cursor) end = Prefix(text, cursor, stop);
                        break;
                    }
                    if (prose && options.Overlap != 0) starts.Add(next);
                    words++;
                    end = stop;
                    if (text[end - 1] is '.' or '!' or '?' or '。') sentence = end;
                    next = stop;
                    while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
                }
                if (next < text.Length && prose && options.Sentences && sentence > cursor) end = sentence;
                int beginIndex = block, lastIndex = block;
                if (block < 0)
                {
                    while (first + 1 < offsets.Count && offsets[first + 1].Start <= cursor) first++;
                    int last = first;
                    while (last + 1 < offsets.Count && offsets[last + 1].Start < end) last++;
                    beginIndex = offsets[first].Index; lastIndex = offsets[last].Index;
                }
                string value = text[cursor..end];
                if ((total += value.Length) > 32 * 1024 * 1024 || result.Count >= 100000) throw new InvalidOperationException("Chunk output limit.");
                var headings = new List<string>();
                for (int? p = parent; p != null; p = Blocks[p.Value].ParentIndex) headings.Add(Blocks[p.Value].Text);
                headings.Reverse();
                string key = Name + "\n" + beginIndex + "/" + cursor + "\n" + value;
                ulong hash = 14695981039346656037;
                foreach (char ch in key) hash = unchecked((hash ^ ch) * 1099511628211);
                string id = hash.ToString("x16", CultureInfo.InvariantCulture) + "-" + result.Count.ToString(CultureInfo.InvariantCulture);
                var box = Blocks[beginIndex].Box;
                for (int n = beginIndex + 1; n <= lastIndex; n++)
                    if (Blocks[n].Box is { } tail)
                        box = box == null ? tail : new(Math.Min(box.Left, tail.Left), Math.Min(box.Top, tail.Top), Math.Max(box.Right, tail.Right), Math.Max(box.Bottom, tail.Bottom));
                result.Add(new(id, value, Count(value), headings.AsReadOnly(), Name, beginIndex, lastIndex, page, box, source));
                if (end == text.Length) break;
                int resume = end;
                if (prose && options.Overlap > 0)
                {
                    int count = 0;
                    for (int k = starts.Count - 1; k > 0; k--)
                    {
                        int pos = starts[k];
                        if (pos >= end) continue;
                        if (byWords ? ++count > options.Overlap :
                            (additive ? Encoding.UTF8.GetByteCount(text.AsSpan(pos, end - pos)) : Count(text[pos..end])) > options.Overlap) break;
                        resume = pos;
                    }
                }
                cursor = resume;
            }
        }

        int Prefix(string text, int start, int stop)
        {
            int end = start, bytes = 0;
            while (end < stop)
            {
                int next = end + (char.IsSurrogatePair(text, end) ? 2 : 1);
                if (additive) bytes += Encoding.UTF8.GetByteCount(text.AsSpan(end, next - end));
                if (additive ? bytes > limit : Count(text[start..next]) > limit) break;
                end = next;
            }
            if (end == start) throw new ArgumentException("The budget cannot hold a single Unicode character.");
            return end;
        }
    }
}
