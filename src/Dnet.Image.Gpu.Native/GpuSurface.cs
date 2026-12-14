using Brew.Wgpu;
using Brew.Wgpu.Native;
using Dnet.Image.Scene;
using Buffer = Brew.Wgpu.Buffer;

namespace Dnet.Image.Gpu.Native;

public sealed partial class GpuPipeline
{
    /// <summary>Execute once. Auto retries the original input on the managed CPU after a native failure.</summary>
    public GpuResult Run(RgbaImage source, GpuBackend backend = GpuBackend.Auto)
    {
        ArgumentNullException.ThrowIfNull(source);
        CheckSize(source.Width,source.Height);
        var passes = Snapshot();
        string? reason = null;
        if (backend != GpuBackend.Cpu)
        {
            try
            {
                using var device = GpuDevice.Open(backend);
                using var surface = device.Upload(source);
                surface.Execute(passes);
                return new(surface.Read(),device.Adapter.Backend,null);
            }
            catch (Exception ex) when (backend == GpuBackend.Auto && ex is InvalidOperationException or TimeoutException or ResourceCreationException)
            {
                reason = ex.Message;
            }
        }
        return Managed(source.Pixels.ToArray(),source.Width,source.Height,passes,reason);
    }
}

/// <summary>Device-resident RGBA8 pixels. Reuse this surface to avoid transfers between image operations.</summary>
public sealed class GpuSurface : IDisposable
{
    private const BufferUsage ImageUsage = BufferUsage.Storage | BufferUsage.CopySrc | BufferUsage.CopyDst;
    private readonly GpuDevice owner;
    private readonly Buffer[] slots = new Buffer[3];
    private readonly int[] capacity = new int[3];
    private int current;
    private bool disposed;

    /// <summary>Current pixel width.</summary>
    public int Width { get; private set; }

    /// <summary>Current pixel height.</summary>
    public int Height { get; private set; }

    internal GpuSurface(GpuDevice owner, RgbaImage image)
    {
        this.owner = owner;
        Width = image.Width;
        Height = image.Height;
        try
        {
            Ensure(0,image.Pixels.Length);
            owner.Device.Queue.WriteBuffer<byte>(slots[0],0,image.Pixels);
            owner.Check();
        }
        catch { Dispose(); throw; }
    }

    private void Ensure(int index, int bytes)
    {
        if (capacity[index] >= bytes) return;
        var buffer = owner.Allocate(bytes,ImageUsage);
        slots[index].Dispose();
        slots[index] = buffer;
        capacity[index] = bytes;
    }

    /// <summary>Submit all passes in order. Intermediate results stay on the device until Read or ReadRegion.</summary>
    public void Apply(GpuPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        Execute(pipeline.Snapshot());
    }

