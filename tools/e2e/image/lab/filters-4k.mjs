// Run against the same published site as run.mjs, separately from the 148 scores.
import assert from "node:assert/strict";
import { mkdir, writeFile } from "node:fs/promises";
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const output = process.env.IMAGE_REPORT ?? "artifacts/image/review";
const rows = [];
const runs = Number(process.env.ROUNDS ?? 10);
assert(Number.isInteger(runs) && runs > 0);
await mkdir(output, { recursive: true });

for (const type of [chromium, webkit]) {
    const browser = await type.launch();
    try {
        const page = await browser.newPage();
        await page.goto(process.env.URL_LAB || "http://127.0.0.1:8768/");
        await page.waitForSelector("#workspace[aria-busy=false]");
        for (const id of ["gaussian_blur", "oil"]) {
            const row = await page.evaluate(async ({ id, runs }) => {
                const { operations } = await import("./operations.mjs");
                const { verdict } = await import("./benchmark.mjs");
                const value = operations.find(op => op.id === id).param[2];
                const bitmap = await createImageBitmap(await (await fetch("./dolomitas.jpg")).blob());
                const width = 3840, height = 2160;
                const canvas = document.createElement("canvas");
                canvas.width = width;
                canvas.height = height;
                const ctx = canvas.getContext("2d");
                ctx.drawImage(bitmap, 0, 0, width, height);
                bitmap.close();
                const pixels = new Uint8Array(ctx.getImageData(0, 0, width, height).data.buffer);
                async function hash(bytes) {
                    const digest = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
                    return Array.from(digest, b => b.toString(16).padStart(2, "0")).join("");
                }
                const worker = new Worker("./worker.mjs", { type: "module" });
                try {
                    const data = await new Promise((resolve, reject) => {
                        worker.onerror = e => reject(Error(e.message));
                        worker.onmessage = ({ data }) => {
                            if ("progress" in data) return;
                            if (data.error) reject(Error(data.error));
                            else resolve(data);
                        };
                        worker.postMessage({ id, runs, width, height, pixels, value });
                    });
                    const { results, ...record } = data;
                    const score = verdict({ id, runs, ...record }, "total");
                    return { id, runs, width, height, value, ...record, score, input: await hash(pixels),
                        managed: await hash(results[1].pixels), rust: await hash(results[0].pixels) };
                } finally { worker.terminate(); }
            }, { id, runs });
            assert.equal(row.checks.length, runs);
            assert.equal(row.calls, 1);
            for (const check of row.checks)
                assert.equal((check.exact ?? 0) + (id === "oil" ? check.ties ?? 0 : 0), 1);
            if (id !== "oil") assert.equal(row.managed, row.rust);
            assert(row.memory[1].warm > 0 && row.samples[1].every(s => s.bytes === row.memory[1].warm));
            console.log(type.name(), id, row.status, "Rust / managed ms",
                ...row.score.times.map(t => t.median.toFixed(2)), "managed MiB", row.memory[1].warm / 1048576);
            rows.push({ browser: type.name(), version: browser.version(), ...row });
            await writeFile(output + "/filters-4k.json", JSON.stringify(rows, null, 2) + "\n");
        }
    } finally { await browser.close(); }
}
