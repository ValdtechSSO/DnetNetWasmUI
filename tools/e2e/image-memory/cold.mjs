// node tools/e2e/image-memory/cold.mjs before/editor after/editor report.json
// Serve Release ImageBench publications over loopback. Intercepting every
// request in Playwright can inflate startup for a multi-module worker.
import { createServer } from "node:http";
import { once } from "node:events";
import { readFile, writeFile } from "node:fs/promises";
import { join, extname } from "node:path";
import { createHash } from "node:crypto";
import assert from "node:assert/strict";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const [before, after, output] = process.argv.slice(2);
assert(before && after && output);
const results = [], rounds = 12;
const types = { ".wasm": "application/wasm", ".mjs": "text/javascript", ".json": "application/json",
    ".html": "text/html", ".jpg": "image/jpeg", ".png": "image/png" };
const fixture = await readFile(new URL("../../../samples/DnetImageLab/wwwroot/dolomitas.jpg", import.meta.url));
const sha = bytes => createHash("sha256").update(bytes).digest("hex");
const prefix = "_content/Dnet.NetWasm.ImageEditor/worker/";
const sites = [];
for (const [build, root] of Object.entries({ before, after })) {
    const server = createServer(async (req, res) => {
        const path = new URL(req.url, "http://localhost").pathname;
        if (!/^\/(?:browser\/|_content\/Dnet\.NetWasm\.ImageEditor\/worker\/)?[\w.-]+\.(?:mjs|json|wasm|type-symbols|html|png|jpg)$/.test(path))
            return res.writeHead(404).end();
        try {
            const bytes = path === "/photo.jpg" ? fixture : await readFile(join(root, path));
            res.writeHead(200, { "Content-Type": types[extname(path)] ?? "application/octet-stream",
                "Cache-Control": "no-store", "Content-Length": bytes.length });
            res.end(bytes);
        } catch { res.writeHead(404).end(); }
    });
    server.listen(0, "127.0.0.1");
    await once(server, "listening");
    const hashes = {};
    for (const file of ["browser/ImageBench.wasm", prefix + "dispatch.mjs", prefix + "Dnet.Image.Worker.wasm"])
        hashes[file] = sha(await readFile(join(root, file)));
    sites.push({ build, server, url: "http://127.0.0.1:" + server.address().port + "/index.html", hashes });
}

async function sample(browser, site, width) {
    const page = await browser.newPage();
    try {
        await page.goto(site.url);
        return await page.evaluate(async ({ width, prefix }) => {
            if (!width) {
                // A fixed first request isolates startup from canvas work and user interactions.
                const t = performance.now();
                const worker = new Worker("./" + prefix + "dispatch.mjs", { type: "module" });
                try {
                    await new Promise((resolve, reject) => {
                        const timeout = setTimeout(() => reject(Error("Worker failed to answer")), 30000);
                        worker.onerror = e => { clearTimeout(timeout); reject(Error(e.message)); };
                        worker.onmessage = ({ data }) => {
                            clearTimeout(timeout);
                            if (data.error || !data.result) reject(Error(data.error ?? "Missing worker response"));
                            else resolve();
                        };
                        worker.postMessage({ type: "prepare", args: [16, 16, 8, 8, 8, true] });
                    });
                    return { boot: performance.now() - t };
                } finally { worker.terminate(); }
            }
            const { open } = await import("./browser/ImageBench.mjs");
            const { canvasImports } = await import("./canvas.mjs");
            const viewport = document.createElement("div");
            viewport.style.cssText = "position:absolute;width:1500px;height:900px";
            const canvas = document.createElement("canvas"), preview = document.createElement("canvas");
            const box = document.createElement("div"), label = document.createElement("span");
            box.style.cssText = "position:absolute;left:var(--_crop-left);top:var(--_crop-top);width:var(--_crop-width);height:var(--_crop-height)";
            viewport.append(canvas, preview, box, label);
            document.body.append(viewport);
            const editor = { node: (_, key) => ({ viewport, canvas, preview, box, label })[key] };
            const host = await open({ modules: { editor, canvas: canvasImports } });
            const id = "netwasm", height = width === 512 ? 512 : 941;
            const photo = await createImageBitmap(await (await fetch("/photo.jpg")).blob());
            let started, workers = 0, closed = 0, replies = 0;
            window.Worker = class extends Worker {
                constructor(...args) {
                    started = performance.now();
                    super(...args);
                    workers++;
                    this.addEventListener("message", e => { if (e.data.result) replies++; });
                }
                terminate() { closed++; super.terminate(); }
            };
            const bytes = new Uint8Array(await (await fetch("/logo.png")).arrayBuffer());
            const digest = async data => Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256", data)),
                b => b.toString(16).padStart(2, "0")).join("");
            try {
                await host.beginEdit(id, bytes, "png", width === 512 ? 256 : 1024, 95);
                if (workers) throw Error("Worker started before editing");
                canvas.width = width + 16; canvas.height = height + 16;
                canvas.getContext("2d").drawImage(photo, 0, 0);
                photo.close();
                const t = performance.now();
                host.editSelection(id, width, height, true);
                const edited = performance.now();
                const size = await host.exportSelection(id);
                const end = performance.now();
                const file = host.readExport();
                if (!size || size !== file.length) throw Error("Incomplete PNG export");
                // The 512 × 512 frame fits the local 2 MiB path. The larger
                // photo must use a worker and receive a successful reply.
                if (width === 512 ? workers !== 0 : workers !== 1 || !replies || closed)
                    throw Error("Unexpected processing path " + JSON.stringify({ width, workers, replies, closed }));
                return { edit: edited - t, export: end - edited, total: end - t, workers,
                    start: workers ? started - t : null,
                    file: await digest(file), preview: await digest(preview.getContext("2d").getImageData(0, 0, preview.width, preview.height).data) };
            } finally {
                host.closeEdit(id);
                await host.close();
                if (closed !== workers) throw Error("Worker was not closed");
            }
        }, { width, prefix });
    } finally { await page.close(); }
}

try {
    for (const engine of [chromium, webkit]) {
        const browser = await engine.launch();
        try {
            for (const width of [0, 512, 1672]) {
                const samples = { before: [], after: [] };
                let ref;
                for (let i = -1; i < rounds; i++) {
                    for (const site of i % 2 ? [...sites].reverse() : sites) {
                        const row = await sample(browser, site, width);
                        if (width) {
                            ref ??= row;
                            assert.equal(row.file, ref.file);
                            assert.equal(row.preview, ref.preview);
                        }
                        if (i >= 0) samples[site.build].push(row);
                    }
                }
                const medians = {};
                for (const [build, rows] of Object.entries(samples)) {
                    medians[build] = {};
                    const keys = width ? ["edit", "export", "total"] : ["boot"];
                    if (rows[0].workers) keys.push("start");
                    for (const key of keys) {
                        const values = rows.map(r => r[key]).sort((a,b) => a - b);
                        medians[build][key] = (values[rounds / 2 - 1] + values[rounds / 2]) / 2;
                    }
                }
                results.push({ browser: engine.name(), version: browser.version(), width, medians, samples });
                console.log(engine.name(), width, JSON.stringify(medians));
            }
        } finally { await browser.close(); }
    }
    await writeFile(output, JSON.stringify({ rounds, fixture: sha(fixture), builds: sites.map(({ build, hashes }) =>
        ({ build, hashes })), results }, null, 2) + "\n");
} finally { for (const site of sites) site.server.close(); }
