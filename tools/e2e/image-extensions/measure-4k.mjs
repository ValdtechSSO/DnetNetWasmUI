import { readFile, writeFile } from 'node:fs/promises';
import { resolve, basename } from 'node:path';
import { createRequire } from 'node:module';
import assert from 'node:assert/strict';

const { chromium, webkit } = createRequire(import.meta.url)(
    '../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package');
const filters = process.argv[2] === '--filters';
const variants = process.argv.slice(filters ? 3 : 2);
if (filters) assert(variants.length >= 2, 'Supply both the earlier and current filter builds');
assert.ok(variants.length, 'Pass one or more published 4K harness directories');
// Compute independent scalar hashes outside the timed browser runs.
function reference() {
    const clip = x => Math.max(0, Math.min(65535, Math.round(x)));
    function gain(value, factor) {
        const x = value / 65535;
        const light = factor * (x <= 0.04045 ? x / 12.92 : ((x + .055) / 1.055) ** 2.4);
        return clip(65535 * (light <= .0031308 ? light * 12.92 : 1.055 * light ** (1 / 2.4) - .055));
    }
    const offsets = [830, -1721, 347, 0];
    const tables = [2 ** .15, 1, 2 ** (-.15)].map(tint => Uint16Array.from({ length: 65536 }, (_, x) => {
        const value = gain(gain(x, 2 ** (-.5)), tint);
        return clip(65535 * Math.pow(Math.max(0, Math.min(1, (value - 128) / (65000 - 128))), 1 / 1.1));
    }));
    let add = 17, invert = 17, photo = 17;
    for (let i = 0; i < 3840 * 2160 * 4; i++) {
        const value = (Math.imul(i, 193) + (i >> 10) * 347) & 65535;
        const channel = i % 4;
        add = Math.imul(add ^ clip(value + offsets[channel]), 16777619);
        invert = Math.imul(invert ^ (channel === 3 ? value : 65535 - value), 16777619);
        photo = Math.imul(photo ^ (channel === 3 ? value : tables[channel][value]), 16777619);
    }
    return [0, add, invert, photo];
}
const expected = filters ? [] : reference();
const operations = filters ? [5, 6, 7, 8, 9, 10, 11, 12, 13, 14] : [1, 2, 3];
const reports = [];
for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        for (const operation of operations) {
            for (const dir of variants) {
                const page = await browser.newPage();
                await page.route('http://localhost/**', async route => {
                    const path = new URL(route.request().url()).pathname;
                    if (!/^\/(browser\/)?[\w.-]+\.(mjs|wasm|html|json)$/.test(path)) return route.abort();
                    await route.fulfill({ body: await readFile(resolve(dir, path.slice(1))),
                        contentType: path.endsWith('.mjs') ? 'text/javascript' :
                            path.endsWith('.wasm') ? 'application/wasm' : path.endsWith('.json') ? 'application/json' : 'text/html' });
                });
                await page.goto('http://localhost/index.html');
                const result = await page.evaluate(async op => {
                    let memory;
                    for (const name of ['instantiate', 'instantiateStreaming']) {
                        const original = WebAssembly[name];
                        WebAssembly[name] = async (...args) => {
                            const result = await original(...args);
                            memory = (result.instance ?? result).exports.memory ?? memory;
                            return result;
                        };
                    }
                    const host = await (await import('./open.mjs')).open();
                    try {
                        host.edit4k(0);
                        const initial = memory.buffer.byteLength;
                        for (let i = 0; i < 2; i++) host.edit4k(op);
                        const ms = [];
                        for (let i = 0; i < 9; i++) {
                            const start = performance.now();
                            host.edit4k(op);
                            ms.push(performance.now() - start);
                        }
                        return { initial, final: memory.buffer.byteLength, hash: host.check4k(),
                            medianMs: [...ms].sort((a,b) => a-b)[4], ms };
                    } finally { await host.close(); }
                }, operation);
                // Filter comparisons use the archived implementation as their reference.
                // Recheck the same hash across both engines and every supplied build.
                if (filters) expected[operation] ??= result.hash;
                assert.equal(result.hash, expected[operation], engine.name() + " operation " + operation);
                const row = { browser: engine.name(), version: browser.version(), operation, build: basename(dir), ...result };
                console.log(JSON.stringify(row));
                reports.push(row);
                await page.close();
            }
        }
    } finally { await browser.close(); }
}
await writeFile(resolve(variants.at(-1), filters ? 'filters4k.json' : '4k.json'), JSON.stringify(reports, null, 2));
