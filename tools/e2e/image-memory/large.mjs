// node tools/e2e/image-memory/large.mjs <ImageBench publication> [jpeg|png|webp|all] [reference.json] [--stress|--small|--4k|--12mp|--edges] [--workers|--blocked] [--rss] [--legacy-png] [--prefix-webp]
import { readFile, writeFile } from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { resolve } from "node:path";
import assert from "node:assert/strict";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const stress = process.argv.includes("--stress");
const small = process.argv.includes("--small");
const fourK = process.argv.includes("--4k");
const twelveMP = process.argv.includes("--12mp");
const edges = process.argv.includes("--edges");
// Both older schedulers resize a second time for VP8L. The earlier of
// the two also limits PNG to two workers at 4K.
const legacyPng = process.argv.includes("--legacy-png");
const prefixWebP = legacyPng || process.argv.includes("--prefix-webp");
const rss = process.argv.includes("--rss");
const blocked = process.argv.includes("--blocked");
assert([stress, small, fourK, twelveMP, edges].filter(Boolean).length <= 1);
const parallel = process.argv.includes("--workers");
const [site, format = "all", reference] = process.argv.slice(2).filter(arg => !arg.startsWith("--"));
const formats = ["jpeg", "png", "webp"];
assert(site && (formats.includes(format) || format === "all"));
const previous = reference && JSON.parse(await readFile(reference));
const photo = await readFile(new URL("../../../samples/DnetImageLab/wwwroot/dolomitas.jpg", import.meta.url));
const results = [];
const sizes = edges ? [[1027, 667]] : twelveMP ? [[4001, 3001]] : fourK ? [[3840, 2160]] : small ? [[1672, 941]] : stress ? [[8000, 6000]] : [[3840, 2160], [6000, 4000], [7680, 4320], [8000, 6000]];
assert(!(blocked && parallel));
const report = resolve(site, "large-" + format + (rss ? "-rss" : "") + (blocked ? "-blocked" : "") + (edges ? "-edges" : twelveMP ? "-12mp" : fourK ? "-4k" : small ? "-small" : stress ? "-stress" : "") + ".json");

// Sample the browser and its descendants in a separate run. Summed resident
// sets include shared mappings more than once. Services outside this process
// tree are invisible. Never use these runs for the timing comparison.
function observe(pid) {
    const start = Date.now(), samples = [];
    function sample() {
        const processes = execFileSync("ps", ["-axo", "pid=,ppid=,rss="], { encoding: "utf8" })
            .trim().split("\n").map(line => line.trim().split(/\s+/).map(Number));
        const ids = new Set([pid]);
        for (const id of ids)
            for (const [child, parent] of processes) if (parent === id) ids.add(child);
        const total = processes.reduce((sum, [id, , kb]) => sum + (ids.has(id) ? kb : 0), 0);
        samples.push({ ms: Date.now() - start, count: ids.size, bytes: total * 1024 });
    }
    sample();
    const timer = setInterval(sample, 50);
    return () => {
        clearInterval(timer);
        return { samples, peak: Math.max(...samples.map(s => s.bytes)), initial: samples[0].bytes };
    };
}

