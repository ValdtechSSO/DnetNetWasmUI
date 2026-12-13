// Reuse the hash-checked compressed tables from the library. Ship the data
// separately so a Latin PDF or an Office conversion never downloads it.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { join } from "node:path";
import { brotliCompressSync, constants } from "node:zlib";

const source = readFileSync(new URL("../../src/Dnet.Docling/PdfCMaps.g.cs", import.meta.url), "utf8");
const tables = [];
for (const [,id,values] of source.matchAll(/^        (\d+) => \[([\d,\s]+)\],/gm)) {
    if (+id !== tables.length) throw new Error("Non-contiguous CMap data");
    const bytes = values.split(",").map(Number);
    if (bytes.some(v => !(v >= 0 && v <= 255))) throw new Error("Invalid CMap");
    const size = Buffer.alloc(4);
    size.writeUInt32LE(bytes.length);
    tables.push(Buffer.concat([size,Buffer.from(bytes)]));
}
if (!tables.length) throw new Error("Missing CMaps");
const data = Buffer.concat(tables);
const hash = createHash("sha256").update(data).digest("base64");
writeFileSync(join(process.argv[2],"docling-cmaps.bin"),data);
writeFileSync(join(process.argv[2],"docling-cmaps.mjs"),'export default "sha256-'+hash+'";\n');

// Hosts that negotiate Content-Encoding can serve this sidecar directly.
// Leave the original module available for plain static servers.
const modulePath = join(process.argv[2],"browser","Dnet.NetWasm.DoclingLab.wasm");
const moduleBytes = readFileSync(modulePath);
const compressed = brotliCompressSync(moduleBytes,{ params: { [constants.BROTLI_PARAM_QUALITY]:9 } });
writeFileSync(modulePath+".br",compressed);
console.log("DoclingLab WASM bytes "+moduleBytes.length+", Brotli bytes "+compressed.length);
