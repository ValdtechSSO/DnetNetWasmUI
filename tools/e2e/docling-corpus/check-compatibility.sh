#!/usr/bin/env bash
# Run from the repository root with the pinned GFM HTML and a local PDF.js build.
set -euo pipefail
if [[ $# != 2 ]]; then
    echo "Usage: bash tools/e2e/docling-corpus/check-compatibility.sh gfm.html pdfjs/build" >&2
    exit 2
fi
root=tools/e2e/docling-corpus
site=samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish
test -s "$1"
test -s "$2/pdf.min.mjs"
test -s "$site/browser/Dnet.NetWasm.DoclingLab.wasm"
node --input-type=module - "$site" <<'JS'
import { readFileSync } from "node:fs";
import { brotliDecompressSync } from "node:zlib";
const file = process.argv[2]+"/browser/Dnet.NetWasm.DoclingLab.wasm";
const bytes = readFileSync(file), compressed = readFileSync(file+".br");
if (!brotliDecompressSync(compressed).equals(bytes)) throw new Error("Compressed module mismatch");
console.log("WASM bytes",bytes.length,"Brotli bytes",compressed.length);
JS
"${PYTHON:-python3}" "$root/gfm.py" "$1" --official
dotnet run --project "$root" -c Release -- docs "$root/samples" "$root"/signed*.pdf
PDF_LAB_DIR="$site" PDF_EXTENDED=1 PDF_MAX_ERROR=1 node "$root/render-pdf.mjs" "$2"
