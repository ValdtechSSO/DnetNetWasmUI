// node tools/e2e/image/lab/encoders.mjs [--png|--jpeg|--webp|--decode-jpeg|--decode-webp] <before/lab> <after/lab> [report.json]
// Exercise the published worker and its standard timers without loading the rest of the UI.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFile, writeFile } from "node:fs/promises";
import { extname, resolve } from "node:path";
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const args = process.argv.slice(2);
const id = args[0]?.startsWith("--") ? args.shift().slice(2) : "png";
const decode = id.startsWith("decode-");
const format = id.replace(/^decode-/, "");
assert(["jpeg", "webp", "png"].includes(format), "Choose a PNG, JPEG or WebP codec");
const [before, after, output] = args;
assert(before && after, "Supply the before and after DnetImageLab publications");
const builds = { before, after };
const hashes = {};
for (const [build, dir] of Object.entries(builds)) {
    hashes[build] = {};
    for (const file of ["dolomitas.jpg", "worker.mjs", "benchmark.mjs", "compare.mjs",
        "reference/photon_rs.js", "reference/photon_rs_bg.wasm", "browser/DnetImageLab.wasm"]) {
        const bytes = await readFile(resolve(dir, file));
        hashes[build][file] = createHash("sha256").update(bytes).digest("hex");
        if (build === "after" && !file.startsWith("browser/"))
            assert.equal(hashes.after[file], hashes.before[file], file + " differs between builds");
    }
}

async function run(browser, dir, verify) {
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
        return await page.evaluate(async ({ verify, id, decode, format }) => {
            const { verdict } = await import("./benchmark.mjs");
            const worker = new Worker("./worker.mjs", { type: "module" });
            async function sha(bytes) {
                const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
                return Array.from(hash, b => b.toString(16).padStart(2, "0")).join("");
            }
            async function exercise(name, width, height, pixels, runs, value = decode ? format : id === "jpeg" ? 95 : null) {
                const record = await new Promise((resolve, reject) => {
                    worker.onerror = event => reject(Error(event.message));
                    worker.onmessage = ({ data }) => {
                        if ("progress" in data) return;
                        if (data.error) reject(Error(data.error));
                        else resolve(data);
                    };
                    worker.postMessage({ id: decode ? "base64_to_image" : id, width, height, pixels, runs, value });
                });
                const { status, calls, checks, samples, results, failure } = record;
                if (status !== "exact" || checks.length !== runs || checks.some(c => c.exact !== calls))
                    throw Error(JSON.stringify({ name, width, height, status, failure, checks }));
                const [rust, net] = await Promise.all(results.map(r => sha(r.pixels)));
                if (rust !== net) throw Error("Different output hashes for " + name);
                const image = { name, width, height, id, value, input: await sha(pixels), [id]: rust, bytes: results[0].pixels.length };
                if (verify) return image;
                const score = metric => verdict({ ...record, id: decode ? "base64_to_image" : id, runs }, metric);
                return { ...image, runs, calls, checks, samples, kernel: score("kernel"), total: score("total") };
            }
            try {
                if (!verify) {
                    // Same browser JPEG decoding and RGBA readback as DnetImageLab's decode().
                    const bitmap = await createImageBitmap(await (await fetch("./dolomitas.jpg")).blob());
                    const { width, height } = bitmap;
                    const canvas = document.createElement("canvas");
                    canvas.width = width;
                    canvas.height = height;
                    const ctx = canvas.getContext("2d");
                    ctx.drawImage(bitmap, 0, 0);
                    bitmap.close();
                    const pixels = new Uint8Array(ctx.getImageData(0, 0, width, height).data.buffer);
                    return await exercise("dolomitas.jpg", width, height, pixels, 10);
                }

                // Separate parity checks for tails, zero runs, filter ties, transparency and stored blocks.
                const images = [];
                let seed = 0x6c72dba5;
                const next = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) >>> 24;
                for (const [width, height] of [[1, 1], [1, 17], [2, 9], [3, 5], [4, 8], [5, 1], [7, 17],
                    [8, 15], [9, 13], [15, 23], [16, 9], [17, 7], [54, 303], [64, 255], [257, 129], [317, 203], [1025, 5], [16384, 3]]) {
                    for (const mode of ["zeros", "stripes", "random"]) {
                        const pixels = new Uint8Array(width * height * 4);
                        for (let i = 0; i < pixels.length; i++) {
                            const x = (i >> 2) % width;
                            pixels[i] = mode === "random" ? next() : mode === "zeros" ? 0
                                : x % 37 < 5 ? next() : (i % 4) * 73 + Math.floor(i / (width * 4));
                        }
                        const values = decode ? [format] : id === "jpeg" ? [1, 20, 40, 60, 75, 85, 90, 95, 100] : [null];
                        for (const value of values) images.push(await exercise(mode, width, height, pixels, 1, value));
                    }
                }
                if (format === "webp") {
                    for (const width of [4096, 4097, 4098, 8195]) {
                        const pixels = new Uint8Array(width * 4);
                        for (let i = 3; i < pixels.length; i += 4) pixels[i] = 255;
                        images.push(await exercise("run", width, 1, pixels, 1));
                    }
                    // Rare residuals force long codes in all four channels at once.
                    const width = 257, height = 256, pixels = new Uint8Array(width * height * 4);
                    for (let i = 0; i < width * height; i++) {
                        const prior = 4 * (i - (i < width ? 1 : width));
                        const k = i + 1, v = 31 - Math.clz32(k & -k);
                        for (let c = 0; c < 4; c++) {
                            const origin = i === 0 ? (c === 3 ? 255 : 0) : pixels[prior + c];
                            pixels[4 * i + c] = origin + (c % 2 === 0 ? 2 * v : v);
                        }
                    }
                    images.push(await exercise("long codes", width, height, pixels, 1));
                }
                return images;
            } finally { worker.terminate(); }
        }, { verify, id, decode, format });
    } finally { await page.close(); }
}

