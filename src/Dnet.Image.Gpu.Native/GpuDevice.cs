using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Brew.Wgpu;
using Brew.Wgpu.Native;
using Buffer = Brew.Wgpu.Buffer;

namespace Dnet.Image.Gpu.Native;

/// <summary>Desktop adapter selection. Explicit graphics backends never fall back to the CPU.</summary>
public enum GpuBackend
{
    /// <summary>Try the platform's hardware backends, then use managed code in GpuPipeline.Run.</summary>
    Auto,
    /// <summary>Apple Metal.</summary>
    Metal,
    /// <summary>Vulkan on Linux or Windows.</summary>
    Vulkan,
    /// <summary>Direct3D 12 on Windows.</summary>
    Direct3D12,
    /// <summary>Use the shared managed reference implementation without opening a device.</summary>
    Cpu
}

/// <summary>Reported device name, graphics API and whether the driver identifies a CPU adapter.</summary>
public sealed record GpuAdapter(string Name, GpuBackend Backend, bool IsSoftware);

/// <summary>Owns one native device, its cached compute pipelines and uploaded surfaces. Operations are serialized per device.</summary>
public sealed class GpuDevice : IDisposable
{
    private readonly Instance instance;
    private readonly Adapter adapter;
    private readonly Device device;
    private readonly BindGroupLayout bindings;
    private readonly PipelineLayout layout;
    private readonly Dictionary<string,ComputePipeline> kernels = [];
    private readonly HashSet<GpuSurface> surfaces = [];
    private readonly ulong bindingLimit;
    private readonly nint token;
    private static long nextToken;
    private static readonly ConcurrentDictionary<nint,WeakReference<GpuDevice>> callbacks = new();
    private string? error;
    private bool disposed;

    internal object Sync { get; } = new();
    internal Device Device => device;
    internal Instance Instance => instance;
    internal BindGroupLayout Bindings => bindings;

    /// <summary>The adapter actually used for submissions.</summary>
    public GpuAdapter Adapter { get; }

    /// <summary>Open a native compute device. Software drivers are excluded unless explicitly allowed.</summary>
    public static GpuDevice Open(GpuBackend backend = GpuBackend.Auto, bool allowSoftware = false)
    {
        if (backend == GpuBackend.Auto)
        {
            if (OperatingSystem.IsMacOS()) return Open(GpuBackend.Metal,allowSoftware);
            if (OperatingSystem.IsWindows())
            {
                try { return Open(GpuBackend.Direct3D12,allowSoftware); }
                catch (InvalidOperationException dx)
                {
                    try { return Open(GpuBackend.Vulkan,allowSoftware); }
                    catch (InvalidOperationException vk)
                    {
                        throw new InvalidOperationException($"{dx.Message} {vk.Message}", new AggregateException(dx,vk));
                    }
                }
            }
            if (OperatingSystem.IsLinux()) return Open(GpuBackend.Vulkan,allowSoftware);
            throw new InvalidOperationException("No native graphics backend for this platform.");
        }
        InstanceBackends mask = backend switch
        {
            GpuBackend.Metal when OperatingSystem.IsMacOS() => InstanceBackends.Metal,
            GpuBackend.Direct3D12 when OperatingSystem.IsWindows() => InstanceBackends.Dx12,
            GpuBackend.Vulkan when OperatingSystem.IsWindows() || OperatingSystem.IsLinux() => InstanceBackends.Vulkan,
            GpuBackend.Metal or GpuBackend.Vulkan or GpuBackend.Direct3D12 =>
                throw new InvalidOperationException($"{backend} is unavailable on this platform."),
            _ => throw new ArgumentOutOfRangeException(nameof(backend))
        };
        try { return new GpuDevice(backend,mask,allowSoftware); }
        catch (Exception ex) when (ex is InvalidOperationException or AdapterRequestException or DeviceRequestException
            or ResourceCreationException or DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException or PlatformNotSupportedException or TimeoutException)
        {
            throw new InvalidOperationException($"Could not open {backend}. {ex.Message}",ex);
        }
    }

