// Alternate the two Rust builds in one page, separately from the normal Rust/C# suite.
// node rust_pair.mjs PUBLISHED_LAB BUILDS REPORT
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFile, writeFile } from "node:fs/promises";
import { resolve } from "node:path";
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const [site, builds, report] = process.argv.slice(2);
const variants = ["control", "simd"];
const hash = data => createHash("sha256").update(data).digest("hex");
const files = {};
for (const v of variants) {
    files[v] = await readFile(resolve(builds, v, "photon_rs_bg.wasm"));
    assert.deepEqual(await readFile(resolve(builds, v, "photon_rs.js")), await readFile(resolve(site, "reference/photon_rs.js")));
}
assert.notEqual(hash(files.control), hash(files.simd));

for (const [name, type] of Object.entries({ chromium, webkit })) {
    for (const other of [false, true]) {
        const batch = name + "-10" + (other ? "-other" : "");
        if (process.env.IMAGE_BATCH && process.env.IMAGE_BATCH !== batch) continue;
        const photo = await readFile(other ? resolve(report, "control/rgba.png") : resolve(site, "dolomitas.jpg"));
        const meta = { batch, input: hash(photo), control: hash(files.control), simd: hash(files.simd), rows: [] };
        for (const v of variants) {
            const lab = JSON.parse(await readFile(resolve(report, v, batch + ".json")));
            assert.equal(lab.hashes["reference/photon_rs_bg.wasm"], meta[v]);
            assert.equal(other ? lab.fixture : lab.hashes["dolomitas.jpg"], meta.input);
            for (const file of ["benchmark.mjs", "operations.mjs", "compare.mjs", "measure.mjs", "canvas.mjs", "reference/photon_rs.js"])
                assert.equal(lab.hashes[file], hash(await readFile(resolve(site, file))));
            if (meta.version) assert.equal(lab.version, meta.version);
            meta.version = lab.version;
        }
        const browser = await type.launch();
        try {
            assert.equal(browser.version(), meta.version);
            const page = await browser.newPage();
            await page.route("http://localhost/**", async route => {
                const p = new URL(route.request().url()).pathname.slice(1);
                if (!p) return route.fulfill({ contentType: "text/html", body: "<!doctype html>" });
                // The Rust-only test never initializes the managed runtime or prefetches its assets.
                if (p === "browser/DnetImageLab.mjs")
                    return route.fulfill({ contentType: "text/javascript", body: "export function open(){throw Error('Rust only')}" });
                if (p === "input") return route.fulfill({ contentType: other ? "image/png" : "image/jpeg", body: photo });
                if (variants.includes(p)) return route.fulfill({ contentType: "application/wasm", body: files[p] });
                if (!/^(?:browser\/|reference\/)?[\w.-]+\.(?:mjs|js)$/.test(p)) return route.abort();
                let body = await readFile(resolve(site, p), "utf8");
                // Expose the lab's existing fixture builder and byte check only in this test page.
                if (p === "compare.mjs") body += "\nexport { prepare, helpers, equal };\n";
                return route.fulfill({ contentType: "text/javascript", body });
            });
            await page.goto("http://localhost/");
            const ids = await page.evaluate(async () => {
                const { operations } = await import("./operations.mjs");
                const { prepare, helpers, equal } = await import("./compare.mjs");
                const { measureImage, measureHelper } = await import("./measure.mjs");
                const { callsFor, measureBlock } = await import("./benchmark.mjs");
                const control = await import("./reference/photon_rs.js");
                const simd = await import("./reference/photon_rs.js?simd");
                await control.default({ module_or_path: "./control" });
                await simd.default({ module_or_path: "./simd" });
                const img = await createImageBitmap(await (await fetch("./input")).blob());
                const { width, height } = img;
                const canvas = document.createElement("canvas");
                canvas.width = width;
                canvas.height = height;
                const ctx = canvas.getContext("2d");
                ctx.drawImage(img, 0, 0);
                img.close();
                const pixels = new Uint8Array(ctx.getImageData(0, 0, width, height).data.buffer);
                const skip = new Set(["run", "to_image_data", "oil", "selective_greyscale", "add_noise_rand", "pink_noise"]);
                window.measure = id => {
                    const op = operations.find(o => o.id === id);
                    const value = op.param?.[2] ?? null;
                    const args = op.args ? op.args(value, width, height, 5) : op.param ? [value] : [];
                    const source = prepare({ id, pixels, width, height, value });
                    const block = engine => measureBlock(() => helpers.has(id)
                        ? measureHelper(engine, true, [id, ...args], source)
                        : measureImage(engine, engine, id, args, pixels, width, height), calls);
                    let calls = 1;
                    const samples = [];
                    for (let round = 0; round <= 10; round++) {
                        const first = round % 2 ? control : simd;
                        const a = block(first);
                        const b = block(first === control ? simd : control);
                        for (let j = 0; j < calls; j++) {
                            const x = a.outputs[j], y = b.outputs[j];
                            if (x.width !== y.width || x.height !== y.height || !equal(x.pixels, y.pixels))
                                throw Error("Rust mismatch: " + id + " round " + round + " call " + j);
                        }
                        if (!round) calls = callsFor(id, [a, b], pixels.byteLength);
                        else {
                            const time = ({ kernel, total }) => ({ kernel, total });
                            samples.push(first === control ? [time(a), time(b)] : [time(b), time(a)]);
                        }
                    }
                    return { id, calls, samples };
                };
                return operations.map(o => o.id).filter(id => !skip.has(id));
            });
            assert.equal(ids.length, 142);
            console.log(batch, "start", new Date());
            for (const id of ids) {
                meta.rows.push(await page.evaluate(id => window.measure(id), id));
                if (meta.rows.length % 20 === 0) console.log(batch, meta.rows.length, id);
            }
            await writeFile(resolve(report, batch + "-rust-pair.json"), JSON.stringify(meta));
            console.log(batch, "142 exact", new Date());
        } finally { await browser.close(); }
    }
}
