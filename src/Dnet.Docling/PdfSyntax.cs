using System.Text;

namespace Dnet.Docling;

// Latin-1 keeps a one-to-one mapping between characters and PDF byte offsets.
// Literal and hexadecimal strings both become tokens prefixed with '('.
internal sealed class PdfSyntax(string source)
{
    internal sealed class Dict : Dictionary<string, object>
    {
        public object? Get(string name) => TryGetValue(name, out var value) ? value : null;
        public int Offset, Length, ContentsEnd;
    }

    internal readonly record struct Reference(int Id,int Generation = 0);
    internal bool Editing { get; init; }
    internal int[]? ContentEnds { get; init; }

    // Operators and comments end at a stream boundary. Literal strings, inline data
    // and nested values still see the full concatenated page, without synthetic bytes.
    private int TokenLimit(int start)
    {
        if (ContentEnds == null) return Size;
        int index = Array.BinarySearch(ContentEnds, start + 1);
        return ContentEnds[index >= 0 ? index : ~index];
    }
    // A small direct-mapped cache shared only within one display read.
    // No interning of document data or cross-document lifetime.
    internal string?[]? Tokens { get; init; }
    public int Position;
    private int values;

    private static bool Space(char c) => c is '\0' or '\t' or '\n' or '\f' or '\r' or ' ';
    private static bool Delimiter(char c) => c is '(' or ')' or '[' or ']' or '<' or '>' or '/' or '%';

    // Index the original buffer directly. Content streams and CMaps still
    // use strings, but binary images are never expanded into UTF-16 here.
    private readonly PdfInput? raw;
    internal PdfSyntax(PdfInput bytes) : this("") => raw = bytes;
    private int Size => raw?.Length ?? source.Length;
    private char At(int index) => raw == null ? source[index] : (char)raw[index];

    private void SkipSpace()
    {
        while (Position < Size)
        {
            char c = At(Position);
            if (Space(c)) Position++;
            else if (c == '%')
            {
                int limit = TokenLimit(Position);
                while (Position < limit && At(Position) is not ('\r' or '\n')) Position++;
            }
            else break;
        }
    }

    // Packed object headers and indirect references have many integer tokens.
    // Avoid allocating throwaway strings, especially for failed lookahead.
    public bool NextInteger(out int value)
    {
        SkipSpace();
        int start=Position;
        if (start==Size) { value=0; return false; }
        int limit=TokenLimit(start);
        while (Position<limit && !Space(At(Position)) && !Delimiter(At(Position))) Position++;
        if (raw==null) return int.TryParse(source.AsSpan(start,Position-start),out value);
        if (Position-start>1024*1024) throw new InvalidDataException("PDF token too long.");
        return int.TryParse(raw.AsSpan(start,Position-start),out value);
    }

    public string Next()
    {
        SkipSpace();
        if (Position == Size) return "";
        int start = Position;
        char first = At(Position++);
        if (first == '(') return Literal();
        if (first=='[') return "[";
        if (first==']') return "]";
        if (first is '<' or '>' && Position < Size && At(Position) == first)
        {
            Position++;
            return first=='<' ? "<<" : ">>";
        }
        else if (first == '<') return Hex();
        else if (first == '/' || !Delimiter(first))
        {
            int limit = TokenLimit(start);
            while (Position < limit && !Space(At(Position)) && !Delimiter(At(Position))) Position++;
        }
        if (Position==start+1)
        {
            if (first=='0') return "0";
            if (first=='1') return "1";
            if (first=='R') return "R";
        }
        int length=Position-start;
        if (Tokens!=null && !Editing && length<=24)
        {
            int hash=first*31+length;
            for (int i=start+1;i<Position;i++) hash=unchecked(hash*31+At(i));
            ref string? slot=ref Tokens[hash & (Tokens.Length-1)];
            if (slot!=null && slot.Length==length)
            {
                int i=0;
                while (i<length && slot[i]==At(start+i)) i++;
                if (i==length) return slot;
            }
            return slot=raw==null ? source[start..Position] : raw.Text(start,length);
        }
        string token = raw == null ? source[start..Position] : raw.Text(start,length);
        return Editing && first == '/' && token.Contains('#') ? CanonicalName(token) : token;
    }

    // Decode regular bytes only. Delimiters, whitespace and # retain a canonical
    // escape so a serialized name can never introduce another token.
    private static string CanonicalName(string token)
    {
        const string digits = "0123456789ABCDEF";
        var name = new StringBuilder(token.Length);
        for (int i=0;i<token.Length;i++)
        {
            if (token[i] != '#') { name.Append(token[i]); continue; }
            if (i+2>=token.Length) throw new InvalidDataException("Short PDF name escape.");
            int high = digits.IndexOf(char.ToUpperInvariant(token[++i]));
            int low = digits.IndexOf(char.ToUpperInvariant(token[++i]));
            if (high<0 || low<0 || high+low==0) throw new InvalidDataException("Invalid PDF name escape.");
            char c = (char)(high*16+low);
            if (Space(c) || Delimiter(c) || c is '#' or '{' or '}')
                name.Append('#').Append(digits[high]).Append(digits[low]);
            else name.Append(c);
        }
        return name.ToString();
    }

