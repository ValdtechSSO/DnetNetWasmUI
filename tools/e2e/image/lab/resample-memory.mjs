// Run separately from timed captures. The 941-row case needs more than 3 GiB
// of addressable Wasm memory in the unmodified Photon 0.3.3 module.
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { mkdir, writeFile } from "node:fs/promises";
import assert from "node:assert/strict";

const output = process.env.IMAGE_REPORT ?? "artifacts/image/review";
const rows = [];
for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        const page = await browser.newPage();
        await page.goto(process.env.URL_LAB || "http://127.0.0.1:8768/");
        await page.waitForSelector("#workspace[aria-busy=false]");
        for (const height of [940, 941]) {
            const row = await page.evaluate(async height => {
                const bitmap = await createImageBitmap(await (await fetch("./dolomitas.jpg")).blob());
                const width = bitmap.width;
                const canvas = document.createElement("canvas");
                canvas.width = width;
                canvas.height = height;
                const context = canvas.getContext("2d");
                context.drawImage(bitmap, 0, 0);
                bitmap.close();
                const pixels = new Uint8Array(context.getImageData(0, 0, width, height).data.buffer);
                const worker = new Worker("./worker.mjs", { type: "module" });
                try {
                    const { memory, samples, checks, status } = await new Promise((resolve, reject) => {
                        worker.onerror = event => reject(Error(event.message));
                        worker.onmessage = ({ data }) => {
                            if ("progress" in data) return;
                            if (data.error) reject(Error(data.error));
                            else resolve(data);
                        };
                        worker.postMessage({ id: "resample", width, height, pixels, runs: 1, value: 50 });
                    });
                    return { width, height, memory, after: samples.map(a => a[0].bytes), checks, status };
                } finally { worker.terminate(); }
            }, height);
            assert.equal(row.status, "exact");
            assert(row.memory.every(m => m.warm > 0));
            rows.push({ browser: engine.name(), ...row });
            console.log(engine.name(), height, "bytes after warm-up", row.memory.map(m => m.warm));
        }
    } finally { await browser.close(); }
}
await mkdir(output, { recursive: true });
await writeFile(output + "/resample.json", JSON.stringify(rows, null, 2) + "\n");