async function measure(page, params) {
    await page.route("http://localhost/**", async route => {
        const path = new URL(route.request().url()).pathname;
        if (edges && path === "/editor-source.mjs")
            return route.fulfill({ contentType: "text/javascript", body: await readFile(
                new URL("../../../src/Dnet.NetWasm.ImageEditor/dnet-image-editor.mjs", import.meta.url)) });
        if (path === "/photo.jpg") return route.fulfill({ contentType: "image/jpeg", body: photo });
        if (!/^\/(browser\/|_content\/Dnet\.NetWasm\.ImageEditor\/worker\/)?[\w.-]+\.(mjs|wasm|html|json|png|type-symbols)$/.test(path))
            return route.abort();
        const type = { mjs: "text/javascript", wasm: "application/wasm", json: "application/json", html: "text/html", png: "image/png" };
        let body = await readFile(resolve(site, path.slice(1)));
        // Instrument worker memory only in this test. Count its capacity in
        // every reply without passing any extra data through the production API.
        if (path.endsWith("/dispatch.mjs")) body = `
            let measuredMemory;
            for (const name of ["instantiate", "instantiateStreaming"]) {
                const original = WebAssembly[name];
                WebAssembly[name] = async (...args) => {
                    const result = await original(...args);
                    measuredMemory = (result.instance ?? result).exports.memory ?? measuredMemory;
                    return result;
                };
            }
            const send = self.postMessage.bind(self);
            self.postMessage = (data, transfers) => send({ ...data, capacity: measuredMemory?.buffer.byteLength }, transfers);
        ` + body;
        await route.fulfill({ contentType: type[path.split(".").at(-1)] ?? "application/octet-stream", body });
    });
    await page.goto("http://localhost/index.html");
    return page.evaluate(async ({ width, height, codec, cap, rounds, edges, blocked }) => {
        let memory;
        for (const name of ["instantiate", "instantiateStreaming"]) {
            const original = WebAssembly[name];
            WebAssembly[name] = async (...args) => {
                const result = await original(...args);
                memory = (result.instance ?? result).exports.memory ?? memory;
                return result;
            };
        }
        let replays = 0, cachedRows = null;
        const workerBytes = new Map();
        window.Worker = class extends Worker {
            constructor(...args) {
                super(...args);
                this.addEventListener("message", e => {
                    workerBytes.set(this, e.data.capacity);
                    if (e.data.result?.start != null) cachedRows = (cachedRows ?? 0) + e.data.result.start;
                });
            }
            postMessage(data, transfer) {
                if (data.type === "prepare" && data.args[8] === true) replays++;
                super.postMessage(data, transfer);
            }
            terminate() {
                workerBytes.delete(this);
                super.terminate();
            }
        };
        if (blocked) window.Worker = undefined;
        const { open } = await import("./browser/ImageBench.mjs");
        const { canvasImports } = await import("./canvas.mjs");
        const viewport = document.createElement("div");
        viewport.style.cssText = "position:absolute;width:1280px;height:720px";
        const canvas = document.createElement("canvas"), preview = document.createElement("canvas");
        const box = document.createElement("div"), label = document.createElement("span");
        box.style.cssText = "position:absolute;left:var(--_crop-left);top:var(--_crop-top);width:var(--_crop-width);height:var(--_crop-height)";
        viewport.append(canvas, preview, box, label);
        document.body.append(viewport);
        const editor = { node: (_, key) => ({ viewport, canvas, preview, box, label })[key] };
        const host = await open({ modules: { editor, canvas: canvasImports } });
        const id = "netwasm";
        const hash = async data => Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", data)),
            b => b.toString(16).padStart(2, "0")).join("");
        try {
            // Populate the editable canvas directly so source encoding, decoding and
            // the maximum file upload size do not determine the export measurement.
            const input = new Uint8Array(await (await fetch("/logo.png")).arrayBuffer());
            await host.beginEdit(id, input, codec, cap, 95);
            canvas.width = width + 16;
            canvas.height = height + 16;
            canvas.style.width = canvas.width / 4 + "px";
            canvas.style.height = canvas.height / 4 + "px";
            const bitmap = await createImageBitmap(await (await fetch("/photo.jpg")).blob());
            const ctx = canvas.getContext("2d");
            ctx.fillStyle = ctx.createPattern(bitmap, "repeat");
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            bitmap.close();
            ctx.clearRect(18, 19, 127, 141);
            ctx.fillStyle = "rgba(120,72,200,0.5)";
            ctx.fillRect(70, 32, 90, 124);
            if (edges) {
                const image = ctx.createImageData(canvas.width, canvas.height);
                let seed = 0xac1234;
                for (let i = 0; i < image.data.length; i++)
                    image.data[i] = (seed = Math.imul(seed, 1664525) + 1013904223 | 0) >>> 24;
                ctx.putImageData(image, 0, 0);
            }
            host.editSelection(id, width, height, false);
            const initial = memory.buffer.byteLength;
            const samples = [], capacities = [], gaps = [], workerCapacities = [];
            let coldMs;
            // A timer measures scheduling gaps during the export, including the
            // gap up to the return when the page cannot run any timer at all.
            let last, gap;
            const tick = () => {
                const now = performance.now();
                gap = Math.max(gap, now - last);
                last = now;
            };
            let sha256, previewHash, bytes;
            for (let i = 0; i <= rounds; i++) {
                gap = 0;
                const timer = setInterval(tick, 8);
                const start = last = performance.now();
                const length = await host.exportSelection(id);
                const elapsed = performance.now() - start;
                tick();
                clearInterval(timer);
                if (!i) coldMs = elapsed;
                gaps.push(gap);
                const workers = Array.from(workerBytes.values());
                workerCapacities.push(workers);
                capacities.push(memory.buffer.byteLength + workers.reduce((sum, size) => sum + size, 0));
                if (i) samples.push(elapsed);
                const image = host.readExport();
                const digest = await hash(image);
                const view = await hash(preview.getContext("2d").getImageData(0, 0, preview.width, preview.height).data);
                if (image.length !== length || (i && (sha256 !== digest || previewHash !== view)))
                    throw Error("Inconsistent export or preview");
                if (!i) {
                    const decoded = await createImageBitmap(new Blob([image], { type: "image/" + codec }));
                    if (decoded.width !== cap || decoded.height !== Math.round(height * cap / width))
                        throw Error("Wrong dimensions");
                    decoded.close();
                    bytes = length;
                    sha256 = digest;
                    previewHash = view;
                }
            }
            const medianMs = samples.toSorted((a, b) => a - b)[Math.floor(rounds / 2)];
            return { replays, cachedRows, cores: navigator.hardwareConcurrency || 2, initial, capacities, workerCapacities, coldMs, gaps, bytes, sha256, previewHash, samples, medianMs };
        } finally {
            host.closeEdit(id);
            await host.close();
        }
    }, { ...params, blocked, edges, rounds: edges ? 2 : small || fourK ? 9 : stress ? 15 : 3 });
}

