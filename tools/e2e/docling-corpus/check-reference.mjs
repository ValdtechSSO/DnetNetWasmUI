// Only run the pinned reference on our own fixed, public fixtures.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import init, { convert } from '../docling/reference/docling_wasm.js';

const wasm = new URL('../docling/reference/docling_wasm_bg.wasm', import.meta.url);
await init({ module_or_path: readFileSync(wasm) });
const normalize = text => text.replace(/\r\n?/g, '\n').replace(/\n+$/, '');
for (const name of ['agenda.md', 'article.html', 'forecast.csv', 'order.docx', 'report.pdf']) {
    const file = new URL('samples/' + name, import.meta.url);
    const expected = readFileSync(new URL(file.href + '.expected.md'), 'utf8');
    assert.equal(normalize(convert(readFileSync(file), name, 'md')), normalize(expected), name);
    console.log('Verified Rust reference for ' + name);
}
