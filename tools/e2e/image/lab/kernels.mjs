// node tools/e2e/image/lab/kernels.mjs before/lab after/lab report.json [--4k] [--stable]
// Compare two managed builds on identical decoded pixels, separate from the Rust comparison.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFile, writeFile } from "node:fs/promises";
import { extname, resolve } from "node:path";
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const [before, after, output] = process.argv.slice(2);
const fourK = process.argv.includes("--4k");
const stable = process.argv.includes("--stable");
assert(!stable || fourK, "Use --stable with --4k to track linear memory");
const rounds = Number(process.env.ROUNDS ?? (fourK ? 3 : 7));
const ids = (process.env.ONLY ?? "hsluv,lighten_hsluv,saturate_hsluv,lch,selective_saturate,selective_color_convert,oil,gaussian_blur,sharpen,compress").split(",");
const results = [];
assert(before && after && output && Number.isInteger(rounds) && rounds > 0);
const hashes = [], adapters = [];
for (const dir of [before, after]) {
    const bytes = await readFile(resolve(dir, "browser/DnetImageLab.wasm"));
    const scripts = {};
    for (const name of ["measure.mjs", "canvas.mjs", "operations.mjs", "dolomitas.jpg"])
        scripts[name] = createHash("sha256").update(await readFile(resolve(dir, name))).digest("hex");
    adapters.push(scripts);
    hashes.push(createHash("sha256").update(bytes).digest("hex"));
}

for (const name of ["operations.mjs", "dolomitas.jpg"]) assert.equal(adapters[0][name], adapters[1][name]);

async function setup(browser, dir) {
    const page = await browser.newPage();
    try {
        await page.route("http://localhost/**", async route => {
            const path = new URL(route.request().url()).pathname;
            if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
            if (!/^\/(?:browser\/|reference\/)?[\w.-]+\.(?:mjs|js|wasm|json|jpg)$/.test(path)) return route.abort();
            const contentType = { ".wasm": "application/wasm", ".json": "application/json", ".jpg": "image/jpeg" }[extname(path)];
            return route.fulfill({ contentType: contentType ?? "text/javascript", body: await readFile(resolve(dir, path.slice(1))) });
        });
        await page.goto("http://localhost/");
        await page.evaluate(async fourK => {
            const { open } = await import("./browser/DnetImageLab.mjs");
            const { canvasImports } = await import("./canvas.mjs");
            const { measureImage, measureHelper } = await import("./measure.mjs");
            const { operations } = await import("./operations.mjs");
            const memories = new Set();
            const restore = [];
            if (fourK) {
                for (const key of ["instantiate", "instantiateStreaming"]) {
                    const original = WebAssembly[key];
                    WebAssembly[key] = async (...args) => {
                        const result = await original(...args);
                        const memory = (result.instance ?? result).exports.memory;
                        if (memory) memories.add(memory);
                        return result;
                    };
                    restore.push(() => { WebAssembly[key] = original; });
                }
            }
            let host;
            try {
                host = await open({ modules: { canvas: canvasImports } });
            } finally { for (const undo of restore) undo(); }
            if (fourK && memories.size !== 1) throw Error("Cannot identify a unique managed memory");
            const [memory] = memories;
            const bitmap = await createImageBitmap(await (await fetch("./dolomitas.jpg")).blob());
            const { width, height } = fourK ? { width: 3840, height: 2160 } : bitmap;
            const canvas = document.createElement("canvas");
            canvas.width = width;
            canvas.height = height;
            const ctx = canvas.getContext("2d");
            ctx.drawImage(bitmap, 0, 0, width, height);
            bitmap.close();
            const pixels = new Uint8Array(ctx.getImageData(0, 0, width, height).data.buffer);
            async function sha(bytes) {
                const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
                return Array.from(hash, b => b.toString(16).padStart(2, "0")).join("");
            }
            const input = await sha(pixels);
            window.run = async id => {
                // compress is an additional managed JPEG round trip outside the 148.
                const op = id === "compress" ? { args: () => [90] } : operations.find(o => o.id === id);
                if (!op) throw Error("Unknown function " + id);
                const value = op.param?.[2];
                const args = op.args ? op.args(value, width, height) : op.param ? [value] : [];
                const initial = memory?.buffer.byteLength;
                const result = id === "putImageData"
                    ? measureHelper(host, false, [id], { w: width, h: height, bytes: pixels })
                    : measureImage(null, host, id, args, pixels, width, height);
                return { ms: result.roundTripMs, kernel: result.kernelMs, hash: await sha(result.pixels), input, initial,
                    capacity: memory?.buffer.byteLength };
            };
        }, fourK);
        return page;
    } catch (e) {
        await page.close();
        throw e;
    }
}

function median(samples) {
    const sorted = samples.slice().sort((a, b) => a - b);
    return (sorted[Math.floor((rounds - 1) / 2)] + sorted[Math.floor(rounds / 2)]) / 2;
}

for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        let pages;
        for (const id of ids) {
            // In memory mode isolate each operation from earlier high-water marks.
            if (!pages || fourK) pages = [await setup(browser, before), await setup(browser, after)];
            const samples = [[], []], kernels = [[], []], capacities = [[], []];
            let hash, input;
            for (let r = -1; r < rounds; ++r) {
                for (const side of r % 2 ? [1, 0] : [0, 1]) {
                    const value = await pages[side].evaluate(name => window.run(name), id);
                    input ??= value.input;
                    assert.equal(value.input, input, id + " input");
                    if (fourK) {
                        if (r === -1) capacities[side].push(value.initial);
                        capacities[side].push(value.capacity);
                    }
                    hash ??= value.hash;
                    assert.equal(value.hash, hash, id);
                    if (r >= 0) { samples[side].push(value.ms); kernels[side].push(value.kernel); }
                }
            }
            if (stable) {
                const [, warm, ...measured] = capacities[1];
                assert(warm > 0 && measured.every(value => value === warm),
                    engine.name() + " " + id + " memory grew after warm-up: " + capacities[1]);
            }
            const [oldMs, newMs] = samples.map(median);
            results.push({ engine: engine.name(), version: browser.version(), id, samples, kernels, oldMs, newMs, input, hash, capacities });
            console.log(engine.name(), id, oldMs.toFixed(2), newMs.toFixed(2), ...kernels.map(a => median(a).toFixed(2)),
                ...(fourK ? capacities.map(a => (Math.max(...a) / 1048576).toFixed(2)) : []));
            if (fourK) for (const page of pages) await page.close();
        }
    } finally { await browser.close(); }
}
await writeFile(output, JSON.stringify({ hashes, adapters, fourK, rounds, results }, null, 2));
