// Run from the repository root after building BrowserTests in Release and publishing Showcase
// into separate, empty directories. The last directory is the candidate without Photon 0.3.3.
// node tools/e2e/image/startup.mjs artifacts/image/startup/{original,before,after}
import { chromium } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { readFileSync, readdirSync, writeFileSync, mkdirSync } from "node:fs";
import { brotliCompressSync, constants } from "node:zlib";
import { basename, extname, join, relative, sep } from "node:path";
import { createHash } from "node:crypto";
import { createServer } from "node:http";
import { arch, platform, release } from "node:os";
import { once } from "node:events";
import assert from "node:assert/strict";

const roots = process.argv.slice(2);
assert(roots.length >= 2 && new Set(roots.map(p => basename(p))).size === roots.length,
    "Supply two or more published Showcase directories with different names");
const cache = new Map();
const types = { ".wasm": "application/wasm", ".mjs": "text/javascript", ".js": "text/javascript",
    ".html": "text/html", ".css": "text/css", ".png": "image/png", ".json": "application/json", ".svg": "image/svg+xml" };

function prepare(root) {
    const files = new Map();
    const published = { raw: 0, brotli: 0 };
    for (const entry of readdirSync(root, { recursive: true, withFileTypes: true })) {
        if (!entry.isFile()) continue;
        const path = join(entry.parentPath, entry.name);
        const data = readFileSync(path);
        const sha256 = createHash("sha256").update(data).digest("hex");
        if (!cache.has(sha256)) cache.set(sha256, brotliCompressSync(data, {
            params: { [constants.BROTLI_PARAM_QUALITY]: 11 }
        }));
        const body = cache.get(sha256);
        files.set("/" + relative(root, path).split(sep).join("/"), { body, raw: data.length, sha256 });
        published.raw += data.length;
        published.brotli += body.length;
    }
    const wasm = files.get("/browser/Dnet.NetWasm.Showcase.wasm");
    const processor = files.get("/_content/Dnet.NetWasm.ImageEditor/worker/Dnet.Image.Worker.wasm");
    const reference = files.has("/_content/Dnet.NetWasm.ImageEditor/photon/photon_rs_bg.wasm");
    if (root === roots.at(-1)) assert(![...files.keys()].some(path => path.includes("/photon/")));
    const server = createServer((request, response) => {
        let path = new URL(request.url, "http://localhost").pathname;
        if (path === "/ImageEditor") path = "/index.html";
        const file = files.get(path);
        if (!file) return response.writeHead(404).end();
        response.writeHead(200, {
            "Content-Type": types[extname(path)] ?? "application/octet-stream", "Cache-Control": "no-store",
            "Content-Encoding": "br", "Content-Length": file.body.length
        });
        response.end(file.body);
    });
    return { server, reference, report: { name: basename(root), published,
        processor: processor && { raw: processor.raw, brotli: processor.body.length, sha256: processor.sha256 },
        wasm: { raw: wasm.raw, brotli: wasm.body.length, sha256: wasm.sha256 }, samples: [] } };
}

async function sample(site) {
    const browser = await chromium.launch();
    try {
        const page = await browser.newPage({ reducedMotion: "reduce", timezoneId: "Europe/Madrid" });
        const errors = [];
        page.on("request", r => {
            if (r.url().includes("/_content/Dnet.NetWasm.ImageEditor/worker/")) errors.push("Eager worker: " + r.url());
        });
        page.on("pageerror", e => errors.push(e.message));
        page.on("response", r => { if (!r.ok()) errors.push(r.url()); });
        await page.route("https://fonts.googleapis.com/**", route => route.fulfill({ contentType: "text/css", body: "" }));
        await page.addInitScript(() => {
            performance.setResourceTimingBufferSize(1000);
            const observer = new MutationObserver(() => {
                if (document.documentElement?.dataset.showcaseReady !== "true") return;
                window.appReady = performance.now();
                observer.disconnect();
            });
            observer.observe(document, { subtree: true, attributes: true, attributeFilter: ["data-showcase-ready"] });
        });
        await page.goto("http://127.0.0.1:" + site.server.address().port + "/ImageEditor?theme=light&lang=en");
        await page.waitForFunction(() => window.appReady && document.querySelector("#image-editor-demo"));
        const timing = await page.evaluate(() => {
            const local = () => performance.getEntries().filter(e => ["navigation", "resource"].includes(e.entryType)
                && e.name.startsWith(location.origin + "/"));
            const bytes = () => local().reduce((sum, entry) => sum + entry.encodedBodySize, 0);
            const initialBytes = bytes();
            const start = performance.now();
            return new Promise((resolve, reject) => {
                const timeout = setTimeout(() => reject(Error("The sample image did not open")), 10000);
                const observer = new MutationObserver(() => {
                    if (!(document.querySelector(".dnet-editing-image-canvas")?.width > 1)
                        || !document.querySelector(".dnet-crop-container")?.getClientRects().length) return;
                    clearTimeout(timeout);
                    observer.disconnect();
                    resolve({ readyMs: window.appReady, openMs: performance.now() - start, initialBytes });
                });
                observer.observe(document.body, { subtree: true, childList: true, attributes: true });
                document.querySelector("#image-editor-demo").click();
            });
        });
        if (site.reference) await page.waitForFunction(() =>
            performance.getEntriesByType("resource").some(e => e.name.endsWith("/photon_rs_bg.wasm") && e.encodedBodySize));
        const resources = await page.evaluate(() => performance.getEntriesByType("resource")
            .filter(e => e.name.startsWith(location.origin + "/")).map(e => [new URL(e.name).pathname, e.encodedBodySize]));
        const photonBytes = resources.filter(([path]) => path.includes("/photon/")).reduce((n, [, size]) => n + size, 0);
        const imageBytes = resources.find(([path]) => path === "/img/blazor-logo.png")[1];
        assert.equal(photonBytes > 0, site.reference);
        assert(imageBytes && timing.initialBytes > site.report.wasm.brotli);
        assert.deepEqual(errors, []);
        return { ...timing, photonBytes, imageBytes, browser: browser.version() };
    } finally {
        await browser.close();
    }
}

const sites = roots.map(prepare);
const rounds = 18;
try {
    for (const site of sites) {
        site.server.listen(0, "127.0.0.1");
        await once(site.server, "listening");
    }
    for (let i = -1; i < rounds; i++) {
        if (i % 6 === 0) console.log("Starting round", i + 1);
        for (const site of sites) {
            const s = await sample(site);
            if (i >= 0) site.report.samples.push(s);
        }
        sites.push(sites.shift());
    }
    const reports = roots.map(root => sites.find(s => s.report.name === basename(root)).report);
    for (const report of reports) {
        report.medians = {};
        for (const key of ["readyMs", "openMs", "initialBytes", "photonBytes", "imageBytes"]) {
            const values = report.samples.map(s => s[key]).sort((a, b) => a - b);
            report.medians[key] = (values[rounds / 2 - 1] + values[rounds / 2]) / 2;
        }
        console.log(report.name, report.published, report.wasm, report.medians);
    }
    mkdirSync("artifacts/image", { recursive: true });
    writeFileSync(process.env.IMAGE_STARTUP_REPORT ?? "artifacts/image/startup.json", JSON.stringify({
        platform: platform(), release: release(), arch: arch(), rounds, reports
    }, null, 2) + "\n");
} finally {
    for (const site of sites) site.server.close();
}
