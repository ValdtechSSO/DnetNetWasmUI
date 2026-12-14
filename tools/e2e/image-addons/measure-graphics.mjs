// Run after tools/e2e/image-addons/run.sh. Each case opens a fresh AOT module.
import { readFile, writeFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { createRequire } from 'node:module';
import assert from 'node:assert/strict';

const { chromium, webkit } = createRequire(import.meta.url)(
    '../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package');
const root = resolve('artifacts/image-addons');
const names = ['full-scene', 'dirty-scene', 'cpu', 'gpu-roundtrip', 'gpu-resident', 'gpu-resident-full'];
const hardware = process.argv.includes('--hardware');
const reports = [];
const hashes = [];
for (const engine of hardware ? [chromium] : [chromium, webkit]) {
    const gpu = engine === chromium;
    const browser = await engine.launch({channel: hardware ? 'chromium' : undefined,
        args: hardware ? (process.platform === 'darwin' ? ['--use-angle=metal'] : []) : gpu ? ['--enable-unsafe-webgpu','--use-angle=swiftshader',
        ...(process.platform === 'linux' ? ['--enable-features=Vulkan','--use-vulkan=swiftshader'] : [])] : []});
    try {
        for (let mode=0; mode<(gpu ? names.length : 3); mode++) {
            const page = await browser.newPage();
            await page.route('http://localhost/**', async route => {
                const path = new URL(route.request().url()).pathname;
                if (!/^\/(browser\/)?[\w.-]+\.(mjs|wasm|html|json)$/.test(path)) return route.abort();
                await route.fulfill({body: await readFile(resolve(root,'site',path.slice(1))),
                    contentType: path.endsWith('.mjs') ? 'text/javascript' :
                        path.endsWith('.wasm') ? 'application/wasm' : path.endsWith('.json') ? 'application/json' : 'text/html'});
            });
            await page.goto('http://localhost/index.html');
            const result = await page.evaluate(async op => {
                let memory, active = 0, peak = 0, adapter = '';
                for (const name of ['instantiate','instantiateStreaming']) {
                    const original = WebAssembly[name];
                    WebAssembly[name] = async (...args) => {
                        const result = await original(...args);
                        memory = (result.instance ?? result).exports.memory ?? memory;
                        return result;
                    };
                }
                if (op >= 3) {
                    const a = await navigator.gpu.requestAdapter();
                    if (!a) throw Error('No WebGPU adapter available');
                    const info = a.info;
                    adapter = [info.vendor, info.architecture, info.device, info.description].filter(Boolean).join(' ');
                    if (info.isFallbackAdapter || a.isFallbackAdapter) adapter += ' (fallback)';
                    // Track logical resource sizes through explicit destroy, excluding driver padding and staging.
                    for (const name of ['createBuffer','createTexture']) {
                        const create = GPUDevice.prototype[name];
                        GPUDevice.prototype[name] = function (desc) {
                            const resource = create.call(this,desc);
                            const bytes = name === 'createBuffer' ? desc.size : resource.width*resource.height*4;
                            active += bytes;
                            peak = Math.max(peak,active);
                            const destroy = resource.destroy.bind(resource);
                            resource.destroy = () => { active -= bytes; resource.destroy = destroy; destroy(); };
                            return resource;
                        };
                    }
                }
                const host = await (await import('./browser/ImageAddons.mjs')).open();
                try {
                    const initial = memory.buffer.byteLength;
                    await host.setupGraphics(op);
                    const setup = memory.buffer.byteLength;
                    for (let i=0;i<2;i++) await host.drawGraphics(op);
                    const ms = [];
                    let pixels;
                    for (let i=0;i<7;i++) {
                        const start = performance.now();
                        pixels = await host.drawGraphics(op);
                        ms.push(performance.now()-start);
                    }
                    const wasmBytes = memory.buffer.byteLength;
                    const gpuPeakBytes = peak;
                    const hash = await host.finishGraphics(op);
                    if (active) throw Error('Device resources still live: '+active);
                    return {initial,setup,wasmBytes,gpuPeakBytes,adapter,pixels,hash,medianMs:[...ms].sort((a,b)=>a-b)[3],ms};
                } finally { await host.close(); }
            },mode);
            if (hardware && mode >= 3 && (!result.adapter || /software|swiftshader|fallback|llvmpipe|lavapipe|warp/i.test(result.adapter)))
                throw Error('Hardware run rejected: ' + result.adapter);
            const group = mode < 2 ? 0 : 1;
            hashes[group] ??= result.hash;
            assert.equal(result.hash,hashes[group],names[mode]);
            assert.equal(result.pixels,mode === 1 ? 224*128 : mode === 4 ? 512*512 : 3840*2160);
            const row = {browser:engine.name(),version:browser.version(),operation:names[mode],...result};
            reports.push(row);
            console.log(JSON.stringify(row));
            await page.close();
        }
    } finally { await browser.close(); }
}
await writeFile(resolve(root, hardware ? 'graphics4k-hardware.json' : 'graphics4k.json'),JSON.stringify(reports,null,2)+'\n');
