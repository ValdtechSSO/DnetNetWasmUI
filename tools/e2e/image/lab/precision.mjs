// Run against the local precision page. No Canvas conversion in the fixture.
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { width, height, ramp } from "./precision-ramp.mjs";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import assert from "node:assert/strict";

const root = new URL("precision.html?lang=en", process.env.URL_LAB || "http://127.0.0.1:8768/");
const out = (process.env.IMAGE_REPORT_DIR || "artifacts/image/medium") + "/";
mkdirSync(out, { recursive: true });

const sample = ramp();
let hashes;
for (const engine of [chromium, webkit]) {
    const browser = await engine.launch();
    try {
        const page = await browser.newPage();
        page.on("pageerror", error => console.error(error));
        page.on("console", message => { if (message.type() === "warning") console.warn(message.text()); });
        const ready = async () => {
            await page.locator("main[aria-busy=false]").waitFor({ timeout: 240000 });
            assert(await page.locator("#error").isHidden());
        };
        await page.goto(root.href);
        await ready();
        await page.selectOption("#runs", "1");
        await page.selectOption("#op", "15");
        await page.setInputFiles("#file", { name: "ramp16.png", mimeType: "image/png", buffer: sample.buffer });
        await ready();
        assert.equal(await page.locator("tbody tr td:last-child").textContent(), sample.digest);
        await page.selectOption("#runs", "9");
        await page.click("#batch");
        await ready();
        const download = page.waitForEvent("download");
        await page.click("#save");
        const report = JSON.parse(readFileSync(await (await download).path(), "utf8"));
        assert.equal(report.results.length, 16);
        assert.equal(report.input.width, width);
        assert.equal(report.input.height, height);
        assert.equal(report.results.at(-1).digest, sample.digest);
        assert(report.results.every(row => row.ms.length === 9 && row.ms.every(Number.isFinite)));
        const digests = report.results.map(row => row.digest);
        writeFileSync(out + engine.name() + "-1080p.json", JSON.stringify(report, null, 2));
        console.log(engine.name(), report.results.map(row => row.operation + "=" + row.median.toFixed(2)).join(" "));
        if (hashes) assert.deepEqual(digests, hashes);
        hashes = digests;
    } finally { await browser.close(); }
}