// Separate from the timed publication. Exercise repeated stream reads in
// the source adapter and compare against an independently encoded VP8L file.
async function checkOwnership() {
    const editor = await import("./editor-source.mjs");
    const logo = new Uint8Array(await (await fetch("/logo.png")).arrayBuffer());
    const same = (a, b) => a.length === b.length && a.every((v, i) => v === b[i]);
    const viewport = document.createElement("div");
    document.body.append(viewport);
    try {
        for (const codec of ["jpeg", "png", "webp"]) {
            const canvas = document.createElement("canvas");
            const preview = document.createElement("canvas");
            viewport.replaceChildren(canvas, preview);
            const view = { slice: () => logo.slice(), dispose() {} };
            await editor.initializeSource(codec, view, canvas, preview, viewport, 160, 90, 8, 8, 383, codec, 90, true);
            try {
                if (editor.resultLength(codec) || !same(await editor.getResult(codec), logo)) throw Error("Wrong original");
                canvas.width = 813;
                canvas.height = 559;
                const ctx = canvas.getContext("2d");
                ctx.fillStyle = "#eb4500";
                ctx.fillRect(0, 0, canvas.width, canvas.height);
                const [, , , size] = await editor.exportManaged(codec, false);
                const file = await editor.getResult(codec);
                if (size !== file.length || editor.resultLength(codec) !== size) throw Error("Wrong file length");
                const copy = new Uint8Array(size);
                editor.copyResult(codec, copy);
                if (!same(copy, file)) throw Error("Wrong segmented delivery");
                copy.fill(0);
                if (!same(await editor.getResult(codec), file)) throw Error("Mutable export alias");
                ctx.clearRect(0, 0, canvas.width, canvas.height);
                await editor.exportManaged(codec, false);
                if (same(await editor.getResult(codec), file)) throw Error("Stale export");
            } finally { editor.dispose(codec); }
        }
    } finally { viewport.remove(); }

    // One row on either side of the retained-band budget exercises the
    // switch back to the bounded prefix and the exact boundary itself.
    const { createProcessor } = await import("./_content/Dnet.NetWasm.ImageEditor/worker/dispatch.mjs");
    const processor = await createProcessor();
    try {
        for (const h of [1023, 1024, 1025]) {
            const w = 2048, step = 31, input = new Uint8Array(w * h * 4);
            for (let i = 0; i < input.length; i++) input[i] = (i >> 12) ^ (i >> 15);
            const frame = [w, h, w, h];
            const expected = processor.run("frame", [...frame, 2, 95], input.slice().buffer);
            let result;
            for (let pass = 0; pass <= 1; pass++) {
                const { start } = processor.run("prepare", [...frame, step, false, 2, 95, !!pass, true]);
                for (let first = start; first < h; first += step) {
                    const rows = Math.min(step, h - first);
                    processor.run("append", [first, rows], input.slice(first * w * 4, (first + rows) * w * 4).buffer);
                }
                result = processor.run("encode", []);
                if (result !== true) {
                    if (pass !== (h > 1024 ? 1 : 0)) throw Error("Unexpected VP8L resize");
                    break;
                }
            }
            if (!same(new Uint8Array(await new Blob(result).arrayBuffer()), expected)) throw Error("VP8L replay differs");
        }
    } finally { await processor.close(); }
    return 6;
}