    private unsafe GpuDevice(GpuBackend requested, InstanceBackends mask, bool allowSoftware)
    {
        token = (nint)Interlocked.Increment(ref nextToken);
        callbacks[token] = new(this);
        try
        {
            instance = Instance.Create(new InstanceDescriptor { Backends = mask });
            adapter = instance.RequestAdapterBlocking();
            var info = adapter.GetInfo();
            var actual = info.Backend switch
            {
                WGPUBackendType.Metal => GpuBackend.Metal,
                WGPUBackendType.Vulkan => GpuBackend.Vulkan,
                WGPUBackendType.D3D12 => GpuBackend.Direct3D12,
                _ => throw new InvalidOperationException("Unsupported native adapter.")
            };
            if (actual != requested) throw new InvalidOperationException("Driver selected a different backend.");
            Adapter = new(string.IsNullOrWhiteSpace(info.Device) ? info.Description : info.Device,actual,
                info.Type == WGPUAdapterType.CPU);
            if (!allowSoftware && Adapter.IsSoftware) throw new InvalidOperationException("Software adapter excluded.");
            device = adapter.RequestDeviceBlocking(new DeviceDescriptor
            {
                UncapturedErrorCallback = &OnError,
                UncapturedErrorUserdata = (void*)token
            });
            var limits = device.GetLimits();
            bindingLimit = Math.Min(limits.maxBufferSize,limits.maxStorageBufferBindingSize);
            bindings = device.CreateBindGroupLayout([
                BindGroupLayoutEntry.Buffer(0,ShaderStage.Compute,WGPUBufferBindingType.ReadOnlyStorage),
                BindGroupLayoutEntry.Buffer(1,ShaderStage.Compute,WGPUBufferBindingType.Storage),
                BindGroupLayoutEntry.Buffer(2,ShaderStage.Compute,WGPUBufferBindingType.Uniform),
                BindGroupLayoutEntry.Buffer(3,ShaderStage.Compute,WGPUBufferBindingType.ReadOnlyStorage)
            ]);
            layout = device.CreatePipelineLayout([bindings]);
            Check();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // Late native callbacks must never dereference freed managed handles.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnError(WGPUDeviceImpl** _, WGPUErrorType type, WGPUStringView message, void* first, void* second)
    {
        try
        {
            if (callbacks.TryGetValue((nint)first,out var reference) && reference.TryGetTarget(out var owner))
            {
                string detail = message.data == null || message.length > 65536 ? "driver error"
                    : Encoding.UTF8.GetString((byte*)message.data,(int)message.length);
                Interlocked.CompareExchange(ref owner.error,$"{type}. {detail}",null);
            }
        }
        catch { /* Do not unwind across the native callback boundary. */ }
    }

    internal void Check()
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if (Interlocked.Exchange(ref error,null) is string failure) throw new InvalidOperationException(failure);
    }

    internal void Validate(int bytes)
    {
        if (bytes <= 0 || (ulong)bytes > bindingLimit)
            throw new InvalidOperationException($"GPU buffer exceeds the device limit of {bindingLimit} bytes.");
    }

    internal Buffer Allocate(int bytes, BufferUsage usage)
    {
        Validate(bytes);
        var buffer = device.CreateBuffer(new BufferDescriptor { Size=(ulong)bytes, Usage=usage });
        try { Check(); return buffer; }
        catch { buffer.Dispose(); throw; }
    }

    internal ComputePipeline Kernel(bool scene, string? body)
    {
        string key = scene ? "scene" : "filter:"+body;
        if (kernels.TryGetValue(key,out var existing)) return existing;
        string code = NativeShaders.common + (scene ? NativeShaders.vectors :
            "fn custom(colour:vec4u, x:i32, y:i32) -> vec4u {\n" + (body ?? "return colour;") + "\n}\n" +
            NativeShaders.filters) + NativeShaders.entry;
        using var module = device.CreateShaderModule(new ShaderModuleDescriptor
        {
            Source = ShaderSource.FromWgsl(Encoding.UTF8.GetBytes(code))
        });
        Check();
        var pipeline = device.CreateComputePipeline(module,"main"u8,layout);
        try { Check(); }
        catch { pipeline.Dispose(); throw; }
        if (kernels.Count >= 32)
        {
            string oldest = kernels.Keys.First();
            kernels[oldest].Dispose();
            kernels.Remove(oldest);
        }
        kernels.Add(key,pipeline);
        return pipeline;
    }

    /// <summary>Copy straight-alpha RGBA8 pixels to a reusable resident surface.</summary>
    public GpuSurface Upload(RgbaImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        GpuPipeline.CheckSize(image.Width,image.Height);
        lock (Sync)
        {
            Check();
            var surface = new GpuSurface(this,image);
            surfaces.Add(surface);
            return surface;
        }
    }

    internal void Forget(GpuSurface surface) => surfaces.Remove(surface);

    /// <summary>Release all remaining surfaces, cached kernels and the device.</summary>
    public void Dispose()
    {
        lock (Sync)
        {
            if (disposed) return;
            disposed = true;
            foreach (var surface in surfaces.ToArray()) surface.Dispose();
            foreach (var pipeline in kernels.Values) pipeline.Dispose();
            kernels.Clear();
            layout.Dispose();
            bindings.Dispose();
            device?.Dispose();
            adapter?.Dispose();
            instance?.Dispose();
            callbacks.TryRemove(token,out _);
        }
    }
}
