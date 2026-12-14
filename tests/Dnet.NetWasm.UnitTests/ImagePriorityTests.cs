using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.ModernFormats;
using Dnet.Image.Scene;

namespace Dnet.NetWasm.UnitTests;

public sealed class ImagePriorityTests
{
    [Fact]
    public void Subpixel_precision_preserves_thin_coverage_and_original_default()
    {
        var path = DrawingPath.ParseSvg("M0 0H0.0625V1H0Z");
        var white = new Rgba(255,255,255,255);
        var canvas = new DrawingCanvas(2, 1);
        canvas.FillPath(path, white);
        Assert.Equal(0, canvas.Snapshot().Pixels[3]);
        canvas.HighPrecisionCoverage = true;
        canvas.ClipPath(path);
        canvas.FillRectangle(0, 0, 2, 1, white);
        Assert.Equal(16, canvas.Snapshot().Pixels[3]);
        var wide = DrawingCanvas.Create16(2, 1);
        wide.HighPrecisionCoverage = true;
        wide.FillPath(path, white);
        Assert.Equal(4096, wide.Pixels16[3]);
    }

    [Fact]
    public void Opaque_fast_spans_match_the_scalar_mask_path_including_reused_rows()
    {
        var random = new Random(401);
        foreach (bool precise in new[] { false, true })
        {
            var a = new DrawingCanvas(67, 45) { HighPrecisionCoverage = precise };
            var b = new DrawingCanvas(67, 45) { HighPrecisionCoverage = precise };
            var bytes = new byte[67*45*4];
            Array.Fill(bytes, (byte)255);
            b.ClipMask(RgbaImage.TakeOwnership(bytes,67,45));
            for (int i = 0; i < 80; i++)
            {
                var path = new DrawingPath().MoveTo(random.Next(-20,75),random.Next(-5,50))
                    .LineTo(random.NextDouble()*60,38).LineTo(85, random.NextDouble()*50).LineTo(-9,2).Close();
                var colour = new Rgba((byte)i, (byte)(255-i), 99, 255);
                a.FillPath(path, colour, FillRule.EvenOdd);
                b.FillPath(path, colour, FillRule.EvenOdd);
            }
            Assert.True(a.Snapshot().Pixels.SequenceEqual(b.Snapshot().Pixels));
        }
    }

    [Theory]
    [InlineData(SceneBlendMode.Normal, 150)]
    [InlineData(SceneBlendMode.Multiply, 89)]
    [InlineData(SceneBlendMode.Screen, 161)]
    [InlineData(SceneBlendMode.Difference, 100)]
    public void Layers_mask_the_group_once_and_roundtrip_without_flattening(SceneBlendMode blend, byte expected)
    {
        var ink = new SceneRecorder(4,2);
        ink.FillRectangle(0,0,4,2,new Rgba(30,40,50,255));
        ink.FillRectangle(0,0,4,2,new Rgba(200,40,50,255));
        var mask = new SceneRecorder(4,2);
        mask.FillRectangle(0,0,2,2,new Rgba(0,0,0,255));
        var project = new SceneLayers(5,2);
        var background = new DrawingCanvas(5,2);
        background.FillRectangle(0,0,5,2,new Rgba(100,50,0,255));
        project.SetBackground(background.Snapshot());
        project.Add(new SceneLayer(ink.Finish(),1) { Mask = mask.Finish(), Opacity = 128, Blend = blend });
        project.Add(new SceneLayer(ink.Finish(),-1,0,false));
        project.Update();
        Assert.Equal(expected,project.Pixels[4]);
        Assert.Equal(100,project.Pixels[12]);
        var file = project.Serialize();
        var copy = SceneLayers.Deserialize(file);
        Assert.True(project.Pixels.SequenceEqual(copy.Render().Pixels));
        Assert.True(project.Pixels.SequenceEqual(copy.Finish().Render().Pixels));
        Assert.Equal(2,copy.Count);
        Assert.False(copy[1].Visible);
        copy[0] = copy[0] with { X = -1 };
        copy.Update();
        Assert.Equal(expected,copy.Pixels[0]);
        Assert.Equal(100,copy.Pixels[4]);
        Assert.Equal(100,project.Pixels[0]);
        Assert.Throws<InvalidDataException>(() => SceneLayers.Deserialize(file,maxPixels:9));
        Assert.Throws<InvalidDataException>(() => SceneLayers.Deserialize(file,maxBytes:file.Length-1));
        Assert.Throws<InvalidDataException>(() => SceneLayers.Deserialize([.. file,0]));
        for (int n=0;n<file.Length;n+=13)
            Assert.Throws<InvalidDataException>(() => SceneLayers.Deserialize(file.AsSpan(0,n)));
    }

