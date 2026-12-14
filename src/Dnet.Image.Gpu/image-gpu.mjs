// One packed RGBA8 word per pixel. Integer arithmetic matches the managed fallback.
const code = `
struct Params { width: i32, height: i32, op: i32, amount: i32 }
@group(0) @binding(0) var<storage, read> src: array<u32>;
@group(0) @binding(1) var<storage, read_write> dst: array<u32>;
@group(0) @binding(2) var<uniform> p: Params;

fn rgb(x: i32, y: i32) -> vec3i {
    let v = src[clamp(y, 0, p.height - 1) * p.width + clamp(x, 0, p.width - 1)];
    return vec3i(vec3u(v & 255u, (v >> 8u) & 255u, (v >> 16u) & 255u));
}

@compute @workgroup_size(8, 8)
fn main(@builtin(global_invocation_id) id: vec3u) {
    let x = i32(id.x);
    let y = i32(id.y);
    if (x >= p.width || y >= p.height) { return; }
    let i = y * p.width + x;
    var c = rgb(x, y);
    let mean = (c.r + c.g + c.b) / 3;
    switch p.op {
        case 1: { c = vec3i(255) - c; }
        case 2: { c = vec3i(mean); }
        case 3: { c += vec3i(p.amount); }
        case 4: { c = vec3i(select(0, 255, mean >= p.amount)); }
        default: {
            let axial = rgb(x-1,y) + rgb(x+1,y) + rgb(x,y-1) + rgb(x,y+1);
            if (p.op == 5) {
                let corners = rgb(x-1,y-1) + rgb(x+1,y-1) + rgb(x-1,y+1) + rgb(x+1,y+1);
                c = (corners + 2 * axial + 4 * c + vec3i(8)) / 16;
            } else {
                c = 5 * c - axial;
            }
        }
    }
    let outColor = vec3u(clamp(c, vec3i(0), vec3i(255)));
    dst[i] = (src[i] & 0xff000000u) | outColor.r | (outColor.g << 8u) | (outColor.b << 16u);
}`;

let cached;
async function initialize() {
    const adapter = await globalThis.navigator?.gpu?.requestAdapter();
    if (!adapter) throw new Error('WebGPU adapter unavailable');
    const device = await adapter.requestDevice();
    try {
        const module = device.createShaderModule({ code });
        const info = await module.getCompilationInfo();
        const failure = info.messages.find(m => m.type === 'error');
        if (failure) throw new Error('WGSL line ' + failure.lineNum + ': ' + failure.message);
        const pipeline = await device.createComputePipelineAsync({
            layout: 'auto', compute: { module, entryPoint: 'main' }
        });
        return { device, pipeline };
    } catch (error) {
        device.destroy();
        throw error;
    }
}

function context() {
    if (!cached) {
        const pending = cached = initialize();
        const reset = () => { if (cached === pending) cached = undefined; };
        pending.then(({ device }) => device.lost.then(reset), reset);
    }
    return cached;
}

export async function process(input, width, height, steps) {
    const buffers = [];
    try {
        const { device, pipeline } = await context();
        const size = input.byteLength;
        const gx = Math.ceil(width / 8), gy = Math.ceil(height / 8);
        if (size > device.limits.maxStorageBufferBindingSize ||
            Math.max(gx, gy) > device.limits.maxComputeWorkgroupsPerDimension)
            throw new Error('Image exceeds WebGPU device limits');

        const buffer = (size, usage) => {
            const b = device.createBuffer({ size, usage });
            buffers.push(b);
            return b;
        };
        // Pop both scopes before yielding so concurrent calls cannot steal each other's errors.
        device.pushErrorScope('out-of-memory');
        device.pushErrorScope('validation');
        let readback, errors;
        try {
            const U = GPUBufferUsage;
            const storage = U.STORAGE | U.COPY_SRC;
            let src = buffer(size, storage | U.COPY_DST), dst = buffer(size, storage);
            readback = buffer(size, U.MAP_READ | U.COPY_DST);
            const stride = Math.max(16, device.limits.minUniformBufferOffsetAlignment);
            const params = new Int32Array(steps.length * stride / 4);
            for (let i = 0; i < steps.length; ++i)
                params.set([width, height, steps[i] & 255, steps[i] >> 8], i * stride / 4);
            const uniform = buffer(params.byteLength, U.UNIFORM | U.COPY_DST);
            device.queue.writeBuffer(src, 0, input);
            device.queue.writeBuffer(uniform, 0, params);
            const commands = device.createCommandEncoder();
            const pass = commands.beginComputePass();
            pass.setPipeline(pipeline);
            for (let i = 0; i < steps.length; ++i) {
                pass.setBindGroup(0, device.createBindGroup({
                    layout: pipeline.getBindGroupLayout(0),
                    entries: [
                        { binding: 0, resource: { buffer: src } },
                        { binding: 1, resource: { buffer: dst } },
                        { binding: 2, resource: { buffer: uniform, offset: i * stride, size: 16 } }
                    ]
                }));
                pass.dispatchWorkgroups(gx, gy);
                [src, dst] = [dst, src];
            }
            pass.end();
            commands.copyBufferToBuffer(src, 0, readback, 0, size);
            device.queue.submit([commands.finish()]);
        } finally {
            errors = Promise.all([device.popErrorScope(), device.popErrorScope()]);
        }
        const error = (await errors).find(Boolean);
        if (error) throw error;
        await readback.mapAsync(GPUMapMode.READ);
        return { bytes: new Uint8Array(readback.getMappedRange()).slice() };
    } catch (error) {
        return { failure: error?.message || 'WebGPU processing failed' };
    } finally {
        for (const buffer of buffers) buffer.destroy();
    }
}

export function pixels(result) { return result.bytes; }
export function reason(result) { return result.failure ?? ''; }