function medianMs(sessions, index, metric) {
    const times = sessions.flatMap(s => s.samples[index].map(block => block[metric] / (s.calls * 1e6)));
    times.sort((a, b) => a - b);
    return (times[Math.floor((times.length - 1) / 2)] + times[Math.floor(times.length / 2)]) / 2;
}

const reports = [];
for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        const sessions = [], summary = {};
        for (const build of ["before", "after", "after", "before"]) {
            const row = await run(browser, builds[build], false);
            assert.deepEqual([row.width, row.height], [1672, 941]);
            if (sessions.length) {
                assert.equal(row.input, sessions[0].input);
                assert.equal(row[id], sessions[0][id]);
            }
            sessions.push({ build, ...row });
            console.log(engine.name(), build, row.bytes, "bytes", row.calls, "calls per round",
                "Rust / NetWasm ms", ...row.total.times.map(t => t.median.toFixed(2)));
        }
        for (const build of Object.keys(builds)) {
            const rows = sessions.filter(r => r.build === build);
            summary[build] = ["rust", "netwasm"].map((engine, i) => ({
                engine, kernelMs: medianMs(rows, i, "kernel"), totalMs: medianMs(rows, i, "total")
            }));
        }
        const parity = await run(browser, before, true);
        assert.deepEqual(await run(browser, after, true), parity);
        if (reports.length) assert.deepEqual(reports[0].parity, parity);
        console.log(engine.name(), parity.length, "extra exact " + id + " cases", JSON.stringify(summary));
        reports.push({ browser: engine.name(), version: browser.version(), summary, sessions, parity });
    } finally { await browser.close(); }
}
await writeFile(output ?? resolve(after, id + ".json"), JSON.stringify({ hashes, reports }, null, 2) + "\n");
