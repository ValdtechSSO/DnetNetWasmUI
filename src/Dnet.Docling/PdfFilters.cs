using System.IO.Compression;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    internal static ReadOnlyMemory<byte> DecodeAscii85(ReadOnlySpan<byte> data,int limit)
    {
        using var result = new MemoryStream();
        ulong group = 0;
        int digits = 0;
        for (int i = 0; i < data.Length; i++)
        {
            byte c = data[i];
            if (c is 0 or 9 or 10 or 12 or 13 or 32) continue;
            bool end = c == '~' && i + 1 < data.Length && data[i + 1] == '>';
            if (end)
            {
                if (digits == 1) throw new InvalidDataException("Short ASCII85 group.");
                for (int j = digits; digits != 0 && j < 5; j++) group = group * 85 + 84;
            }
            else if (c == 'z' && digits == 0) digits = 5;
            else if (c is >= 33 and <= 117)
            {
                group = group * 85 + c - 33;
                if (++digits < 5) continue;
            }
            else throw new InvalidDataException("Invalid ASCII85 digit.");
            if (group > uint.MaxValue || result.Length + digits-1 > limit)
                throw new InvalidDataException("ASCII85 limit exceeded.");
            for (int j = 0; j < digits - 1; j++) result.WriteByte((byte)(group >> (24 - 8 * j)));
            if (end)
            {
                return result.GetBuffer().AsMemory(0,(int)result.Length);
            }
            group = 0;
            digits = 0;
        }
        throw new InvalidDataException("Missing ASCII85 terminator.");
    }

    private string? LastFilter(Dict stream)
    {
        object? filter = Resolve(stream.Get("/Filter"));
        if (filter is List<object> { Count: > 0 } chain) filter = Resolve(chain[^1]);
        return filter as string;
    }

    private static bool PixelFilter(string? filter) => filter is null or "/FlateDecode" or "/Fl" or
        "/LZWDecode" or "/LZW" or "/RunLengthDecode" or "/RL" or "/ASCIIHexDecode" or "/AHx" or "/ASCII85Decode" or "/A85";

    private Func<object?,object?>? streamResolver;
    private byte[]? inflateScratch;

    private ReadOnlyMemory<byte> ReadStream(Dict dict,ref int available,bool skipLast = false,
        byte[]? inline = null,bool image = false)
    {
        if (inline == null && dict.Offset == 0) throw new InvalidDataException("Missing PDF stream.");
        return DecodeStream(dict,ref available,streamResolver ??= Resolve,default,bytes,skipLast,inline,image,
            displayOnly ? inflateScratch ??= new byte[65536] : null);
    }

    // Imported streams own an encoded buffer. The reader can instead borrow ranges from its input.
    internal static ReadOnlyMemory<byte> DecodeStream(Dict dict,ref int available,Func<object?,object?> resolve,
        ReadOnlyMemory<byte> encoded,PdfInput? source=null,bool skipLast=false,byte[]? inline=null,bool image=false,
        byte[]? scratch=null)
    {
        object? filter = resolve(dict.Get("/Filter"));
        var chain = filter as List<object>;
        int total = chain?.Count ?? (filter == null ? 0 : 1);
        if (total > 8) throw new InvalidDataException("PDF filter chain limit.");
        int count = total-(skipLast ? 1 : 0);
        if (count < 0) throw new InvalidDataException("Missing terminal PDF filter.");
        if (count == 0)
        {
            if (inline != null)
            {
                if ((available -= inline.Length) < 0) throw new InvalidDataException("Inline image budget exceeded.");
                return inline;
            }
            if ((available -= source == null ? encoded.Length : dict.Length) < 0) throw new InvalidDataException("PDF stream budget exceeded.");
            return source?.AsMemory(dict.Offset,dict.Length) ?? encoded;
        }
        object? parameters = resolve(dict.Get("/DecodeParms"));
        if (parameters is List<object> list && list.Count != total) throw new InvalidDataException("Misaligned PDF filter parameters.");
        ReadOnlyMemory<byte> data = default;
        for (int i = 0; i < count; i++)
        {
            var options = parameters is List<object> parms ? resolve(parms[i]) as Dict : parameters as Dict;
            object? method = chain == null ? filter : resolve(chain[i]);
            // The syntax reader already decoded the first inline filter while
            // locating its exact end. Later filters use the same path as XObjects.
            if (i == 0 && inline != null) data = inline;
            else if (method is "/FlateDecode" or "/Fl")
            {
                using var input = i == 0 && source != null ? source.Open(dict.Offset,dict.Length) : OpenBuffer(i==0 ? encoded : data);
                using var z = new ZLibStream(input,CompressionMode.Decompress);
                // Inflate directly into owned storage. A one-byte sentinel at the
                // budget boundary distinguishes exact-length output from overflow.
                int compressed=i==0 && source!=null ? dict.Length : (i==0 ? encoded : data).Length;
                // Reuse a reader-local prefix across the many small font, form
                // and object streams. No decoded range escapes backed by scratch.
                var buffer=scratch!=null && available>=scratch.Length ? scratch :
                    new byte[Math.Min(Math.Clamp(compressed,256,16384),available)];
                int length=0;
                while (true)
                {
                    if (length==buffer.Length)
                    {
                        int extra=z.ReadByte();
                        if (extra<0) break;
                        if (length>=available) throw new InvalidDataException("PDF stream budget exceeded.");
                        Array.Resize(ref buffer,(int)Math.Min(available,2L*length));
                        buffer[length++]=(byte)extra;
                        continue; // Also check overflow if the sentinel filled the final byte.
                    }
                    int n=z.Read(buffer.AsSpan(length));
                    if (n==0) break;
                    length+=n;
                }
                data=ReferenceEquals(buffer,scratch) ? buffer.AsSpan(0,length).ToArray() : buffer.AsMemory(0,length);
            }
            else
            {
                var input = i == 0 && source != null ? source.AsSpan(dict.Offset,dict.Length) : (i==0 ? encoded : data).Span;
                data = method switch
                {
                    "/ASCIIHexDecode" or "/AHx" => DecodeHex(input,available),
                    "/ASCII85Decode" or "/A85" => DecodeAscii85(input,available),
                    "/RunLengthDecode" or "/RL" => DecodeRuns(input,available),
                    "/LZWDecode" or "/LZW" => DecodeLzw(input,default,available,EarlyChange(resolve(options?.Get("/EarlyChange"))),out _),
                    _ => throw new NotSupportedException("Unsupported PDF stream filter.")
                };
            }
            if ((available -= data.Length) < 0) throw new InvalidDataException("PDF stream budget exceeded.");
            // For a terminal pixel filter PdfImage handles prediction during
            // color conversion or preserves PNG rows without recompression.
            if ((!image || i+1 < total) && options != null && method is "/FlateDecode" or "/Fl" or "/LZWDecode" or "/LZW")
                data = UndoPrediction(data,options,resolve);
        }
        return data;

        static MemoryStream OpenBuffer(ReadOnlyMemory<byte> data)
        {
            if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray(data,out var segment))
                return new MemoryStream(segment.Array!,segment.Offset,segment.Count,false);
            return new MemoryStream(data.ToArray(),false);
        }
    }

    internal static int EarlyChange(object? value) => value switch
    {
        "0" => 0, "1" or null => 1, _ => throw new InvalidDataException("Invalid LZW EarlyChange.")
    };

    private static ReadOnlyMemory<byte> UndoPrediction(ReadOnlyMemory<byte> input,Dict options,Func<object?,object?> resolve)
    {
        int Number(string key,int fallback) => resolve(options.Get(key)) switch
        {
            null => fallback,
            string text when int.TryParse(text,out int n) && n > 0 => n,
            _ => throw new InvalidDataException("Invalid PDF predictor parameter.")
        };
        int predictor = Number("/Predictor",1);
        if (predictor == 1) return input;
        int columns = Number("/Columns",1), colors = Number("/Colors",1), bits = Number("/BitsPerComponent",8);
        if (colors > 32 || bits is not (1 or 2 or 4 or 8 or 16) || (long)columns*colors*bits > int.MaxValue-7 ||
            predictor is not (2 or >= 10 and <= 15)) throw new InvalidDataException("Invalid PDF predictor.");
        int stride = (columns*colors*bits+7)/8;
        int rowSize = predictor == 2 ? stride : stride+1;
        if (input.Length%rowSize != 0) throw new InvalidDataException("Incomplete PDF predictor row.");
        if (input.IsEmpty) return input;
        if (predictor == 2) return PdfImage.UndoTiff(input.Span,columns,colors,bits);
        var decoded = new byte[input.Length/rowSize*stride];
        for (int i = 0,j = 0; i < input.Length; i += rowSize,j += stride)
        {
            var previous = j == 0 ? default : decoded.AsSpan(j-stride,stride);
            if (!PdfImage.Unfilter(input.Span.Slice(i,rowSize),previous,decoded.AsSpan(j,stride),(colors*bits+7)/8))
                throw new InvalidDataException("Invalid PNG predictor row.");
        }
        return decoded;
    }

    private static ReadOnlyMemory<byte> DecodeHex(ReadOnlySpan<byte> data,int limit)
    {
        using var output = new MemoryStream();
        int high = -1;
        foreach (byte value in data)
        {
            if (value is 0 or 9 or 10 or 12 or 13 or 32) continue;
            if (value == '>')
            {
                if (high >= 0) output.WriteByte((byte)(high << 4));
                return output.GetBuffer().AsMemory(0,(int)output.Length);
            }
            int digit = value switch
            {
                >= 48 and <= 57 => value-48, >= 65 and <= 70 => value-55, >= 97 and <= 102 => value-87,
                _ => throw new InvalidDataException("Invalid ASCIIHex digit.")
            };
            if (output.Length >= limit) throw new InvalidDataException("PDF stream budget exceeded.");
            if (high < 0) high = digit;
            else { output.WriteByte((byte)((high << 4) | digit)); high = -1; }
        }
        throw new InvalidDataException("Missing ASCIIHex terminator.");
    }

    internal static ReadOnlyMemory<byte> DecodeRuns(ReadOnlySpan<byte> data,int limit)
    {
        using var output = new MemoryStream();
        Span<byte> run = stackalloc byte[128];
        for (int p = 0; p < data.Length;)
        {
            int code = data[p++];
            if (code == 128) return output.GetBuffer().AsMemory(0,(int)output.Length);
            int size = code < 128 ? code+1 : 257-code;
            if (output.Length+size > limit || data.Length-p < (code < 128 ? size : 1))
                throw new InvalidDataException("Invalid PDF run length.");
            if (code < 128) { output.Write(data.Slice(p,size)); p += size; }
            else { run[..size].Fill(data[p++]); output.Write(run[..size]); }
        }
        throw new InvalidDataException("Missing run length terminator.");
    }

    internal static ReadOnlyMemory<byte> DecodeLzw(ReadOnlySpan<byte> input,ReadOnlySpan<char> inline,int limit,int early,out int consumed)
    {
        // Dictionary entries reference a shorter prefix. Expand backwards
        // into one reusable buffer, including the special code == next case.
        var prefix = new ushort[4096];
        var suffix = new byte[4096];
        var stack = new byte[4096];
        using var output = new MemoryStream();
        int p = 0, bits = 0, pending = 0, width = 9, next = 258, previous = -1;
        byte first = 0;
        while (true)
        {
            while (bits < width)
            {
                if (p == (inline.IsEmpty ? input.Length : inline.Length)) throw new InvalidDataException("Truncated PDF LZW stream.");
                pending = (pending << 8) | (inline.IsEmpty ? input[p] : inline[p]);
                p++;
                bits += 8;
            }
            bits -= width;
            int code = (pending >> bits) & ((1 << width)-1);
            if (code == 257) { consumed = p; return output.GetBuffer().AsMemory(0,(int)output.Length); }
            if (code == 256) { width = 9; next = 258; previous = -1; continue; }
            if (code > next || code == next && previous < 0) throw new InvalidDataException("Invalid LZW index.");
            int cursor = stack.Length, entry = code;
            if (code == next) { stack[--cursor] = first; entry = previous; }
            while (entry >= 258)
            {
                stack[--cursor] = suffix[entry];
                entry = prefix[entry];
            }
            stack[--cursor] = first = (byte)entry;
            if (output.Length+stack.Length-cursor > limit) throw new InvalidDataException("PDF LZW expansion limit.");
            output.Write(stack.AsSpan(cursor));
            if (previous >= 0 && next < 4096)
            {
                prefix[next] = (ushort)previous;
                suffix[next++] = first;
                if (width < 12 && next+early == 1 << width) width++;
            }
            previous = code;
        }
    }
}
