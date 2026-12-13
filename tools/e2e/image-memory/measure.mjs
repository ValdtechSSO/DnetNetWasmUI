// Run against the same RGBA16 fixture as the desktop benchmark.
import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import assert from "node:assert/strict";

const [, , site, fixture] = process.argv;
assert(site && fixture, "Supply the AOT directory and the PNG generated with --fixture");
const png = await readFile(fixture);
assert.equal(png.readUInt32BE(16), 3840);
assert.equal(png.readUInt32BE(20), 2160);
assert.equal(png[24], 16);
const reports = [];
for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        for (const [mode, name] of ["document", "stream-buffered", "stream-null"].entries()) {
            const page = await browser.newPage();
            await page.route("http://localhost/**", async route => {
                const path = new URL(route.request().url()).pathname;
                if (path === "/input.png") return route.fulfill({ contentType: "image/png", body: png });
                if (!/^\/(browser\/)?[\w.-]+\.(mjs|wasm|html|json)$/.test(path)) return route.abort();
                await route.fulfill({ body: await readFile(resolve(site, path.slice(1))),
                    contentType: path.endsWith(".mjs") ? "text/javascript" :
                        path.endsWith(".wasm") ? "application/wasm" : path.endsWith(".json") ? "application/json" : "text/html" });
            });
            await page.goto("http://localhost/index.html");
            const measurement = await page.evaluate(async mode => {
                let memory;
                for (const name of ["instantiate", "instantiateStreaming"]) {
                    const original = WebAssembly[name];
                    WebAssembly[name] = async (...args) => {
                        const result = await original(...args);
                        memory = (result.instance ?? result).exports.memory ?? memory;
                        return result;
                    };
                }
                const host = await (await import("./open.mjs")).open();
                try {
                    const input = new Uint8Array(await (await fetch("/input.png")).arrayBuffer());
                    host.prepareMemory(input);
                    const initial = memory.buffer.byteLength;
                    const encodedBytes = host.transcodeMemory(mode);
                    const warm = memory.buffer.byteLength;
                    const samples = [];
                    for (let i = 0; i < 5; i++) {
                        const start = performance.now();
                        const size = host.transcodeMemory(mode);
                        samples.push(performance.now() - start);
                        if (size !== encodedBytes) throw Error("Inconsistent output length");
                    }
                    const final = memory.buffer.byteLength;
                    if (mode !== 2 && !host.verifyMemory()) throw Error("Different RGBA16 samples");
                    return { initial, warm, final, encodedBytes, samples, medianMs: [...samples].sort((a,b) => a-b)[2] };
                } finally { await host.close(); }
            }, mode);
            const row = { browser: engine.name(), version: browser.version(), name, inputBytes: png.length, ...measurement };
            reports.push(row);
            console.log(JSON.stringify(row));
            await page.close();
        }
    } finally { await browser.close(); }
}
await writeFile(resolve(site, "transcode4k.json"), JSON.stringify(reports, null, 2));
