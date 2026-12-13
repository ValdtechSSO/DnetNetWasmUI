import { readFile, writeFile } from "node:fs/promises";
import { basename, resolve } from "node:path";
import assert from "node:assert/strict";

const root = resolve(process.argv[2] ?? "artifacts/image/blocks");
const reports = process.argv.slice(3);
const files = reports.length ? reports : ["results.json", "4k.json"];
const lines = [
    "# Dnet.Image on NetWasm",
    "",
    "Time is the median of warm calls. Setup includes configuring the chain or opening the pool and its profiles.",
    "Memory is linear Wasm capacity in MiB, summed across workers in each pool. It excludes JavaScript and browser memory.",
    "First and final refer to the first warmup and the last measured call. Capacities include unused pages.",
    "",
    "Pipelines compare five separate edits with a reusable lookup pass. Full and blocks both return an encoded array.",
    "Sink discards output and checks the same encoder in a separate replay. Adaptive WebP uses in-memory scratch.",
    "Scalar and SIMD each use one worker. Parallel uses two production workers, with SIMD for Gaussian and Sobel.",
    "Each speed ratio uses the first variant of its own operation as reference. Larger values mean faster execution.",
    ""
];
const mib = n => (n / 1048576).toFixed(2);
for (const file of files) {
    const data = JSON.parse(await readFile(resolve(root, file), "utf8"));
    const seen = new Map();
    for (const { engine, version, name, width, height, rounds, warmups, rows } of data) {
        const key = engine + " " + version;
        if (!seen.has(key)) {
            seen.set(key, new Map());
            lines.push("## " + key + " · " + width + " × " + height, "",
                warmups + " warmups and " + rounds + " timed calls per variant. [Raw samples and hashes](" + basename(file) + ")", "",
                "| Operation | Variant | Median ms | Speed ratio | Setup ms | Initial MiB | First MiB | Final MiB | Output bytes |",
                "| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        }
        for (const row of rows) {
            assert.equal(row.samples.length, rounds);
            assert.equal(row.hash.length, 64);
            if (name === "webp") assert.equal(row.pixels, rows[0].pixels);
            if (name !== "webp" || row.variant === "adaptive") assert.equal(row.hash, rows[0].hash);
            seen.get(key).set(name + "/" + row.variant, row.hash);
            lines.push("| " + [name, row.variant, row.median.toFixed(2),
                (rows[0].median / row.median).toFixed(2) + "×", row.setup.toFixed(2),
                mib(row.initial), mib(row.first), mib(row.final), row.outputBytes || "—"].join(" | ") + " |");
        }
    }
    const engines = [...seen.values()];
    assert.equal(engines.length, 2);
    assert.deepEqual(engines[0], engines[1], "Different outputs across browsers");
    lines.push("", "All " + engines[0].size + " variant checks agree across both browsers. " +
        "Fixed-code and adaptive WebP match in decoded RGBA. The adaptive file also matches the full encoder byte for byte.", "");
}
await writeFile(resolve(root, "report.md"), lines.join("\n"));
