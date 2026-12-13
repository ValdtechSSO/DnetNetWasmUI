// node rgba8.mjs published-lab published-parallel output.json [--4k]
import assert from "node:assert/strict";
import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { workerHook, trackMemory } from "./memory.mjs";

const [lab, parallel, output] = process.argv.slice(2);
const rounds = Number(process.env.ROUNDS ?? 5);
const fourK = process.argv.includes("--4k");
assert(lab && parallel && output && Number.isInteger(rounds) && rounds > 0);
const workerCount = process.env.WORKERS === "auto" ? "auto" : Number(process.env.WORKERS ?? 2);
const shared = process.argv.includes("--shared");
const results = [];

async function check({ rounds, fourK, workerCount, shared }) {
    function require(ok, message) { if (!ok) throw Error(message); }
    async function rejects(action) {
        try { await action(); } catch { return; }
        throw Error("Expected rejection");
    }
    const hash = async buffer => Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", buffer)),
        b => b.toString(16).padStart(2, "0")).join("");
    const { open } = await import("./lab/browser/DnetImageLab.mjs");
    const { canvasImports, loadPixels, readPixels } = await import("./lab/canvas.mjs");
    const { openImagePool } = await import("./parallel/parallel.mjs");
    const host = await open({ modules: { canvas: canvasImports } });
    function serial(steps, bytes, w, h) {
        loadPixels(host, bytes, w, h);
        for (const [name, ...args] of steps) host[name](...args);
        return readPixels(host);
    }
    const oil = ["oil", 2, 55], blur = ["gaussian_blur", 3], hue = ["hsluv", "shift_hue", .25];
    const lch = ["lch", "lighten", .25], selective = ["selective_saturate", 124, 124, 124, .25];
    const chain = [blur, oil, lch, selective];
    const pool = await openImagePool({ workers: 3 });
    let cases = 0;
    try {
        for (const [w, h] of [[1, 1], [1, 7], [2, 2], [4, 17], [9, 23], [69, 103], [89, 205]]) {
            const bytes = new Uint8Array(w * h * 4 + 3).subarray(3);
            for (let i = 0; i < bytes.length; i++) bytes[i] = (i * 13 + (i >> 7) * 67) & 255;
            const source = await hash(bytes);
            const plans = [[hue, lch], [["gaussian_blur", 4096]], [blur], [selective,
                ["selective_lighten", 21, 38, 51, .1], ["selective_hue_rotate", 125, 125, 125, 30],
                ["selective_desaturate", 23, 71, 33, .3], ["selective_color_convert", 13, 17, 7, 231, 15, 2, .5],
                ["selective_greyscale", 154, 23, 56]]];
            const map = [["alter_red_channel", -17], ["invert"], ["alter_channels", 17, -45, 114],
                ["alter_green_channel", 9], ["solarize"], ["alter_blue_channel", -32]];
            plans.push(map, [["tint", 140, 20, 32], ["adjust_contrast", -20], ...map],
                [...map, ["sepia"], ["adjust_contrast", 64], ["invert"], blur, ...map]);
            for (const id of ["grayscale", "grayscale_human_corrected", "desaturate",
                "decompose_min", "decompose_max", "r_grayscale", "g_grayscale", "b_grayscale"])
                plans.push([[id]]);
            const presets = ["neue", "lix", "ryo", "lofi", "pastel_pink", "golden", "cali", "dramatic",
                "obsidian", "firenze", "duotone_lilac", "duotone_ochre", "duotone_horizon", "duotone_violette"];
            for (const id of presets) plans.push([[id]]);
            plans.push([["filter", "firenze"], blur], [["filter", "map"]], [["duotone_tint", 245, 23, 12]],
                [["monochrome_tint", 32, 87, 112]], [["duotone", 0, 27, 128, 12, 255, 17]],
                [["monochrome", 48, 128, 0]], [["gamma_correction", 1.5, 1.0, .6], ["mix_with_colour", 12, 35, 40, .1]],
                [["adjust_brightness", -50], ["inc_brightness", 40], ["dec_brightness", 17]],
                [["hsl", "lighten", .1], ["hsv", "shift_hue", .5]],
                [["ryo"], ["golden"], ["cali"], ["pastel_pink"], ["neue"], ["lix"]]);
            for (const space of ["hsl", "hsv", "hsluv", "lch"])
                plans.push(["hue_rotate", "saturate", "desaturate", "darken", "lighten"].map(mode => [mode + "_" + space, .2]));
            if (w >= 2 && h >= 2) plans.push([oil], [oil, oil], chain, [["oil", 5, 120], blur, hue, oil]);
            for (const steps of plans) {
                const expected = serial(steps, bytes, w, h);
                const full = await pool.run8(steps, bytes, w, h);
                for (const [firstRow, rowCount] of [[0, 1], [h - 1, 1], [Math.floor(h / 2), 1], [0, Math.ceil(h / 2)]]) {
                    const actual = await pool.run8(steps, bytes, w, h, { firstRow, rowCount });
                    require(actual.buffer.byteLength === rowCount * w * 4 &&
                        await hash(actual) === await hash(expected.subarray(firstRow * w * 4, (firstRow + rowCount) * w * 4)),
                        "Bad region " + JSON.stringify({ steps, w, h, firstRow, rowCount }));
                    actual.fill(0);
                    cases++;
                }
                for (const [firstColumn, firstRow, columnCount, rowCount] of [
                    [0, 0, 1, 1], [w - 1, h - 1, 1, 1],
                    [w >> 2, h >> 2, Math.ceil(w / 2), Math.ceil(h / 2)], [w >> 1, 0, 1, h]
                ]) {
                    const actual = await pool.run8(steps, bytes, w, h, { firstColumn, firstRow, columnCount, rowCount });
                    const region = new Uint8Array(columnCount * rowCount * 4);
                    for (let y = 0; y < rowCount; y++) {
                        const from = ((firstRow + y) * w + firstColumn) * 4;
                        region.set(expected.subarray(from, from + columnCount * 4), y * columnCount * 4);
                    }
                    require(actual.buffer.byteLength === region.length && await hash(actual) === await hash(region),
                        "Bad rectangle " + JSON.stringify({ steps, w, h, firstColumn, firstRow, columnCount, rowCount }));
                    cases++;
                }
                require(await hash(full) === await hash(expected) && await hash(bytes) === source, "Bad frame or ownership");
                cases++;
            }
        }
        const data = new Uint8Array(64);
        for (const cmd of [[], [["gamma_correction", 1, NaN, 1]], [["filter", 0]], [["inc_brightness", -1]], [["invert", 1]], [["alter_channels", 256, 1, 1]], [["tint", -1, 0, 0]], [["bad"]], [["oil", 0, 1]], [["gaussian_blur", .2]], [["lch", "invalid", 0]],
            [["selective_lighten", 1, 2, 256, 1]], [["hsluv", "saturate", NaN]]])
            await rejects(() => pool.run8(cmd, data, 4, 4));
        await rejects(() => pool.run8([blur], data, 4, 4, { firstRow: 3, rowCount: 2 }));
        await rejects(() => pool.run8([blur], data, 4, 2));
        await rejects(() => pool.run8([blur], data, 4, 4, { firstColumn: -1 }));
        await rejects(() => pool.run8([blur], data, 4, 4, { columnCount: 5 }));
        await rejects(() => pool.run8([blur], data, 4, 4, { shared: true }));
        const controller = new AbortController();
        const stopped = pool.run8([blur], data, 4, 4, { signal: controller.signal });
        controller.abort();
        const replacement = pool.run8([blur], data, 4, 4);
        await stopped.then(() => { throw Error("Cancelled request completed"); },
            error => require(error.name === "AbortError", "Wrong cancellation error"));
        require((await replacement).length === 64, "Pool did not recover");
        await rejects(() => pool.run8([blur], data, 4, 4, { signal: controller.signal }));
        const active = pool.run8([blur], data, 4, 4);
        await rejects(() => pool.run8([blur], data, 4, 4));
        await active;
        const stale = pool.run8([blur], data, 4, 4);
        const newer = pool.run8([["invert"]], data, 4, 4, { latest: true });
        await stale.then(() => { throw Error("Obsolete preview completed"); },
            error => require(error.name === "AbortError", "Wrong preview cancellation"));
        require(await hash(await newer) === await hash(serial([["invert"]], data, 4, 4)), "Wrong latest frame");
        const pending = pool.run8([blur], data, 4, 4);
        pool.close();
        await rejects(() => pending);
        await rejects(() => pool.run8([blur], data, 4, 4));
    } finally { pool.close(); }
    // Replace a request before the first worker has acknowledged its imports.
    // The failed startup must not cancel the next job or detach caller data.
    const cold = await openImagePool();
    try {
        const input = Uint8Array.from({ length: 4 * 19 * 20 }, (_, i) => i * 31);
        const expected = await hash(serial([["invert"]], input.slice(), 19, 20));
        const obsolete = cold.run8([blur], input, 19, 20);
        const current = cold.run8([["invert"]], input, 19, 20, { latest: true });
        await obsolete.then(() => { throw Error("Cancelled startup completed"); },
            error => require(error.name === "AbortError", "Wrong startup cancellation"));
        require(input.length === 4 * 19 * 20 && await hash(await current) === expected, "Wrong cold replacement");
    } finally { cold.close(); }
    await rejects(() => openImagePool({ prewarm: 9 }));
    await rejects(() => openImagePool({ idleMs: -1 }));
    const warm = await openImagePool({ prewarm: 2, idleMs: 200 });
    try {
        const target = Math.min(2, Math.max(1, (navigator.hardwareConcurrency || 2) - 1));
        const waitFor = async expected => {
            const start = performance.now();
            while (warm.workerCount !== expected && performance.now() - start < 5000)
                await new Promise(resolve => setTimeout(resolve, 10));
            require(warm.workerCount === expected, "Wrong idle pool size");
        };
        await waitFor(target);
        const tile = new Uint8Array(4 * 19 * 20);
        const first = await warm.run8([["invert"]], tile, 19, 20);
        await waitFor(1);
        require(await hash(first) === await hash(await warm.run8([["invert"]], tile, 19, 20)), "Trim invalidated output");
    } finally { warm.close(); }
    const bitmap = await createImageBitmap(await (await fetch("./lab/dolomitas.jpg")).blob());
    const canvas = document.createElement("canvas");
    const w = canvas.width = fourK ? 3840 : bitmap.width;
    const h = canvas.height = fourK ? 2160 : bitmap.height;
    const ctx = canvas.getContext("2d");
    ctx.drawImage(bitmap, 0, 0, w, h);
    bitmap.close();
    const bytes = new Uint8Array(ctx.getImageData(0, 0, w, h).data.buffer);
    const input = await hash(bytes);
    if (shared && (!globalThis.crossOriginIsolated || typeof SharedArrayBuffer !== "function")) return { cases, unsupported: true };
    const source = shared ? new Uint8Array(new SharedArrayBuffer(bytes.length)) : bytes;
    if (shared) source.set(bytes);
    const digestOf = data => hash(shared ? data.slice() : data);
    const rows = [];
    const pointwise = [["alter_channels", 23, -8, 41], ["invert"], ["adjust_contrast", -20],
        ["solarize"], ["tint", 15, 70, 2], ["alter_green_channel", -74]];
    for (const steps of [[blur], [oil], [hue], [lch], [selective], chain, pointwise]) {
        const first = workers.length;
        const start = performance.now();
        const filters = await openImagePool({ workers: workerCount });
        const setup = performance.now() - start;
        const row = { steps, setup, label: steps === pointwise ? "pointwise" : steps === chain ? "chain" : steps[0][0], samples: [[], []], workers: [], page: [] };
        try {
            for (let r = -1; r < rounds; r++) {
                for (const side of r % 2 ? [1, 0] : [0, 1]) {
                    const now = performance.now();
                    const out = side ? await filters.run8(steps, source, w, h, { shared }) : serial(steps, bytes, w, h);
                    const ms = performance.now() - now;
                    if (side && r === -1) {
                        row.firstMs = ms;
                        row.count = filters.lastWorkerCount;
                        require(!shared || out.buffer instanceof SharedArrayBuffer, "Missing shared result");
                    }
                    if (side) row.workers.push(workers.slice(first).map(worker => worker.capacity));
                    else row.page.push(capacity());
                    if (r >= 0) row.samples[side].push(ms);
                    const digest = await digestOf(out);
                    row.hash ??= digest;
                    require(row.hash === digest, "Parallel result differs from the serial chain");
                }
            }
            if (steps === chain) {
                const firstRow = Math.floor(h / 2), rowCount = 128;
                const full = serial(steps, bytes, w, h);
                const reference = full.subarray(firstRow * w * 4, (firstRow + rowCount) * w * 4);
                row.preview = [];
                for (let r = -1; r < rounds; r++) {
                    const start = performance.now();
                    const slice = await filters.run8(steps, source, w, h, { firstRow, rowCount, shared });
                    if (r >= 0) row.preview.push(performance.now() - start);
                    require(await digestOf(slice) === await hash(reference), "Preview differs");
                }
                row.previewCount = filters.lastWorkerCount;
                const rect = { firstColumn: 71, firstRow: 83, columnCount: 385, rowCount: 227, shared };
                const part = await filters.run8(steps, source, w, h, rect);
                for (let y = 0; y < rect.rowCount; y++) {
                    const start = ((rect.firstRow + y) * w + rect.firstColumn) * 4;
                    const length = rect.columnCount * 4;
                    require(await digestOf(part.subarray(y * length, (y + 1) * length)) ===
                        await hash(full.subarray(start, start + length)), "Invalid preview rectangle");
                }
            }
            rows.push(row);
        } finally { filters.close(); }
    }
    let splitChecks = 0, compactChecks = 0, compactTransfer;
    if (fourK && workerCount === "auto") {
        // An odd crop has unequal tile heights, clipped halos and a source
        // stride larger than the requested output. Exercise both transport
        // modes, including the first tile that reuses its own input bytes.
        const pool = await openImagePool();
        try {
            const steps = [blur, oil, ["invert"]];
            const expected = serial(steps, bytes, w, h);
            for (const [firstColumn, firstRow, columnCount, rowCount] of
                [[0, 0, w - 5, h - 7], [7, 9, w - 7, h - 9], [13, 17, w - 39, h - 37]]) {
                const crop = new Uint8Array(columnCount * rowCount * 4);
                for (let y = 0; y < rowCount; y++) {
                    const from = ((y + firstRow) * w + firstColumn) * 4;
                    crop.set(expected.subarray(from, from + columnCount * 4), y * columnCount * 4);
                }
                const actual = await pool.run8(steps, source, w, h, {
                    firstColumn, firstRow, columnCount, rowCount, shared
                });
                require(await digestOf(actual) === await hash(crop), "Incorrect large split rectangle");
                splitChecks++;
                if (!shared) {
                    const active = workers.slice(-pool.lastWorkerCount);
                    const bytes = () => active.reduce((sum, worker) => sum + worker.lastTransfer, 0);
                    const normal = bytes();
                    const jobs = active.map(worker => worker.jobs);
                    const smaller = await pool.run8(steps, source, w, h, {
                        firstColumn, firstRow, columnCount, rowCount, compact: true
                    });
                    require(await hash(smaller) === await hash(crop), "Incorrect compact rectangle");
                    require(await hash(actual) === await hash(crop), "Recycled prior result");
                    if (active.length > 1) {
                        require(bytes() < normal && active.every((worker, i) => worker.jobs - jobs[i] === 2),
                            "Compact mode did not reuse smaller input buffers");
                    }
                    compactChecks++;
                }
            }
        } finally { pool.close(); }
    }
    if (fourK && workerCount === "auto" && !shared) {
        const first = workers.length;
        const pool = await openImagePool();
        try {
            const row = rows.find(v => v.label === "chain");
            const result = await pool.run8(chain, source, w, h, { compact: true });
            require(await hash(result) === row.hash, "Compact frame changed");
            compactTransfer = workers.slice(first).reduce((sum, worker) => sum + worker.lastTransfer, 0);
        } finally { pool.close(); }
    }
    require(input === await digestOf(source), "Input changed");
    await host.close();
    return { cases, splitChecks, compactChecks, compactTransfer, input, w, h, rows, cores: navigator.hardwareConcurrency, workerCount, shared };
}