    private static readonly ImageDecodeLimits Budget = new()
    {
        MaxPixels = 65536, MaxFrames = 4, MaxInputBytes = 262144, MaxMetadataBytes = 4096
    };

    // Mutations can produce another valid image. Accept only bounded frames or a documented format error.
    private static void Exercise(byte[] file, Func<byte[],ImageDocument> decode, int seed)
    {
        var random = new Random(seed);
        int rejected = 0;
        for (int i = 0; i < 256; i++)
        {
            var sample = file[..(i < 64 ? i * file.Length / 64 : file.Length)];
            if (i >= 64)
                for (int j=0; j<1+i%3; j++) sample[random.Next(sample.Length)] ^= (byte)(1<<random.Next(8));
            ImageDocument image;
            try { image = decode(sample); }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
            {
                rejected++;
                continue;
            }
            Assert.InRange(image.FrameCount,1,Budget.MaxFrames);
            Assert.InRange((long)image.Width * image.Height * image.FrameCount, 1, Budget.MaxPixels);
            for (int f=0; f<image.FrameCount; f++)
                Assert.Equal(image.Width * image.Height * 4, image[f].Image.Pixels.Length);
        }
        Assert.True(rejected >= 32);
    }

    [Theory]
    [InlineData(ImageFileFormat.Png)]
    [InlineData(ImageFileFormat.Apng)]
    [InlineData(ImageFileFormat.Jpeg)]
    [InlineData(ImageFileFormat.WebP)]
    [InlineData(ImageFileFormat.Gif)]
    [InlineData(ImageFileFormat.Bmp)]
    [InlineData(ImageFileFormat.Tga)]
    [InlineData(ImageFileFormat.Ppm)]
    [InlineData(ImageFileFormat.Qoi)]
    [InlineData(ImageFileFormat.Tiff)]
    [InlineData(ImageFileFormat.Psd)]
    public void Bounded_mutation_of_encoded_images(ImageFileFormat format)
    {
        byte[] pixels = new byte[13*9*4];
        new Random(921).NextBytes(pixels);
        for (int i=3;i<pixels.Length;i+=4) pixels[i] = 255;
        var image = RgbaImage.TakeOwnership(pixels,13,9);
        var doc = format is ImageFileFormat.Apng or ImageFileFormat.WebP or ImageFileFormat.Tiff or ImageFileFormat.Gif
            ? new ImageDocument([new ImageFrame(image),new ImageFrame(image)]) : new ImageDocument(image);
        byte[] file = doc.Encode(format);
        Assert.Equal(doc.FrameCount,ImageDocument.Load(file,Budget,format).FrameCount);
        if (format == ImageFileFormat.WebP)
            Assert.Throws<InvalidDataException>(() => ModernImage.Decode(file,Budget,maxWorkingBytes:1));
        Exercise(file,b => ImageDocument.Load(b,Budget,format),713+(int)format);
    }

    [Theory]
    [InlineData("lossless-rgba8.avif")]
    [InlineData("lossless-rgba8.heic")]
    [InlineData("lossless-rgba8.jxl")]
    public void Bounded_mutation_of_modern_images(string name)
    {
        var file = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"tools/e2e/image-extensions/fixtures",name));
        Assert.Equal(1,ModernImage.Decode(file,Budget).FrameCount);
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode(file,Budget,maxWorkingBytes:1));
        Assert.Throws<InvalidDataException>(() => ModernImage.Decode16(file,Budget,maxWorkingBytes:1));
        Exercise(file,b => ModernImage.Decode(b,Budget,maxWorkingBytes:1024*1024),134);
    }

    [Fact]
    public void Real_photo_is_rejected_before_full_allocation_when_over_budget()
    {
        var file = File.ReadAllBytes(Path.Combine(LocalizationTests.FindRoot(),"samples/DnetImageLab/wwwroot/dolomitas.jpg"));
        var doc = ImageDocument.Load(file);
        Assert.Equal((1672,941),(doc.Width, doc.Height));
        var limits = new ImageDecodeLimits { MaxPixels = 1672*941-1 };
        long start = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<InvalidDataException>(() => ImageDocument.Load(file,limits));
        Assert.True(GC.GetAllocatedBytesForCurrentThread()-start < 65536);
        var png = doc.Encode(ImageFileFormat.Png);
        Assert.True(doc[0].Image.Pixels.SequenceEqual(ImageDocument.Load(png)[0].Image.Pixels));
    }
}
