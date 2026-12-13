import { workerHook, trackMemory } from "./memory.mjs";
import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import assert from "node:assert/strict";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const root = resolve(process.argv[2] ?? "artifacts/image/blocks");
const width = Number(process.env.WIDTH ?? 1920), height = Number(process.env.HEIGHT ?? 1080);
const rounds = Number(process.env.ROUNDS ?? 7), warmups = 2;
const operations = ["pipeline8", "pipeline16", "jpeg", "webp", "tiff8", "tiff16", "gaussian", "sobel", "cmyk", "rgb"];
const results = [];
const paired = process.argv.includes("--paired");
for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        for (const [op, name] of operations.entries()) {
            if (paired && op < 6) continue;
            if (process.env.ONLY && !process.env.ONLY.split(",").includes(name)) continue;
            const page = await browser.newPage();
            page.on("pageerror", e => console.error(e.message));
            await page.route("http://localhost/**", async route => {
                const path = new URL(route.request().url()).pathname;
                if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
                if (!/^\/(before|after|simd|bench)\/(browser\/)?[\w.-]+$/.test(path)) return route.abort();
                let body = await readFile(resolve(root, path.slice(1)));
                if (path.endsWith("/worker.mjs")) body = workerHook + body.toString();
                const contentType = { mjs: "text/javascript", wasm: "application/wasm", json: "application/json" }[path.split(".").at(-1)];
                return route.fulfill({ body, contentType: contentType ?? "application/octet-stream" });
            });
            await trackMemory(page);
            await page.goto("http://localhost/");
            const rows = await page.evaluate(async ({ op, name, width, height, rounds, warmups, paired }) => {
                const digest = async data => Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", data)),
                    b => b.toString(16).padStart(2, "0")).join("");
                const { open } = await import("./bench/browser/ImageBlocks.mjs");
                const generator = await open();
                const input = generator.fixture(op < 6 ? op : 1, width, height);
                const profiles = op >= 8 ? [generator.profile(op - 7), generator.profile(0)] : undefined;
                await generator.close();
                const rows = [];
                if (op < 6) {
                    const modes = op < 2 ? ["sequential", "fused"] :
                        ["full", "blocks", "sink", ...(op === 3 ? ["adaptive"] : [])];
                    const hosts = [];
                    for (const [mode, variant] of modes.entries()) {
                        const host = await open();
                        host.prepare(input, op, width, height);
                        const initial = capacity();
                        const start = performance.now();
                        if (mode || op >= 2) host.configure(op);
                        rows.push({ variant, initial, setup: performance.now() - start, samples: [], inputBytes: input.length });
                        hosts.push({ host, memory: memories.at(-1) });
                    }
                    for (let r = -warmups; r < rounds; ++r) {
                        for (let j = 0; j < hosts.length; ++j) {
                            const m = (j + r + warmups) % hosts.length;
                            const { host, memory } = hosts[m];
                            const start = performance.now();
                            const n = host.run(op, m);
                            const elapsed = performance.now() - start;
                            if (r >= 0) rows[m].samples.push(elapsed);
                            if (r === -warmups) rows[m].first = memory.buffer.byteLength;
                            rows[m].final = memory.buffer.byteLength;
                            rows[m].outputBytes = n;
                        }
                    }
                    for (const [m, { host }] of hosts.entries()) {
                        // The null sink is verified by replaying the identical encoder into a collecting stream.
                        if (m === 2) host.run(op, 1);
                        const output = host.output(op);
                        rows[m].hash = await digest(output);
                        if (op < 2) rows[m].outputBytes = output.length;
                        if (op === 3) {
                            rows[m].pixels = await digest(host.pixels());
                            const bitmap = await createImageBitmap(new Blob([output], { type: "image/webp" }));
                            if (bitmap.width !== width || bitmap.height !== height) throw Error("Invalid WebP dimensions");
                            bitmap.close();
                        }
                        await host.close();
                    }
                } else {
                    const pools = [];
                    const variants = paired
                        ? [["before", "before", 2], ["after", "after", 2]]
                        : [["scalar", "before", 1], ["simd", "simd", 1], ["parallel", "after", 2]];
                    for (const [variant, folder, count] of variants) {
                        const { openImagePool } = await import("./" + folder + "/parallel.mjs");
                        const first = workers.length;
                        const start = performance.now();
                        const pool = await openImagePool({ workers: count, profiles });
                        const bytes = () => workers.slice(first, first + count).reduce((s, w) => s + w.capacity, 0);
                        rows.push({ variant, initial: bytes(), setup: performance.now() - start, samples: [], inputBytes: input.length });
                        pools.push({ pool, bytes });
                    }
                    for (let r = -warmups; r < rounds; ++r) {
                        for (let j = 0; j < pools.length; ++j) {
                            const m = (j + r + warmups) % pools.length;
                            const { pool, bytes } = pools[m];
                            const start = performance.now();
                            const output = await pool.run(name, input, width, height);
                            const elapsed = performance.now() - start;
                            if (r >= 0) rows[m].samples.push(elapsed);
                            if (r === -warmups) rows[m].first = bytes();
                            rows[m].final = bytes();
                            rows[m].outputBytes = output.length;
                            if (r === rounds - 1) rows[m].hash = await digest(output);
                        }
                    }
                    {
                        // Returning the worker's private transfer must never detach
                        // the caller's input or overwrite a previous result.
                        const w = 67, h = 89;
                        const bytes = new Uint8Array(w * h * 8 + 4).subarray(2, 2 + w * h * 8);
                        for (let i = 0; i < bytes.length; i++) bytes[i] = (i * 13 + (i >> 7)) & 255;
                        const original = await digest(bytes);
                        for (const { pool } of pools) {
                            const a = await pool.run(name, bytes, w, h, 2);
                            const expected = await digest(a);
                            const b = await pool.run(name, bytes, w, h, 2);
                            const length = w * h * (name === "cmyk" ? 6 : 8);
                            if (a.buffer === b.buffer || a.buffer.byteLength !== length ||
                                b.buffer.byteLength !== length || await digest(b) !== expected)
                                throw Error("Invalid output ownership");
                            b.fill(0);
                            if (await digest(bytes) !== original || await digest(a) !== expected)
                                throw Error("A transfer changed the source or a previous result");
                        }
                    }
                    {
                        // Exercise odd tails, halos, global alpha fallback and the large-radius scalar fallback.
                        for (const [w, h, radius] of [[1, 2, 1], [51, 79, 3], [47, 64, 0], [45, 65, 5],
                            [259, 271, 128], [53, 117, 1], [29, 1, 0], [2, 8, 1], [43, 123, 2]]) {
                            const data = new Uint16Array(w * h * 4);
                            for (let i = 0; i < data.length; i++) data[i] = i % 4 === 3 ?
                                (w === 43 ? (i >> 2) % w * 257 : i < data.length * .8 || w === 51 ? 40000 : 65535)
                                : (i * 19753 ^ i >> 4) & 65535;
                            const hashes = [];
                            for (const { pool } of pools)
                                hashes.push(await digest(await pool.run(name, new Uint8Array(data.buffer), w, h, radius)));
                            if (new Set(hashes).size !== 1) throw Error("Band mismatch " + [name, w, h, hashes]);
                        }
                    }
                    for (const { pool } of pools) {
                        pool.close();
                        let rejected = false;
                        try { await pool.run(name, input, width, height); } catch { rejected = true; }
                        if (!rejected) throw Error("A closed pool accepted work");
                    }
                }
                return rows;
            }, { op, name, width, height, rounds, warmups, paired });
            for (const row of rows) {
                const sorted = row.samples.slice().sort((a,b) => a - b);
                row.median = (sorted[Math.floor((rounds-1)/2)] + sorted[Math.floor(rounds/2)]) / 2;
                assert(row.initial > 0 && row.final >= row.initial, "Missing Wasm memory");
                if (op >= 6) assert.equal(row.first, row.final, name + " worker memory growth");
                if (op === 3) assert.equal(row.pixels, rows[0].pixels, name + " RGBA");
                if (op !== 3 || row.variant === "adaptive") assert.equal(row.hash, rows[0].hash, name + " " + row.variant);
                console.log(engine.name(), name, row.variant, row.median.toFixed(2), (row.first/1048576).toFixed(2),
                    (row.final/1048576).toFixed(2), row.outputBytes);
            }
            results.push({ engine: engine.name(), version: browser.version(), name, width, height, rounds, warmups, rows });
            await writeFile(resolve(root, process.env.REPORT ?? "results.json"), JSON.stringify(results, null, 2));
            await page.close();
        }
    } finally { await browser.close(); }
}
