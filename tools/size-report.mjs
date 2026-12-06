// Download size of a published NetWasm app: raw, gzip -9 and Brotli q11 per file and in total.
//   node tools/size-report.mjs <publish dir> [--json]
import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { brotliCompressSync, gzipSync, constants } from "node:zlib";

const dir = process.argv[2];
if (!dir) { console.error("Usage: node tools/size-report.mjs <publish dir> [--json]"); process.exit(2); }
const walk = (d) => readdirSync(d, { withFileTypes: true }).flatMap((e) => e.isDirectory() ? walk(join(d, e.name)) : [join(d, e.name)]);
const rows = walk(dir)
    .filter((f) => !f.endsWith(".d.mts") && !f.endsWith(".type-symbols"))
    .map((f) => {
        const data = readFileSync(f);
        return {
            file: relative(dir, f),
            raw: data.length,
            gzip: gzipSync(data, { level: 9 }).length,
            brotli: brotliCompressSync(data, { params: { [constants.BROTLI_PARAM_QUALITY]: 11 } }).length,
        };
    })
    .sort((a, b) => b.brotli - a.brotli);
const total = rows.reduce((t, r) => ({ raw: t.raw + r.raw, gzip: t.gzip + r.gzip, brotli: t.brotli + r.brotli }), { raw: 0, gzip: 0, brotli: 0 });
if (process.argv.includes("--json")) { console.log(JSON.stringify({ total, rows }, null, 2)); process.exit(0); }
const kb = (n) => (n / 1024).toFixed(1).padStart(8);
console.log("     raw KiB    gzip KiB  brotli KiB  file");
for (const r of rows) console.log(`${kb(r.raw)}    ${kb(r.gzip)}    ${kb(r.brotli)}  ${r.file}`);
console.log(`${kb(total.raw)}    ${kb(total.gzip)}    ${kb(total.brotli)}  TOTAL`);
