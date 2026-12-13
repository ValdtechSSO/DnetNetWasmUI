// node tools/e2e/image-extensions/measure-icc.mjs <before/lab> <after/lab>
// Use dedicated workers on one foreground page. Only the call to scene 7
// (including its allocations) is timed. Pixels and hashes stay outside it.
import assert from "node:assert/strict";
import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { width, height, ramp } from "../image/lab/precision-ramp.mjs";

const [, , before, after] = process.argv;
assert(before && after, "Supply the before and after DnetImageLab directories");
const sample = ramp();
const builds = { before, after };
const warmups = 2, rounds = 10;
const reports = [];

// Run this module in each build's own URL space, as in precision-worker.mjs.
const workerModule = `
let host, memory;
for (const name of ["instantiate", "instantiateStreaming"]) {
    const original = WebAssembly[name];
    WebAssembly[name] = async (...args) => {
        const result = await original(...args);
        memory = (result.instance ?? result).exports.memory ?? memory;
        return result;
    };
}
function digest(bytes) {
    let hash = 2166136261;
    for (const byte of bytes) hash = Math.imul(hash ^ byte, 16777619);
    return (hash >>> 0).toString(16).padStart(8, "0");
}
self.onmessage = async ({ data }) => {
    try {
        if (data === "prepare") {
            host = await (await import("./precision/browser/ImagePrecision.mjs")).open();
            host.prepare(new Uint8Array(await (await fetch("/ramp.png")).arrayBuffer()));
            const initialBytes = memory.buffer.byteLength;
            postMessage({ initialBytes, width: host.width(), height: host.height(), input: digest(host.pixels()) });
        } else if (data === "run") {
            const start = performance.now();
            host.run(7);
            postMessage(performance.now() - start);
        } else {
            const finalBytes = memory.buffer.byteLength;
            const pixels = host.pixels();
            const sha256 = await crypto.subtle.digest("SHA-256", pixels);
            postMessage({ finalBytes, digest: digest(pixels), sha256: Array.from(new Uint8Array(sha256),
                n => n.toString(16).padStart(2, "0")).join("") });
            await host.close();
        }
    } catch (error) {
        postMessage({ error: String(error) });
    }
};`;

for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        const page = await browser.newPage();
        await page.route("http://localhost/**", async route => {
            const path = new URL(route.request().url()).pathname;
            if (path === "/") return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
            if (path === "/ramp.png") return route.fulfill({ contentType: "image/png", body: sample.buffer });
            if (/^\/(before|after)\/worker\.mjs$/.test(path))
                return route.fulfill({ contentType: "text/javascript", body: workerModule });
            const match = /^\/(before|after)\/precision\/browser\/([\w.-]+\.(mjs|wasm|json|type-symbols))$/.exec(path);
            if (!match) return route.abort();
            const body = await readFile(resolve(builds[match[1]], "precision/browser", match[2]));
            const contentType = { mjs: "text/javascript", wasm: "application/wasm", json: "application/json" }[match[3]];
            return route.fulfill({ body, contentType: contentType ?? "application/octet-stream" });
        });
        await page.goto("http://localhost/");
        const rows = await page.evaluate(async ({ warmups, rounds }) => {
            const workers = ["before", "after"].map(name => new Worker("./" + name + "/worker.mjs", { type: "module" }));
            function call(i, command) {
                return new Promise((resolve, reject) => {
                    workers[i].onmessage = ({ data }) => data.error ? reject(Error(data.error)) : resolve(data);
                    workers[i].onerror = event => reject(Error(event.message));
                    workers[i].postMessage(command);
                });
            }
            const rows = [];
            for (const i of [0, 1]) rows.push({ ...await call(i, "prepare"), ms: [] });
            for (let r = 0; r < warmups + rounds; r++) {
                for (const i of r % 2 ? [1, 0] : [0, 1]) {
                    const ms = await call(i, "run");
                    if (r >= warmups) rows[i].ms.push(ms);
                }
            }
            for (const i of [0, 1]) Object.assign(rows[i], await call(i, "finish"));
            return rows;
        }, { warmups, rounds });
        for (const [i, row] of rows.entries()) {
            assert.equal(row.width, width);
            assert.equal(row.height, height);
            assert.equal(row.input, sample.digest);
            assert.equal(row.digest, "319fd294", "Expected DnetImageLab's RGBA16LE CMYK reference");
            if (reports.length) assert.equal(row.sha256, reports[0].sha256);
            assert(row.ms.length === rounds && row.ms.every(ms => Number.isFinite(ms) && ms > 0));
            const sorted = [...row.ms].sort((a, b) => a - b);
            const medianMs = (sorted[rounds / 2 - 1] + sorted[rounds / 2]) / 2;
            const report = { browser: engine.name(), version: browser.version(), build: i ? "after" : "before",
                operation: "cmyk", id: 7, warmups, rounds, medianMs, ...row };
            reports.push(report);
            console.log(JSON.stringify(report));
        }
    } finally { await browser.close(); }
}
await writeFile(resolve(after, "icc-1080p.json"), JSON.stringify(reports, null, 2) + "\n");
