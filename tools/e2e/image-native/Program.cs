using System.Diagnostics;
using System.Security.Cryptography;
using Dnet.Image;
using Dnet.Image.Gpu.Native;
using Dnet.Image.Scene;

try
{
    var backend = args.FirstOrDefault() switch
    {
        "metal" => GpuBackend.Metal,
        "vulkan" => GpuBackend.Vulkan,
        "d3d12" => GpuBackend.Direct3D12,
        "auto" or null => GpuBackend.Auto,
        _ => throw new ArgumentException("Expected metal, vulkan, d3d12 or auto.")
    };
    var image = Pattern(37,23);
    var original = image.Pixels.ToArray();
    var basic = new GpuPipeline().Invert().Brightness(17).Rotate90();
    var reference = basic.Run(image,GpuBackend.Cpu);
    Check(reference.Backend == GpuBackend.Cpu && reference.FallbackReason == null,"CPU selection");
    Check(reference.Image.Pixels[0] == Math.Clamp(272-original[22*37*4],0,255),"rotation and saturation");
    Check(reference.Image.Pixels[3] == original[22*37*4+3],"alpha");
    Throws<ArgumentOutOfRangeException>(() => basic.Run(image,(GpuBackend)777));
    Throws<ArgumentOutOfRangeException>(() => GpuDevice.Open(GpuBackend.Cpu));
    Throws<InvalidOperationException>(() => GpuDevice.Open(OperatingSystem.IsWindows() ? GpuBackend.Metal : GpuBackend.Direct3D12));
    Throws<InvalidOperationException>(() => new GpuPipeline().Run(image,GpuBackend.Cpu));
    Throws<NotSupportedException>(() => new GpuPipeline().Shader("return colour;").Run(image,GpuBackend.Cpu));

    if (args.Contains("--expect-fallback"))
    {
        Check(backend != GpuBackend.Auto,"Specify an unavailable backend to test strict selection.");
        Throws<InvalidOperationException>(() => basic.Run(image,backend));
        var result = basic.Run(image);
        Check(result.Backend == GpuBackend.Cpu && !string.IsNullOrEmpty(result.FallbackReason),"fallback status");
        Equal("CPU replay",reference.Image,result.Image);
        Console.WriteLine($"Managed fallback verified. {result.FallbackReason}");
        return 0;
    }

    bool software = args.Contains("--allow-software");
    using var device = GpuDevice.Open(backend,software);
    Console.WriteLine(device.Adapter);
    Check(backend == GpuBackend.Auto || device.Adapter.Backend == backend,"backend mismatch");
    Check(software || !device.Adapter.IsSoftware,"software adapter");
    if (device.Adapter.IsSoftware)
        Throws<InvalidOperationException>(() => GpuDevice.Open(backend));
    else
    {
        var strict = basic.Run(image,device.Adapter.Backend);
        Check(strict.Backend == device.Adapter.Backend && strict.FallbackReason == null,"strict backend");
        Equal("one-shot",reference.Image,strict.Image);
    }
    int checks = 0;
    foreach (var (name,pipeline) in Cases())
    {
        using var surface = device.Upload(image);
        var expected = pipeline.Run(image,GpuBackend.Cpu).Image;
        surface.Apply(pipeline);
        Check(surface.Width == expected.Width && surface.Height == expected.Height,name+" dimensions");
        Equal(name,expected,surface.Read());
        checks++;
    }
    using var resident = device.Upload(image);
    resident.Apply(basic);
    var copy = resident.Read();
    var crop = resident.ReadRegion(new(2,1,7,5));
    for (int i = 0; i < 5; i++)
        Check(crop.Pixels.Slice(28*i,28).SequenceEqual(copy.Pixels.Slice(((1+i)*copy.Width+2)*4,28)),"crop");
    Throws<ArgumentOutOfRangeException>(() => resident.ReadRegion(new(-1,0,1,1)));
    Throws<ArgumentOutOfRangeException>(() => resident.ReadRegion(new(0,0,0,1)));
    Throws<ArgumentOutOfRangeException>(() => resident.ReadRegion(new(0,0,1,1000)));
    Throws<InvalidOperationException>(() => resident.Apply(new GpuPipeline().Rotate90().Shader("invalid WGSL")));
    Equal("failed batch",copy,resident.Read());
    var grow = new GpuPipeline().Resize(53,45).Blur3x3().Resize(8,3).FlipHorizontal();
    resident.Apply(grow);
    Equal("second batch",grow.Run(reference.Image,GpuBackend.Cpu).Image,resident.Read());
    Equal("independent readback",reference.Image,copy);
    Check(original.AsSpan().SequenceEqual(image.Pixels),"mutated input");
    resident.Dispose();
    Throws<ObjectDisposedException>(() => resident.Read());
    Throws<ObjectDisposedException>(() => resident.Apply(basic));
    Console.WriteLine($"{checks} exact RGBA comparisons passed. Region, failed batch, reuse and disposal passed.");
    if (args.Contains("--benchmark"))
    {
        Check(!device.Adapter.IsSoftware,"Hardware required for benchmark.");
        Benchmark(device);
    }
    using var last = device.Upload(image);
    device.Dispose();
    Throws<ObjectDisposedException>(() => last.Read());
    Throws<ObjectDisposedException>(() => device.Upload(image));
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}

