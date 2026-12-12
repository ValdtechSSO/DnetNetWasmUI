// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
using System.Buffers;
using System.Buffers.Text;

namespace Dnet.Photon;

/// <summary>Decode standard Base64 bytes and images.</summary>
public static class PhotonBase64
{
    /// <summary>Decode standard Base64 with optional trailing padding, without a data URL prefix.</summary>
    public static byte[] Base64ToVec(string base64)
    {
        var end = base64.Length;
        while (end > 0 && base64[end - 1] == '=') end--;
        var padding = (4 - end % 4) % 4;
        if (padding == 3 || base64.Length - end > padding) throw new FormatException("Invalid Base64.");
        if (padding != 0)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
            var digit = alphabet.IndexOf(base64[end - 1]);
            if ((digit & (padding == 1 ? 3 : 15)) != 0) throw new FormatException("Invalid Base64 trailing bits.");
        }

        // Convert skips whitespace. Requiring the exact padded length rejects any skipped quartet
        // without scanning the input twice. Shorter whitespace runs cannot form a complete quartet.
        var padded = base64.PadRight(checked(end + padding), '=');
        var bytes = new byte[padded.Length / 4 * 3 - padding];
        if (!Convert.TryFromBase64Chars(padded, bytes, out var written) || written != bytes.Length)
            throw new FormatException("Invalid Base64.");
        return bytes;
    }

    /// <summary>Decode an encoded image. A custom decoder can supply additional formats.</summary>
    public static PhotonImage Base64ToImage(string base64, Func<byte[], PhotonImage>? decoder = null) =>
        Decode(Base64ToVec(base64), decoder);

    /// <summary>Decode standard Base64 directly from UTF-8 bytes with optional trailing padding.</summary>
    public static byte[] Base64ToVec(ReadOnlySpan<byte> base64)
    {
        var end = base64.Length;
        while (end > 0 && base64[end - 1] == '=') end--;
        var padding = (4 - end % 4) % 4;
        if (padding == 3 || base64.Length - end > padding) throw new FormatException("Invalid Base64.");
        var length = checked(end + padding);
        if (length != base64.Length)
        {
            var padded = new byte[length];
            base64.CopyTo(padded);
            padded.AsSpan(end).Fill((byte)'=');
            base64 = padded;
        }
        var result = new byte[length / 4 * 3 - padding];
        if (Base64.DecodeFromUtf8(base64, result, out var consumed, out var written) != OperationStatus.Done
            || consumed != length || written != result.Length)
            throw new FormatException("Invalid Base64.");
        return result;
    }

    /// <summary>Decode a Base64 image from UTF-8 bytes. A custom decoder can supply additional formats.</summary>
    public static PhotonImage Base64ToImage(ReadOnlySpan<byte> base64, Func<byte[], PhotonImage>? decoder = null) =>
        Decode(Base64ToVec(base64), decoder);

    private static PhotonImage Decode(byte[] bytes, Func<byte[], PhotonImage>? decoder)
    {
        if (decoder != null) return decoder(bytes);
        if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10])) return PngDecoder.Decode(bytes);
        if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[255, 216])) return new JpegDecoder(bytes).Decode();
        if (bytes.AsSpan().StartsWith("RIFF"u8)) return new WebPDecoder(bytes).Decode();
        throw new NotSupportedException("Unsupported image format. Supply an image decoder for this format.");
    }
}
