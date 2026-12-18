using System.Text;
using Dnet.Image.Drawing;
using Dnet.Image.Typography;

namespace Dnet.Image.Scene;

public sealed partial class ImageScene
{
    private const int Version = 0x014E4353; // SCN + version byte
    private const int MaxBytes = 128 * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Write a versioned binary recording. Custom fonts are referenced by family and never embedded.</summary>
    public byte[] Serialize()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Utf8, true);
        void Size(int extra)
        {
            if (buffer.Position + extra > MaxBytes) throw new InvalidDataException("Scene exceeds 128 MiB.");
        }
        void Text(string s, int maximum)
        {
            if (s.Length > maximum) throw new InvalidDataException("Scene string too long.");
            var bytes = Utf8.GetBytes(s);
            Size(4 + bytes.Length);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
        void Matrix(SceneTransform m)
        {
            writer.Write(m.A); writer.Write(m.B); writer.Write(m.C);
            writer.Write(m.D); writer.Write(m.E); writer.Write(m.F);
        }
        void Colour(Rgba c)
        {
            writer.Write(c.Red); writer.Write(c.Green); writer.Write(c.Blue); writer.Write(c.Alpha);
        }
        void Path(Geometry g)
        {
            writer.Write((byte)g.Rule);
            Text(g.Data, 262144);
        }
        if (Count > 65536) throw new InvalidDataException("Too many scene commands.");
        writer.Write(Version); writer.Write(Width); writer.Write(Height); writer.Write(Count);
        foreach (var cmd in Commands)
        {
            writer.Write((byte)cmd.Clips.Length);
            foreach (var clip in cmd.Clips) { Matrix(clip.Matrix); Path(clip); }
            Matrix(cmd.Geometry.Matrix);
            if (cmd.Label is { } label)
            {
                writer.Write((byte)2);
                Text(label.Text, 8192);
                Text(label.Family, 4096);
                writer.Write(label.Style.Font != FontFace.Default);
                writer.Write(label.Style.FontSize);
                Colour(label.Style.Colour);
                writer.Write((byte)label.Layout.Lines[0].Direction);
                writer.Write(label.Layout.Lines[0].Baseline);
            }
            else if (cmd.Raster is { } image)
            {
                SceneRecorder.CheckSize(image.Width, image.Height);
                Size(image.Pixels.Length + 9);
                writer.Write((byte)1);
                writer.Write(image.Width); writer.Write(image.Height);
                writer.Write(image.Pixels);
            }
            else
            {
                writer.Write((byte)0);
                Path(cmd.Geometry);
                writer.Write(cmd.Stroke);
                var paint = cmd.Paint!;
                writer.Write((byte)paint.Type);
                Matrix(paint.Matrix);
                writer.Write(paint.X); writer.Write(paint.Y); writer.Write(paint.U); writer.Write(paint.V);
                if (paint.Stops.Length > 4096) throw new InvalidDataException("Too many gradient stops.");
                writer.Write(paint.Stops.Length);
                foreach (var stop in paint.Stops) { writer.Write(stop.Offset); Colour(stop.Colour); }
            }
            Size(0);
        }
        return buffer.ToArray();
    }

    /// <summary>Load a recording with bounded geometry and images. Resolve any supplied fonts by family name.</summary>
    public static ImageScene Deserialize(ReadOnlySpan<byte> data, Func<string, FontFace?>? resolveFont = null)
    {
        if (data.Length > MaxBytes) throw new InvalidDataException("Scene exceeds 128 MiB.");
        using var stream = new MemoryStream(data.ToArray(), false);
        using var reader = new BinaryReader(stream, Utf8);
        static InvalidDataException Invalid() => new("Malformed or unsupported scene recording.");
        int CountIn(int max)
        {
            int value = reader.ReadInt32();
            return (uint)value <= max ? value : throw Invalid();
        }
        byte[] Bytes(int length)
        {
            if (length > stream.Length - stream.Position) throw Invalid();
            return reader.ReadBytes(length);
        }
        string Text(int limit)
        {
            string s = Utf8.GetString(Bytes(CountIn(limit * 4)));
            return s.Length <= limit ? s : throw Invalid();
        }
        double Number()
        {
            double n = reader.ReadDouble();
            return double.IsFinite(n) ? n : throw Invalid();
        }
        SceneTransform Matrix() => new(Number(), Number(), Number(), Number(), Number(), Number());
        Rgba Colour() => new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        FillRule Rule() => (FillRule)reader.ReadByte() switch
        {
            FillRule.NonZero => FillRule.NonZero, FillRule.EvenOdd => FillRule.EvenOdd, _ => throw Invalid()
        };

        try
        {
            if (reader.ReadInt32() != Version) throw Invalid();
            var recorder = new SceneRecorder(reader.ReadInt32(), reader.ReadInt32());
            int count = CountIn(65536);
            for (int i = 0; i < count; i++)
            {
                recorder.Save();
                int clips = reader.ReadByte();
                if (clips > 32) throw Invalid();
                for (int c = 0; c < clips; c++)
                {
                    recorder.SetMatrix(Matrix());
                    var rule = Rule();
                    recorder.ClipPath(Text(262144), rule);
                }
                recorder.SetMatrix(Matrix());
                switch (reader.ReadByte())
                {
                    case 0:
                        var fill = Rule();
                        string path = Text(262144);
                        double stroke = Number();
                        var kind = (ScenePaint.Kind)reader.ReadByte();
                        var transform = Matrix();
                        double x = Number(), y = Number(), u = Number(), v = Number();
                        var stops = new GradientStop[CountIn(4096)];
                        for (int j = 0; j < stops.Length; j++) stops[j] = new(Number(), Colour());
                        var paint = kind switch
                        {
                            ScenePaint.Kind.Solid when stops.Length == 1 => ScenePaint.Solid(stops[0].Colour),
                            ScenePaint.Kind.Linear => ScenePaint.Linear(x, y, u, v, stops),
                            ScenePaint.Kind.Radial => ScenePaint.Radial(x, y, u, stops),
                            _ => throw Invalid()
                        };
                        paint = paint.Transform(transform);
                        if (stroke == 0) recorder.FillPath(path, paint, fill);
                        else recorder.DrawPath(path, stroke, paint);
                        break;
                    case 1:
                        int w = reader.ReadInt32(), h = reader.ReadInt32();
                        SceneRecorder.CheckSize(w, h);
                        recorder.DrawOwnedImage(RgbaImage.TakeOwnership(Bytes(w * h * 4), w, h));
                        break;
                    case 2:
                        string text = Text(8192), family = Text(4096);
                        var font = reader.ReadBoolean() ? resolveFont?.Invoke(family) ??
                            throw new InvalidDataException("Missing scene font " + family) : FontFace.Default;
                        float size = reader.ReadSingle();
                        var colour = Colour();
                        var direction = (TextDirection)reader.ReadByte();
                        int baseline = CountIn(65536);
                        recorder.DrawText(text, 0, baseline, size, colour, font, family, direction);
                        break;
                    default: throw Invalid();
                }
                recorder.Restore();
            }
            if (stream.Position != stream.Length) throw Invalid();
            return recorder.Finish();
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidDataException("Invalid scene data.", e);
        }
    }
}