    private string Literal()
    {
        int open=Position-1;
        while (Position<Size && Position-open<1024*1024)
        {
            char next=At(Position);
            if (next is '(' or '\\') break;
            if (next==')')
            {
                int end=Position++;
                return raw==null ? source[open..end] : raw.Text(open,end-open);
            }
            Position++;
        }
        var result = new StringBuilder(raw==null ? source[open..Position] : raw.Text(open,Position-open));
        int nesting = 1;
        while (Position < Size)
        {
            char c = At(Position++);
            if (c == '(') nesting++;
            if (c == ')' && --nesting == 0) return result.ToString();
            if (c == '\\' && Position < Size)
            {
                c = At(Position++);
                if (c is '\r' or '\n')
                {
                    if (c == '\r' && Position < Size && At(Position) == '\n') Position++;
                    continue;
                }
                if (c is >= '0' and <= '7')
                {
                    int n = c - '0';
                    for (int i = 0; i < 2 && Position < Size && At(Position) is >= '0' and <= '7'; i++)
                        n = n * 8 + At(Position++) - '0';
                    c = (char)(n & 255);
                }
                else c = c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => c };
            }
            result.Append(c);
        }
        throw new InvalidDataException("Unterminated PDF string.");
    }

    private string Hex()
    {
        var result = new StringBuilder("(");
        int high = -1;
        while (Position < Size)
        {
            char c = At(Position++);
            if (Space(c)) continue;
            if (c == '>')
            {
                if (high >= 0) result.Append((char)(high * 16));
                return result.ToString();
            }
            int value = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => throw new InvalidDataException("Invalid PDF hexadecimal digit.")
            };
            if (high < 0) high = value;
            else { result.Append((char)(high * 16 + value)); high = -1; }
        }
        throw new InvalidDataException("Unterminated PDF hex string.");
    }

    public object Value(string token, int depth = 0)
    {
        if (depth > 48 || ++values > 500_000) throw new InvalidDataException("PDF structure too complex.");
        if (token == "<<")
        {
            var dict = new Dict();
            string key;
            while ((key = Next()) != ">>")
            {
                if (!key.StartsWith('/')) throw new InvalidDataException("Invalid PDF dictionary.");
                if (Editing && dict.ContainsKey(key)) throw new InvalidDataException("Duplicate PDF dictionary key.");
                string item = Next();
                if (key == "/Contents" && raw != null)
                    dict.ContentsEnd = item.StartsWith('(') ? Position : 0;
                dict[key] = Value(item, depth + 1);
            }
            return dict;
        }
        if (token == "[")
        {
            var array = new List<object>();
            string item;
            while ((item = Next()) != "]") array.Add(Value(item, depth + 1));
            return array;
        }
        if (token is "" or ">>" or "]") throw new InvalidDataException("Missing PDF value.");
        if (int.TryParse(token, out int id))
        {
            int saved = Position;
            if (NextInteger(out int generation) && Next() == "R") return new Reference(id,generation);
            Position = saved;
        }
        return token;
    }

    public (Dict Image, byte[] Data) InlineImage(int budget, Func<object?, PdfColorSpace?> colorSpace)
    {
        var image = new Dict();
        string key;
        while ((key = Next()) != "ID")
        {
            if (!key.StartsWith('/') || image.Count > 64) throw new InvalidDataException("Invalid inline image.");
            key = key switch
            {
                "/W" => "/Width", "/H" => "/Height", "/BPC" => "/BitsPerComponent", "/CS" => "/ColorSpace",
                "/F" => "/Filter", "/DP" => "/DecodeParms", "/D" => "/Decode", "/IM" => "/ImageMask",
                "/I" => "/Interpolate", _ => key
            };
            object value = Value(Next());
            image[key] = value switch
            {
                "/G" => "/DeviceGray", "/RGB" => "/DeviceRGB", "/CMYK" => "/DeviceCMYK",
                "/DCT" => "/DCTDecode", "/Fl" => "/FlateDecode", "/AHx" => "/ASCIIHexDecode", _ => value
            };
        }
        if (Position >= source.Length || !Space(source[Position])) throw new InvalidDataException("Missing inline image separator.");
        if (source[Position++] == '\r' && Position < source.Length && source[Position] == '\n') Position++;
        int start = Position;
        byte[] data;
        object? first = image.Get("/Filter");
        if (first is List<object> filters)
        {
            if (filters.Count is 0 or > 8) throw new InvalidDataException("Invalid inline filter array.");
            first = filters[0];
        }
        switch (first)
        {
            case "/A85" or "/ASCII85Decode":
                int marker = source.IndexOf("~>",start,StringComparison.Ordinal);
                if (marker < 0) throw new InvalidDataException("Missing inline ASCII85 terminator.");
                Position = marker+2;
                data = PdfReader.DecodeAscii85(Encoding.Latin1.GetBytes(source[start..Position]),budget).ToArray();
                break;
            case "/RL" or "/RunLengthDecode":
                // 128 inside a literal is data. Only a run header can end the stream.
                while (Position < source.Length)
                {
                    int code = source[Position++];
                    if (code == 128) break;
                    Position += code < 128 ? code+1 : 1;
                }
                if (Position > source.Length) throw new InvalidDataException("Truncated inline run.");
                data = PdfReader.DecodeRuns(Encoding.Latin1.GetBytes(source[start..Position]),budget).ToArray();
                break;
            case "/LZW" or "/LZWDecode":
                object? options = image.Get("/DecodeParms");
                if (options is List<object> { Count: > 0 } list) options = list[0];
                int early = PdfReader.EarlyChange((options as Dict)?.Get("/EarlyChange"));
                data = PdfReader.DecodeLzw(default,source.AsSpan(start),budget,early,out int consumedLzw).ToArray();
                Position += consumedLzw;
                break;
            case "/AHx" or "/ASCIIHexDecode":
                data = Encoding.Latin1.GetBytes(Hex()[1..]);
                break;
            case "/DCT" or "/DCTDecode":
                int end = source.IndexOf("\xff\xd9", start, StringComparison.Ordinal);
                if (end < 0) throw new InvalidDataException("Missing JPEG terminator.");
                Position = end + 2;
                data = Encoding.Latin1.GetBytes(source[start..Position]);
                break;
            case "/Fl" or "/FlateDecode":
            {
                // Use the zlib checksum to distinguish the true end from embedded EI bytes.
                using var compressed = new ByteStream(source, start);
                using (var z = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    Span<byte> buffer = stackalloc byte[8192];
                    int count;
                    while ((count = z.Read(buffer)) > 0)
                    {
                        if (output.Length + count > budget) throw new InvalidDataException("Inline image expansion limit.");
                        output.Write(buffer[..count]);
                    }
                    data = output.ToArray();
                }
                uint a = 1, b = 0;
                foreach (byte value in data) { a = (a + value) % 65521; b = (b + a) % 65521; }
                string checksum = new([(char)(b >> 8), (char)(b & 255), (char)(a >> 8), (char)(a & 255)]);
                int consumed = (int)compressed.Position;
                int window = Math.Min(consumed, 8196);
                int check = source.IndexOf(checksum, start + consumed - window, window, StringComparison.Ordinal);
                if (check < 0) throw new InvalidDataException("Invalid inline image checksum.");
                Position = check + 4;
                break;
            }
            case null:
                int channels = colorSpace(image.Get("/ColorSpace"))?.Components ?? 0;
                if (image.Get("/ImageMask") is "true") { channels = 1; image["/BitsPerComponent"] = "1"; }
                if (channels == 0 || !int.TryParse(image.Get("/BitsPerComponent") as string, out int bits) || bits is not (1 or 2 or 4 or 8 or 16))
                    throw new NotSupportedException("Unknown inline pixel format.");
                if (!int.TryParse(image.Get("/Width") as string, out int width) || !int.TryParse(image.Get("/Height") as string, out int height)
                    || width <= 0 || height <= 0 || (long)width * height > 16_000_000) throw new InvalidDataException("Invalid inline dimensions.");
                int length = ((width * bits * channels + 7) / 8) * height;
                if (length > source.Length - start) throw new InvalidDataException("Short inline image.");
                Position += length;
                data = Encoding.Latin1.GetBytes(source[start..Position]);
                break;
            default: throw new NotSupportedException("Unsupported inline image filter.");
        }
        if (data.Length > budget || Position >= source.Length || !Space(source[Position]) || Next() != "EI")
            throw new InvalidDataException("Invalid inline image boundary.");
        return (image, data);
    }

    private sealed class ByteStream(string value, int start) : Stream
    {
        private int offset;
        public override int Read(byte[] buffer, int index, int count) => Read(buffer.AsSpan(index, count));
        public override int Read(Span<byte> buffer)
        {
            int n = Math.Min(value.Length - start - offset, buffer.Length);
            Encoding.Latin1.GetBytes(value.AsSpan(start + offset, n), buffer);
            offset += n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => value.Length - start;
        public override long Position { get => offset; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    public void SkipStream(Dict dict)
    {
        while (Position < Size && At(Position) == ' ') Position++;
        if (Position < Size && At(Position) == '\r') Position++;
        if (Position < Size && At(Position) == '\n') Position++;
        dict.Offset = Position;
        if (int.TryParse(dict.Get("/Length") as string, out int length))
        {
            if (length < 0 || length > Size - Position) throw new InvalidDataException("Invalid stream size.");
            Position += length;
        }
        else
        {
            int delta = raw == null ? source.AsSpan(Position).IndexOf("endstream",StringComparison.Ordinal)
                : raw.Find("endstream"u8,Position)-Position;
            if (delta < 0) throw new InvalidDataException("Missing endstream.");
            Position += delta;
        }
        dict.Length = Position - dict.Offset;
        if (Next() != "endstream") throw new InvalidDataException("Invalid PDF stream boundary.");
    }
}