    internal void Execute(GpuPipeline.Pass[] passes)
    {
        lock (owner.Sync)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            owner.Check();
            int w = Width, h = Height, index = current, count = 0;
            // Do not write to the original slot until the entire batch has been accepted.
            int Next(int src) => src == (current+1)%3 ? (current+2)%3 : (current+1)%3;
            var sizes = new int[3];
            foreach (var pass in passes)
            {
                (w,h) = pass.Size(w,h);
                int repeat = pass.Scene?.Count ?? 1;
                if (repeat > 512 || count + repeat > 1024) throw new InvalidOperationException("GPU command budget exceeded.");
                count += repeat;
                for (int i = 0; i < repeat; i++)
                {
                    index = Next(index);
                    sizes[index] = Math.Max(sizes[index],w*h*4);
                }
            }
            if (count == 0) return;
            for (int i = 0; i < 3; i++) Ensure(i,sizes[i]);
            var gpu = owner.Device;
            using var encoder = gpu.CreateCommandEncoder();
            using var empty = owner.Allocate(4,BufferUsage.Storage);
            // 256-byte alignment allows all ten-word parameter blocks to share a uniform buffer.
            const int stride = 256;
            var uniforms = new int[count*stride/4];
            using var args = owner.Allocate(count*stride,BufferUsage.Uniform | BufferUsage.CopyDst);
            int step = 0;
            index = current;
            w = Width;
            h = Height;
            foreach (var pass in passes)
            {
                var (dw,dh) = pass.Size(w,h);
                var pipeline = owner.Kernel(pass.Scene != null,pass.Shader);
                int repeat = pass.Scene?.Count ?? 1;
                for (int i = 0; i < repeat; i++,step++)
                {
                    int dst = Next(index);
                    ReadOnlySpan<int> values = [w,h,dw,dh,pass.Op,pass.A,pass.B,pass.C,pass.D,pass.E];
                    values.CopyTo(uniforms.AsSpan(step*stride/4));
                    var data = pass.Scene == null ? pass.Data : ScenePacket.Encode(pass.Scene.Commands[i]);
                    using var extra = data == null ? default :
                        owner.Allocate(data.Length,BufferUsage.Storage | BufferUsage.CopyDst);
                    if (data != null) gpu.Queue.WriteBuffer<byte>(extra,0,data);
                    using var group = gpu.CreateBindGroup(owner.Bindings,[
                        BindGroupEntry.Buffer(0,slots[index]),
                        BindGroupEntry.Buffer(1,slots[dst]),
                        BindGroupEntry.Buffer(2,args,(ulong)(step*stride),40),
                        BindGroupEntry.Buffer(3,data == null ? empty : extra)
                    ]);
                    owner.Check();
                    using (var compute = encoder.BeginComputePass())
                    {
                        compute.SetPipeline(pipeline);
                        compute.SetBindGroup(0,group);
                        compute.DispatchWorkgroups((uint)(dw+7)/8,(uint)(dh+7)/8,1);
                    }
                    owner.Check();
                    index = dst;
                }
                (w,h) = (dw,dh);
            }
            gpu.Queue.WriteBuffer<int>(args,0,uniforms);
            using var commands = encoder.Finish();
            owner.Check();
            gpu.Queue.Submit(commands);
            owner.Check();
            current = index;
            Width = w;
            Height = h;
        }
    }

    /// <summary>Wait for the submitted work and return an independent full-frame copy.</summary>
    public RgbaImage Read()
    {
        lock (owner.Sync) return ReadRegion(new(0,0,Width,Height));
    }

    /// <summary>Read only the requested in-bounds rectangle into a new image.</summary>
    public RgbaImage ReadRegion(SceneRegion region)
    {
        lock (owner.Sync)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            owner.Check();
            if (region.Width <= 0 || region.Height <= 0 || region.X < 0 || region.Y < 0 ||
                region.X > Width-region.Width || region.Y > Height-region.Height)
                throw new ArgumentOutOfRangeException(nameof(region));
            int pitch = region.Width*4, bytes = pitch*region.Height;
            using var staging = owner.Allocate(bytes,BufferUsage.CopyDst | BufferUsage.MapRead);
            using var encoder = owner.Device.CreateCommandEncoder();
            if (region.Width == Width)
                encoder.CopyBufferToBuffer(slots[current],(ulong)(region.Y*pitch),staging,0,(ulong)bytes);
            else for (int y = 0; y < region.Height; y++)
                encoder.CopyBufferToBuffer(slots[current],(ulong)(((region.Y+y)*Width+region.X)*4),
                    staging,(ulong)(y*pitch),(ulong)pitch);
            using var commands = encoder.Finish();
            owner.Check();
            owner.Device.Queue.Submit(commands);
            owner.Check();
            var status = staging.MapBlocking(owner.Instance,MapMode.Read,0,(nuint)bytes);
            if (status != WGPUMapAsyncStatus.Success) throw new InvalidOperationException("Native GPU readback failed.");
            try
            {
                owner.Check();
                var result = staging.GetConstMappedRange<byte>(0,(nuint)bytes).ToArray();
                return RgbaImage.TakeOwnership(result,region.Width,region.Height);
            }
            finally { staging.Unmap(); }
        }
    }

    /// <summary>Release resident storage. Disposing the owning device also releases the surface.</summary>
    public void Dispose()
    {
        lock (owner.Sync)
        {
            if (disposed) return;
            disposed = true;
            foreach (var buffer in slots) buffer.Dispose();
            owner.Forget(this);
        }
    }
}
