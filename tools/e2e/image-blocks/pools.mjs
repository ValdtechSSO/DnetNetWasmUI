// Compare automatic RGBA8 scheduling in two publications against a serial digest.
import assert from "node:assert/strict";
import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { workerHook, trackMemory } from "./memory.mjs";

const root = resolve(process.argv[2]);
const references = JSON.parse(await readFile(resolve(root, "final/auto.json"), "utf8"));
const results = [];

async function compare(ref) {
    const hash = async bytes => Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", bytes)),
        x => x.toString(16).padStart(2, "0")).join("");
    const bitmap = await createImageBitmap(await (await fetch("./final/lab/dolomitas.jpg")).blob());
    const canvas = document.createElement("canvas");
    const w = canvas.width = ref.w, h = canvas.height = ref.h;
    const ctx = canvas.getContext("2d");
    ctx.drawImage(bitmap, 0, 0, w, h);
    bitmap.close();
    const source = new Uint8Array(ctx.getImageData(0, 0, w, h).data.buffer);
    if (await hash(source) !== ref.input) throw Error("Input mismatch");
    const libs = await Promise.all(["before", "final"].map(v => import("./" + v + "/parallel/parallel.mjs")));
    const rows = [];
    for (const test of ref.rows) {
        const pools = [], cold = [], count = [], mib = [], jobs = [], sentMiB = [], spareMiB = [];
        const samples = [[], []], preview = [[], []];
        const firstRow = Math.floor(h / 2), rowCount = 128;
        let roi;
        try {
            for (let r = -1; r < 10; r++) {
                for (const side of r % 2 ? [1, 0] : [0, 1]) {
                    const first = workers.length;
                    const start = performance.now();
                    if (r === -1) pools[side] = await libs[side].openImagePool({ workers: "auto" });
                    const out = await pools[side].run8(test.steps, source, w, h);
                    const elapsed = performance.now() - start;
                    if (r === -1) {
                        cold[side] = elapsed;
                        count[side] = pools[side].lastWorkerCount;
                        const active = workers.slice(first);
                        jobs[side] = active.reduce((sum, worker) => sum + worker.jobs, 0);
                        sentMiB[side] = active.reduce((sum, worker) => sum + worker.bytesSent, 0) / 1048576;
                        spareMiB[side] = active.reduce((sum, worker) => sum + worker.lastTransfer, 0) / 1048576;
                        mib[side] = active.reduce((sum, worker) => sum + worker.capacity, 0) / 1048576;
                    } else samples[side].push(elapsed);
                    if (await hash(out) !== test.hash) throw Error("Output mismatch in " + test.label);
                    if (test.label === "chain" && !roi)
                        roi = await hash(out.subarray(firstRow * w * 4, (firstRow + rowCount) * w * 4));
                }
            }
            if (roi) {
                for (let r = -1; r < 10; r++) {
                    for (const side of r % 2 ? [1, 0] : [0, 1]) {
                        const start = performance.now();
                        const out = await pools[side].run8(test.steps, source, w, h, { firstRow, rowCount });
                        const elapsed = performance.now() - start;
                        if (r >= 0) preview[side].push(elapsed);
                        if (await hash(out) !== roi) throw Error("Preview mismatch");
                    }
                }
            }
            if (await hash(source) !== ref.input) throw Error("Input modified");
            rows.push({ label: test.label, steps: test.steps, hash: test.hash, roi, cold, count,
                mib, jobs, sentMiB, spareMiB, samples, preview });
        } finally { for (const pool of pools) pool?.close(); }
    }
    return rows;
}

for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        const ref = references.find(r => r.engine === engine.name());
        assert(ref && ref.version === browser.version() && ref.workerCount === "auto" && !ref.shared);
        const page = await browser.newPage();
        await page.route("http://localhost/**", async route => {
            const path = new URL(route.request().url()).pathname;
            if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
            const match = /^\/(before|final)\/(lab|parallel)\/(?:browser\/)?[\w.-]+\.(mjs|wasm|json|jpg)$/.exec(path);
            if (!match) return route.abort();
            let body = await readFile(resolve(root, path.slice(1)));
            if (path.endsWith("/worker.mjs")) body = workerHook + body.toString();
            const contentType = { mjs: "text/javascript", wasm: "application/wasm", json: "application/json", jpg: "image/jpeg" }[match[3]];
            return route.fulfill({ contentType, body });
        });
        await trackMemory(page);
        await page.goto("http://localhost/");
        const rows = await page.evaluate(compare, ref);
        for (const row of rows) {
            assert(row.mib.every(n => n > 0) && row.sentMiB.every(n => n > 0));
            assert(row.samples.every(series => series.length === 10));
        }
        results.push({ engine: engine.name(), version: browser.version(), rows });
        await writeFile(resolve(root, "pools.json"), JSON.stringify(results, null, 2));
        console.log(engine.name(), rows.length);
    } finally { await browser.close(); }
}