static IEnumerable<(string,GpuPipeline)> Cases()
{
    yield return ("invert",new GpuPipeline().Invert());
    yield return ("grayscale",new GpuPipeline().Grayscale());
    yield return ("brightness",new GpuPipeline().Brightness(-82));
    yield return ("threshold",new GpuPipeline().Threshold(121));
    yield return ("blur",new GpuPipeline().Blur3x3());
    yield return ("sharpen",new GpuPipeline().Sharpen());
    foreach (var mode in new[] { GpuSampling.Nearest,GpuSampling.Bilinear,GpuSampling.Bicubic })
    {
        yield return ($"resize {mode}",new GpuPipeline().Resize(65,13,mode));
        yield return ($"single {mode}",new GpuPipeline().Resize(1,1,mode).Resize(37,23,mode));
    }
    yield return ("flip X",new GpuPipeline().FlipHorizontal());
    yield return ("flip Y",new GpuPipeline().FlipVertical());
    for (int i = 0; i <= 3; i++) yield return ($"rotate {i}",new GpuPipeline().Rotate90(i));
    yield return ("convolution",new GpuPipeline().Convolution([-1,1,0,2,7,-2,1,-1,0],5,7));
    yield return ("affine",new GpuPipeline().Affine(new(1,.125,.25,1,-3,6),24,32));
    yield return ("contrast",new GpuPipeline().Contrast(138));
    yield return ("saturation",new GpuPipeline().Saturation(179));
    yield return ("sepia",new GpuPipeline().Sepia(118));
    yield return ("posterize",new GpuPipeline().Posterize(13));
    yield return ("lookup",new GpuPipeline().Lookup(Pattern(256,1).Pixels));
    yield return ("erode",new GpuPipeline().Erode(2));
    yield return ("dilate",new GpuPipeline().Dilate(3));
    yield return ("shader",new GpuPipeline().Shader("return colour.bgra;",(c,_,_) => new(c.Blue,c.Green,c.Red,c.Alpha)));
    var layer = Pattern(24,18);
    foreach (var blend in new[] { GpuBlendMode.Normal,GpuBlendMode.Multiply,GpuBlendMode.Screen,
        GpuBlendMode.Darken,GpuBlendMode.Lighten,GpuBlendMode.Difference,GpuBlendMode.Overlay })
        yield return ($"blend {blend}",new GpuPipeline().Composite(layer,blend,-7,8,183));
    var scene = new SceneRecorder(37,23);
    scene.ClipPath("M2 3H28V17H2Z");
    scene.FillRectangle(8,6,25,15,new Rgba(135,99,47,255));
    scene.FillRectangle(10,9,7,5,new Rgba(23,66,242,255));
    yield return ("clipped scene",new GpuPipeline().DrawScene(scene.Finish()));
    yield return ("multiple passes",new GpuPipeline().Brightness(-11).Blur3x3().Rotate90()
        .Composite(layer,6,-3,170).Resize(32,16).Contrast(122).Sharpen().Posterize(7));
}

static RgbaImage Pattern(int width,int height)
{
    var pixels = new byte[width*height*4];
    new Random(7351).NextBytes(pixels);
    for (int i = 3; i < pixels.Length; i += 28) pixels[i] = 0;
    return RgbaImage.TakeOwnership(pixels,width,height);
}

static void Check(bool ok,string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
}

static void Throws<T>(Action action) where T:Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static void Equal(string name,RgbaImage a,RgbaImage b)
{
    Check(a.Width == b.Width && a.Height == b.Height,name+" size");
    if (a.Pixels.SequenceEqual(b.Pixels)) return;
    for (int k = 0; k < a.Pixels.Length; k++)
        if (a.Pixels[k] != b.Pixels[k])
            throw new InvalidOperationException($"{name} at byte {k}. Expected {a.Pixels[k]}, received {b.Pixels[k]}.");
}

static void Benchmark(GpuDevice device)
{
    var source = Pattern(3840,2160);
    var pipeline = new GpuPipeline().Contrast(112).Saturation(126).Sepia(75)
        .Composite(Pattern(512,512),GpuBlendMode.Screen,112,98,192);
    using var resident = device.Upload(source);
    var cpuImage = source;
    var gpuImage = source;
    var residentImage = source;
    var times = new[] { new List<double>(),new List<double>(),new List<double>() };
    for (int round = 0; round < 9; round++)
    {
        for (int k = 0; k < 3; k++)
        {
            int path = (k+round)%3;
            var tick = Stopwatch.GetTimestamp();
            switch (path)
            {
                case 0: cpuImage = pipeline.Run(cpuImage,GpuBackend.Cpu).Image; break;
                case 1:
                    using (var frame = device.Upload(gpuImage))
                    {
                        frame.Apply(pipeline);
                        gpuImage = frame.Read();
                    }
                    break;
                case 2:
                    resident.Apply(pipeline);
                    residentImage = resident.Read();
                    break;
            }
            if (round >= 2) times[path].Add(Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
        }
        Equal("4K round trip",cpuImage,gpuImage);
        Equal("4K resident",cpuImage,residentImage);
    }
    string[] labels = ["Managed","Upload + compute + read","Resident + full read"];
    for (int i = 0; i < 3; i++)
    {
        times[i].Sort();
        Console.WriteLine(FormattableString.Invariant($"{labels[i]} median {times[i][3]:F2} ms, range {times[i][0]:F2}–{times[i][6]:F2} ms"));
    }
    Console.WriteLine($"Final 4K RGBA SHA256 {Convert.ToHexString(SHA256.HashData(cpuImage.Pixels))}");
}
