// RGBA8 surfaces use one little-endian word per pixel. Pass uniforms mirror GpuSurface.Execute.
const common = `
struct Params { w:i32, h:i32, dw:i32, dh:i32, op:i32, a:i32, b:i32, c:i32, d:i32, e:i32 }
@group(0) @binding(0) var<storage, read> src: array<u32>;
@group(0) @binding(1) var<storage, read_write> dst: array<u32>;
@group(0) @binding(2) var<uniform> p: Params;
@group(0) @binding(3) var<storage, read> data: array<u32>;
fn rgba(v:u32) -> vec4u {
    return vec4u(v & 255u, (v >> 8u) & 255u, (v >> 16u) & 255u, v >> 24u);
}
fn pack(c:vec4u) -> u32 {
    return c.x | (c.y << 8u) | (c.z << 16u) | (c.w << 24u);
}
fn pixel(x:i32, y:i32) -> vec4u {
    return rgba(src[clamp(y,0,p.h-1)*p.w + clamp(x,0,p.w-1)]);
}
fn rgb(x:i32, y:i32) -> vec3i { return vec3i(pixel(x,y).rgb); }
fn over(base:vec4u, ink:vec4u, opacity:u32) -> vec4u {
    let alpha = (ink.a * opacity + 127u) / 255u;
    if (alpha == 0u) { return base; }
    let a = alpha * 255u;
    let b = base.a * (255u-alpha);
    let total = a+b;
    return vec4u((ink.rgb*a + base.rgb*b + vec3u(total/2u))/total, (total+127u)/255u);
}
`;

const filters = `
fn axis(i:i32, extent:i32, targetSize:i32) -> vec2i {
    let n = max(0,(2*i+1)*extent-targetSize);
    return vec2i(n/(2*targetSize), (n%(2*targetSize))*128/targetSize);
}
fn filterPixel(x:i32,y:i32) -> vec4u {
    if (p.op == 16) {
        let u = (x*bitcast<i32>(data[0])+y*bitcast<i32>(data[2])+bitcast<i32>(data[4])) >> 14u;
        let v = (x*bitcast<i32>(data[1])+y*bitcast<i32>(data[3])+bitcast<i32>(data[5])) >> 14u;
        if (u<0 || v<0 || u>=p.w || v>=p.h) { return vec4u(0); }
        return pixel(u,v);
    }
    if (p.op == 7) { return pixel((2*x+1)*p.w/(2*p.dw), (2*y+1)*p.h/(2*p.dh)); }
    if (p.op == 8) {
        let u = axis(x,p.w,p.dw);
        let v = axis(y,p.h,p.dh);
        let fx = u32(u.y);
        let fy = u32(v.y);
        let top = pixel(u.x,v.x)*(256u-fx) + pixel(u.x+1,v.x)*fx;
        let bottom = pixel(u.x,v.x+1)*(256u-fx) + pixel(u.x+1,v.x+1)*fx;
        return (top*(256u-fy) + bottom*fy + vec4u(32768u))/65536u;
    }
    if (p.op == 9) { return pixel(p.w-1-x,y); }
    if (p.op == 10) { return pixel(x,p.h-1-y); }
    if (p.op == 11) {
        switch p.a {
            case 1: { return pixel(y,p.h-1-x); }
            case 2: { return pixel(p.w-1-x,p.h-1-y); }
            case 3: { return pixel(p.w-1-y,x); }
            default: { return pixel(x,y); }
        }
    }
    let base = pixel(x,y);
    var c = vec3i(base.rgb);
    let mean = (c.r+c.g+c.b)/3;
    switch p.op {
        case 1: { c = vec3i(255)-c; }
        case 2: { c = vec3i(mean); }
        case 3: { c += vec3i(p.a); }
        case 4: { c = vec3i(select(0,255,mean>=p.a)); }
        case 5,6: {
            let axial = rgb(x-1,y)+rgb(x+1,y)+rgb(x,y-1)+rgb(x,y+1);
            if (p.op == 5) {
                let corners = rgb(x-1,y-1)+rgb(x+1,y-1)+rgb(x-1,y+1)+rgb(x+1,y+1);
                c = (corners + 2*axial + 4*c + vec3i(8))/16;
            } else { c = 5*c-axial; }
        }
        case 12: {
            var sum = vec3i(0);
            let r = p.a/2;
            var k = 0;
            for (var v = -r; v <= r; v++) {
                for (var u = -r; u <= r; u++) {
                    sum += rgb(x+u,y+v) * bitcast<i32>(data[k]);
                    k++;
                }
            }
            c = sum/p.b + vec3i(p.c);
        }
        case 13: {
            let u = x-p.a;
            let v = y-p.b;
            if (u>=0 && v>=0 && u<p.c && v<p.d) { return over(base,rgba(data[v*p.c+u]),u32(p.e)); }
            return base;
        }
        default: { return min(custom(base,x,y),vec4u(255u)); }
    }
    return vec4u(vec3u(clamp(c,vec3i(0),vec3i(255))),base.a);
}
`;

