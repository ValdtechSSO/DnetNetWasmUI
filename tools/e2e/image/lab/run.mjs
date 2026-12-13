// Capture the real UI. Run the two browsers sequentially to avoid CPU contention.
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import os from "node:os";

const root = new URL(process.env.URL_LAB || "http://127.0.0.1:8768/");
root.searchParams.set("lang", "en");
const out = (process.env.IMAGE_REPORT ?? "artifacts/image/review") + "/";
mkdirSync(out, { recursive: true });
const sha = body => createHash("sha256").update(body).digest("hex");
const runs = 10;
const other = out + "rgba.png";
const browsers = { webkit, chromium };
const selected = process.env.IMAGE_BATCH;
if (selected && !/^(?:chromium|webkit)-10(?:-other)?$/.test(selected))
    throw Error("Invalid IMAGE_BATCH");

for (const image of [null, other]) {
    for (const [name, type] of Object.entries(browsers)) {
        const batch = name + "-" + runs + (image ? "-other" : "");
        if (selected && batch !== selected) continue;
        const browser = await type.launch();
        try {
            const page = await browser.newPage({ viewport: { width: 1366, height: 850 } });
            const meta = {
                name, version: browser.version(), arch: os.arch(), os: os.release(), cpu: os.cpus()[0].model,
                runs, start: new Date(), hashes: {}, errors: []
            };
            const hashes = [];
            const failures = [];
            page.on("crash", () => console.error("Page crashed", name, image));
            page.on("pageerror", error => { console.error(error); meta.errors.push(String(error)); });
            page.on("response", response => {
                const file = new URL(response.url()).pathname.slice(root.pathname.length);
                if (/\.(wasm|jpg|mjs|js)$/.test(file))
                    hashes.push(response.body().then(b => { meta.hashes[file] = sha(b); })
                        .catch(error => failures.push(new Error("Cannot hash " + file, { cause: error }))));
            });
            async function ready() {
                await page.waitForSelector("#workspace[aria-busy=false]", { timeout: 900000 });
                if (await page.isVisible("#error")) throw Error(await page.innerText("#error"));
            }
            await page.goto(root.href);
            await ready();
            if (image) {
                await page.setInputFiles("#file", image);
                await ready();
                meta.fixture = sha(readFileSync(image));
            }
            if (await page.inputValue("#runs") !== String(runs)) throw Error("Unexpected default round count");
            await page.click("#clear");
            const label = out + batch;
            console.log(meta.start, name, meta.version, await page.innerText("#filename"), runs);
            await page.click("#batch");
            page.on("framenavigated", frame => {
                if (frame === page.mainFrame()) {
                    console.error("Unexpected navigation during capture", frame.url());
                    void page.close();
                }
            });
            const ticker = setInterval(async () => {
                const state = await page.evaluate(() => ["#summary", "#state"].map(s => document.querySelector(s)?.textContent));
                console.log(...state);
            }, 20000);
            try { await ready(); } finally { clearInterval(ticker); }
            for (const key of ["total", "kernel"]) {
                await page.selectOption("#metric", key);
                meta[key] = await page.innerText("#summary");
                meta[key + "Scores"] = JSON.parse(await page.getAttribute("#summary", "data-scores"));
                console.log(meta[key]);
            }
            const download = page.waitForEvent("download");
            await page.click("#csv");
            await (await download).saveAs(label + ".csv");
            await Promise.all(hashes);
            if (failures.length) throw new AggregateError(failures, "Incomplete response hashes");
            meta.end = new Date();
            writeFileSync(label + ".json", JSON.stringify(meta, null, 2));
        } finally { await browser.close(); }
    }
}