// Use a single processor across formats and palettes to expose stale
// trees, bit tails and frame ownership errors. Thousands of matching VP8L
// residuals must cross both a band boundary and the 4096 repeat ceiling.
async function checkBands() {
    const { createProcessor } = await import("./_content/Dnet.NetWasm.ImageEditor/worker/dispatch.mjs");
    const processor = await createProcessor();
    let cases = 0;
    try {
        for (const [width, height] of [[1, 23], [257, 39], [513, 157], [1024, 583]]) {
            const pixels = new Uint8Array(width * height * 4);
            const context = {
                canvas: { width },
                getImageData(x, y, w, h) {
                    return { data: pixels.subarray(y * w * 4, (y + h) * w * 4) };
                }
            };
            for (const kind of ["noise", "zero", "opaque", "stripes", "noisyHead"]) {
                let seed = 121;
                for (let i = 0; i < pixels.length; i++) {
                    if (kind === "noise" || (kind === "noisyHead" && i < width * 4)) pixels[i] = (seed = Math.imul(seed, 1664525) + 1013904223 | 0) >>> 24;
                    else if (kind === "stripes") pixels[i] = (i >> 12) & 255;
                    else pixels[i] = kind === "opaque" && (i & 3) === 3 ? 255 : 0;
                }
                for (const codec of [2, 1, 0]) {
                    const frame = [width, height, width, height];
                    const expected = processor.run("frame", [...frame, codec, 86], pixels.slice().buffer);
                    const parts = processor.run("localBands", [...frame, codec === 1 ? 8 : 3, codec, 86], null, context);
                    const actual = new Uint8Array(await new Blob(Array.isArray(parts) ? parts : [parts]).arrayBuffer());
                    if (actual.length !== expected.length || actual.some((b, i) => b !== expected[i]))
                        throw Error("Encoding changed " + JSON.stringify({ width, height, kind, codec }));
                    cases++;
                }
            }
        }
        return cases;
    } finally { await processor.close(); }
}

for (const engine of [chromium, webkit]) {
    for (const codec of format === "all" ? formats : [format]) {
        const server = rss ? await engine.launchServer() : null;
        const browser = server ? await engine.connect(server.wsEndpoint()) : await engine.launch();
        try {
            for (const [width, height] of sizes) {
                const page = await browser.newPage();
                try {
                    const params = { browser: engine.name(), version: browser.version(), codec, width, height, cap: edges ? 1023 : small ? 1024 : 1920 };
                    const stop = server && observe(server.process().pid);
                    let row;
                    try { row = { ...params, ...await measure(page, params) }; }
                    finally {
                        const observation = stop?.();
                        if (row && observation) row.rss = observation;
                    }
                    if (edges && codec === "webp" && parallel && previous) {
                        row.bandChecks = await page.evaluate(checkBands);
                        assert.equal(row.bandChecks, 60);
                        if (!prefixWebP) row.ownershipChecks = await page.evaluate(checkOwnership);
                    }
                    if (blocked) assert(row.workerCapacities.every(workers => !workers.length));
                    if (edges && parallel && previous && (codec === "png" || codec === "webp"))
                        assert.equal(row.replays, codec === "webp" ? 3 : 0, "Unexpected encoder replay count");
                    if (parallel && codec === "webp" && (fourK || twelveMP)) {
                        // 3840 × 2160 reduces to 1080 rows, while the 4:3
                        // fixture produces 1440 rows at the same width cap.
                        const rows = Math.round(row.height * row.cap / row.width);
                        const reuse = !prefixWebP && row.cores >= 4 && row.cap * rows * 4 <= 8 * 1024 * 1024;
                        assert.equal(row.replays, reuse ? 0 : row.samples.length + 1, "Unexpected VP8L resize count");
                        if (!reuse) assert(row.cachedRows > 0 && row.cachedRows < row.replays * rows,
                            "Expected partial VP8L replay");
                    }
                    if (parallel) {
                        for (const workers of row.workerCapacities) {
                            assert(workers.length > 0 && workers.every(n => n > 0), "Worker unavailable or unmeasured");
                            const normal = prefixWebP
                                ? { jpeg: 2, png: legacyPng ? 2 : 3, webp: 3 }[codec]
                                : codec === "webp" ? 4 : 3;
                            const limit = row.width * row.height >= 12_000_000 ? 4 : normal;
                            assert.equal(workers.length, small || edges ? 1 : Math.min(limit, Math.max(1, row.cores - 1)));
                        }
                    }
                    if (previous) {
                        const ref = previous.find(r => Object.keys(params).every(k => r[k] === params[k]));
                        assert(ref, "Missing baseline");
                        assert.equal(row.sha256, ref.sha256, "Export changed");
                        assert.equal(row.previewHash, ref.previewHash, "Preview changed");
                    }
                    results.push(row);
                    console.log(params.browser, codec, width, row.medianMs.toFixed(1), row.capacities, row.sha256.slice(0,10));
                    await writeFile(report, JSON.stringify(results, null, 2) + "\n");
                } finally { await page.close(); }
            }
        } finally {
            await browser.close();
            await server?.close();
        }
    }
}