// ScenePacket layout in words: paint offset, clip count, device bounds, shape, clips, paint.
// Geometry is evaluated in user space at 16 subpixel positions per destination pixel.
const vectors = `
fn scalar(i:u32) -> f32 { return bitcast<f32>(data[i]); }
fn pair(i:u32) -> vec2f { return vec2f(scalar(i),scalar(i+1u)); }
fn point(i:u32, xy:vec2f) -> vec2f {
    return pair(i)*xy.x + pair(i+2u)*xy.y + pair(i+4u);
}
fn inside(i:u32, xy:vec2f) -> bool {
    let q = point(i,xy);
    let radius = scalar(i+7u);
    var winding = 0;
    for (var j=0u; j<data[i+8u]; j++) {
        let k = i+9u+4u*j;
        let a = pair(k);
        let b = pair(k+2u);
        let d = b-a;
        if (radius>0.0) {
            let t = clamp(dot(q-a,d)/max(dot(d,d),1e-30),0.0,1.0);
            let v = q-(a+d*t);
            if (dot(v,v)<=radius*radius) { return true; }
        } else if ((a.y>q.y)!=(b.y>q.y)) {
            if (q.x < a.x+(q.y-a.y)*d.x/d.y) { winding += select(-1,1,d.y>0.0); }
        }
    }
    return select(winding!=0, (winding & 1)!=0, data[i+6u]!=0u);
}
fn coverage(i:u32, pos:vec2f) -> u32 {
    var count = 0u;
    for (var k=0u; k<16u; k++) {
        let offset = (vec2f(f32(k%4u),f32(k/4u))+vec2f(0.5))*0.25;
        if (inside(i,pos+offset)) { count++; }
    }
    return (count*255u+8u)/16u;
}
fn paint(q:vec2f) -> vec4u {
    let i = data[0];
    let kind = data[i];
    if (kind==3u) {
        let w = data[i+1u];
        let h = data[i+2u];
        let index = min(vec2u(max(q,vec2f(0.0))),vec2u(w-1u,h-1u));
        return rgba(data[i+3u+index.y*w+index.x]);
    }
    let first = i+12u;
    if (kind==0u) { return rgba(data[first+1u]); }
    let origin = pair(i+7u);
    let delta = point(i+1u,q)-origin;
    let axis = pair(i+9u)-origin;
    var t = length(delta)/scalar(i+9u);
    if (kind==1u) { t = dot(delta,axis)/dot(axis,axis); }
    if (t <= scalar(first)) { return rgba(data[first+1u]); }
    let last = first + 2u*(data[i+11u]-1u);
    for (var k=first; k<last; k+=2u) {
        if (t<=scalar(k+2u)) {
            let w = (t-scalar(k))/(scalar(k+2u)-scalar(k));
            let a = vec4f(rgba(data[k+1u]));
            let b = vec4f(rgba(data[k+3u]));
            let wa = a.a*(1.0-w);
            let wb = b.a*w;
            if (wa+wb<0.5) { return vec4u(0); }
            return vec4u(vec4f((a.rgb*wa+b.rgb*wb)/(wa+wb),wa+wb)+vec4f(0.5));
        }
    }
    return rgba(data[last+1u]);
}
fn filterPixel(x:i32,y:i32) -> vec4u {
    let pos = vec2f(f32(x),f32(y));
    let base = pixel(x,y);
    if (any(pos<pair(2u)) || any(pos>=pair(4u))) { return base; }
    let shape = coverage(6u,pos);
    if (shape==0u) { return base; }
    var i = 6u;
    var clip = 255u;
    for (var k=0u; k<data[1]; k++) {
        i += 9u+4u*data[i+8u];
        clip = (clip*coverage(i,pos)+127u)/255u;
    }
    var ink = paint(point(6u,pos+vec2f(0.5)));
    ink.a = (ink.a*shape+127u)/255u;
    return over(base,ink,clip);
}
`;

