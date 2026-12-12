using System.Text.Json;

namespace Dnet.Docling;

/// <summary>Writes retrieval records directly to a caller-owned UTF-8 stream.</summary>
public static class RetrievalExport
{
    /// <summary>Writes one JSON object per line, including source, headings, page, bounds, counts and block range.</summary>
    public static void WriteJsonLines(Stream destination, IEnumerable<RetrievalChunk> chunks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        using var writer = new Utf8JsonWriter(destination);
        foreach (var item in chunks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.WriteStartObject();
            writer.WriteString("id", item.Id);
            writer.WriteString("document", item.Document);
            writer.WriteString("text", item.Text);
            writer.WriteNumber("units", item.Units);
            writer.WriteNumber("firstBlock", item.FirstBlock);
            writer.WriteNumber("lastBlock", item.LastBlock);
            if (item.PageNumber is int page) writer.WriteNumber("page", page);
            if (item.Source != null) writer.WriteString("source", item.Source);
            writer.WriteStartArray("headings");
            foreach (var heading in item.Headings) writer.WriteStringValue(heading);
            writer.WriteEndArray();
            if (item.Box is { } box)
            {
                writer.WriteStartArray("box");
                writer.WriteNumberValue(box.Left);
                writer.WriteNumberValue(box.Top);
                writer.WriteNumberValue(box.Right);
                writer.WriteNumberValue(box.Bottom);
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
            writer.Flush();
            destination.WriteByte((byte)'\n');
            writer.Reset(destination);
        }
    }
}
