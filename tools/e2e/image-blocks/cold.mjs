// node tools/e2e/image-blocks/cold.mjs before/parallel after/parallel report.json
// Fresh contexts on a loopback origin. No Playwright interception or HTTP cache.
import { createServer } from "node:http";
import { once } from "node:events";
import { readFile, writeFile } from "node:fs/promises";
import { join, extname } from "node:path";
import { createHash } from "node:crypto";
import assert from "node:assert/strict";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const [before, after, output] = process.argv.slice(2);
assert(before && after && output);
const rounds = 12, sites = [], results = [];
const types = { ".wasm": "application/wasm", ".mjs": "text/javascript", ".json": "application/json" };
const sha = bytes => createHash("sha256").update(bytes).digest("hex");

async function listen(build, root) {
    const requests = [], files = new Set();
    const server = createServer(async (req, res) => {
        const path = new URL(req.url, "http://localhost").pathname;
        res.setHeader("Cache-Control", "no-store");
        if (path === "/") return res.writeHead(200, { "Content-Type": "text/html" }).end("<!doctype html>");
        if (!/^\/(?:browser\/)?[\w.-]+\.(?:mjs|json|wasm|type-symbols)$/.test(path))
            return res.writeHead(404).end();
        try {
            const file = path.slice(1);
            const bytes = await readFile(join(root, file));
            files.add(file);
            requests.push(file);
            res.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream",
                "Content-Length": bytes.length });
            res.end(bytes);
        } catch { res.writeHead(404).end(); }
    });
    server.listen(0, "127.0.0.1");
    await once(server, "listening");
    return { build, server, url: "http://127.0.0.1:" + server.address().port + "/", requests, files, root };
}

async function sample(browser, site, workers) {
    const page = await browser.newPage();
    try {
        await page.goto(site.url);
        site.requests.length = 0;
        const row = await page.evaluate(async workers => {
            const pixels = Uint8Array.from({ length: 64 * 64 * 4 }, (_, i) => (i * 43 + (i >> 7)) & 255);
            const t = performance.now();
            const { openImagePool } = await import("./parallel.mjs");
            const pool = await openImagePool({ workers });
            try {
                const boot = performance.now() - t;
                const bytes = await pool.run8([["lch", "lighten", .25]], pixels, 64, 64);
                const total = performance.now() - t;
                const hash = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
                return { boot, total, count: pool.lastWorkerCount, length: bytes.length,
                    hash: Array.from(hash, b => b.toString(16).padStart(2, "0")).join("") };
            } finally { pool.close(); }
        }, workers);
        assert.equal(row.length, 64 * 64 * 4);
        assert.equal(row.count, workers);
        return { ...row, requests: site.requests.slice() };
    } finally { await page.close(); }
}

try {
    for (const [build, root] of Object.entries({ before, after })) sites.push(await listen(build, root));
    let expected;
    for (const engine of [chromium, webkit]) {
        const browser = await engine.launch();
        try {
            for (const workers of [1, 4]) {
                const samples = { before: [], after: [] }, medians = {};
                for (let i = -1; i < rounds; i++) {
                    for (const site of i % 2 ? [...sites].reverse() : sites) {
                        const row = await sample(browser, site, workers);
                        expected ??= row.hash;
                        assert.equal(row.hash, expected);
                        if (i >= 0) samples[site.build].push(row);
                    }
                }
                for (const [key, rows] of Object.entries(samples)) {
                    medians[key] = {};
                    for (const metric of ["boot", "total", "requests"]) {
                        const values = rows.map(r => metric === "requests" ? r.requests.length : r[metric]).sort((a,b) => a - b);
                        medians[key][metric] = (values[rounds / 2 - 1] + values[rounds / 2]) / 2;
                    }
                }
                results.push({ browser: engine.name(), version: browser.version(), workers, medians, samples });
                console.log(engine.name(), workers, JSON.stringify(medians));
            }
        } finally { await browser.close(); }
    }
    const builds = [];
    for (const { build, files, root } of sites) {
        const hashes = {};
        for (const file of [...files].sort()) hashes[file] = sha(await readFile(join(root, file)));
        builds.push({ build, hashes });
    }
    await writeFile(output, JSON.stringify({ rounds, builds, results }, null, 2) + "\n");
} finally { for (const site of sites) site.server.close(); }