const entry = `
@compute @workgroup_size(8,8)
fn main(@builtin(global_invocation_id) id:vec3u) {
    let x = i32(id.x);
    let y = i32(id.y);
    if (x<p.dw && y<p.dh) { dst[y*p.dw+x] = pack(filterPixel(x,y)); }
}`;

let cached;
async function initialize() {
    const adapter = await globalThis.navigator?.gpu?.requestAdapter();
    if (!adapter) throw new Error('WebGPU adapter unavailable');
    const device = await adapter.requestDevice();
    return { device, pipelines: new Map() };
}

function context() {
    if (!cached) {
        const pending = cached = initialize();
        const reset = () => { if (cached === pending) cached = undefined; };
        pending.then(({ device }) => device.lost.then(reset), reset);
    }
    return cached;
}

async function compile(device, vector, body) {
    const custom = 'fn custom(colour:vec4u, x:i32, y:i32) -> vec4u {\n' + (body || 'return colour;') + '\n}\n';
    const module = device.createShaderModule({ code: common + (vector ? vectors : custom + filters) + entry });
    const error = (await module.getCompilationInfo()).messages.find(m => m.type === 'error');
    if (error) throw new Error('WGSL line ' + error.lineNum + ': ' + error.message);
    return device.createComputePipelineAsync({ layout: 'auto', compute: { module, entryPoint: 'main' } });
}

function pipeline({ device, pipelines }, step) {
    const vector = step.args[4] === 14;
    const key = vector ? 'scene' : 'filter:' + step.shader;
    if (!pipelines.has(key)) {
        if (pipelines.size >= 24) pipelines.delete(pipelines.keys().next().value);
        const pending = compile(device, vector, step.shader);
        pipelines.set(key, pending);
        pending.catch(() => { if (pipelines.get(key) === pending) pipelines.delete(key); });
    }
    return pipelines.get(key);
}

// Never leave device-global scopes open across an await.
async function scoped(device, action) {
    device.pushErrorScope('out-of-memory');
    device.pushErrorScope('validation');
    let failure;
    try { action(); } catch (error) { failure = error; }
    const errors = await Promise.all([device.popErrorScope(), device.popErrorScope()]);
    const error = failure || errors.find(Boolean);
    if (error) throw error;
}

function check(device, size) {
    if (size > Math.min(device.limits.maxStorageBufferBindingSize, device.limits.maxBufferSize))
        throw new Error('Image or geometry exceeds WebGPU device limits');
}

function storage(device, size) {
    check(device, size);
    const U = GPUBufferUsage;
    return device.createBuffer({ size, usage: U.STORAGE | U.COPY_SRC | U.COPY_DST });
}

export async function upload(input, width, height) {
    let current;
    try {
        const ctx = await context();
        const { device } = ctx;
        await scoped(device, () => {
            current = storage(device, width * height * 4);
            if (input.length) device.queue.writeBuffer(current, 0, input);
        });
        return { ctx, current, spare: [] };
    } catch (error) {
        current?.destroy();
        return { failure: error.message || 'WebGPU upload failed' };
    }
}