for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        const page = await browser.newPage();
        const headers = shared ? { "Cross-Origin-Opener-Policy": "same-origin", "Cross-Origin-Embedder-Policy": "require-corp" } : {};
        await page.route("http://localhost/**", async route => {
            const path = new URL(route.request().url()).pathname;
            if (path === "/") return route.fulfill({ headers, contentType: "text/html", body: "<!doctype html>" });
            const match = /^\/(lab|parallel)\/((?:browser\/)?[\w.-]+\.(mjs|wasm|json|jpg))$/.exec(path);
            if (!match) return route.abort();
            let body = await readFile(resolve(match[1] === "lab" ? lab : parallel, match[2]));
            if (path.endsWith("/worker.mjs")) body = workerHook + body.toString();
            const contentType = { mjs: "text/javascript", wasm: "application/wasm", json: "application/json", jpg: "image/jpeg" }[match[3]];
            return route.fulfill({ headers, body, contentType });
        });
        await trackMemory(page);
        await page.goto("http://localhost/");
        const result = await page.evaluate(check, { rounds, fourK, workerCount, shared });
        if (result.unsupported) console.log(engine.name(), "Shared memory unavailable");
        for (const row of result.rows ?? []) {
            assert(workerCount === "auto" ? [1, 2, 4, 8].includes(row.count) : row.count === workerCount);
            assert(row.workers.every(pair => pair.length === row.count && pair.every(n => n > 0)));
            for (const pair of row.workers) assert.deepEqual(pair, row.workers[0], "Worker capacity grew");
            row.medians = row.samples.map(samples => {
                const values = [...samples].sort((a, b) => a - b);
                return (values[(rounds - 1) >> 1] + values[rounds >> 1]) / 2;
            });
            console.log(engine.name(), row.label, ...row.medians.map(n => n.toFixed(2)));
        }
        results.push({ engine: engine.name(), version: browser.version(), rounds, ...result });
        await writeFile(output, JSON.stringify(results, null, 2));
    } finally { await browser.close(); }
}