export function begin() { return { steps: [] }; }
export function append(batch, args, data, shader) { batch.steps.push({ args, data, shader }); }

export async function dispatch(surface, batch) {
    const { ctx, spare } = surface;
    const { device } = ctx;
    const { steps } = batch;
    if (!steps.length) return '';
    const temporary = [];
    try {
        if (steps.length > 1024) throw new Error('GPU batch exceeds 1024 dispatches');
        const compiled = await Promise.all(steps.map(s => pipeline(ctx, s)));
        let result;
        await scoped(device, () => {
            const U = GPUBufferUsage;
            const alignment = device.limits.minUniformBufferOffsetAlignment;
            const stride = Math.ceil(40 / alignment) * alignment;
            const params = new Int32Array(steps.length * stride / 4);
            let maxSize = 0;
            for (let i = 0; i < steps.length; ++i) {
                const { args, data } = steps[i];
                params.set(args, i * stride / 4);
                maxSize = Math.max(maxSize, args[2]*args[3]*4);
                check(device, data.byteLength);
            }
            const uniform = device.createBuffer({ size: params.byteLength, usage: U.UNIFORM | U.COPY_DST });
            temporary.push(uniform);
            device.queue.writeBuffer(uniform, 0, params);
            // Keep the committed input intact until validation succeeds. Reuse up to two scratch buffers.
            for (let i = 0; i < Math.min(steps.length, 2); i++) {
                if (!spare[i] || spare[i].size < maxSize) {
                    const next = storage(device, maxSize);
                    spare[i]?.destroy();
                    spare[i] = next;
                }
            }
            let empty;
            const commands = device.createCommandEncoder();
            const pass = commands.beginComputePass();
            let src = surface.current;
            for (let i = 0; i < steps.length; ++i) {
                const { args, data } = steps[i];
                const dst = spare[i % 2];
                let aux = empty;
                if (data.length || !empty) {
                    aux = storage(device, data.byteLength || 4);
                    temporary.push(aux);
                    if (data.length) device.queue.writeBuffer(aux, 0, data);
                    else empty = aux;
                }
                pass.setPipeline(compiled[i]);
                pass.setBindGroup(0, device.createBindGroup({
                    layout: compiled[i].getBindGroupLayout(0),
                    entries: [
                        { binding: 0, resource: { buffer: src } },
                        { binding: 1, resource: { buffer: dst } },
                        { binding: 2, resource: { buffer: uniform, offset: i * stride, size: 40 } },
                        { binding: 3, resource: { buffer: aux } }
                    ]
                }));
                pass.dispatchWorkgroups(Math.ceil(args[2]/8), Math.ceil(args[3]/8));
                src = dst;
            }
            pass.end();
            device.queue.submit([commands.finish()]);
            result = src;
        });
        spare[spare.indexOf(result)] = surface.current;
        surface.current = result;
        return '';
    } catch (error) {
        for (const buffer of spare) buffer.destroy();
        spare.length = 0;
        return error.message || 'WebGPU dispatch failed';
    } finally {
        for (const buffer of temporary) buffer.destroy();
    }
}

export async function download(surface, size) {
    const { device } = surface.ctx;
    let readback;
    try {
        await scoped(device, () => {
            readback = device.createBuffer({size, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST});
            const commands = device.createCommandEncoder();
            commands.copyBufferToBuffer(surface.current, 0, readback, 0, size);
            device.queue.submit([commands.finish()]);
        });
        await readback.mapAsync(GPUMapMode.READ);
        return { bytes: new Uint8Array(readback.getMappedRange()).slice() };
    } catch (error) {
        return { failure: error.message || 'WebGPU readback failed' };
    } finally { readback?.destroy(); }
}

export function release(surface) {
    surface.current.destroy();
    for (const buffer of surface.spare) buffer.destroy();
}

export function pixels(result) { return result.bytes; }
export function reason(result) { return result.failure ?? ''; }
