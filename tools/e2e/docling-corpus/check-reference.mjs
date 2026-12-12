// Only run the pinned reference on our own fixed, public fixtures.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import init, { convert } from '../docling/reference/docling_wasm.js';

const wasm = new URL('../docling/reference/docling_wasm_bg.wasm', import.meta.url);
await init({ module_or_path: readFileSync(wasm) });
const normalize = text => text.replace(/\r\n?/g, '\n').replace(/\n+$/, '');
for (const name of ['agenda.md', 'article.html', 'forecast.csv', 'order.docx', 'report.pdf',
    'code.md', 'ledger.csv', 'lists.md', 'quoted.csv', 'sections.html', 'unicode.md']) {
    const file = new URL('samples/' + name, import.meta.url);
    const local = normalize(readFileSync(new URL(file.href + '.expected.md'), 'utf8'));
    const expected = name === 'code.md' || name === 'sections.html'
        ? normalize(readFileSync(new URL(file.href + '.rust.expected.md'), 'utf8')) : local;
    const rust = normalize(convert(readFileSync(file), name, 'md'));
    assert.equal(rust, expected, name);
    // Keep named differences explicit. No general Markdown or HTML normalization.
    const adjusted = name === 'code.md' ? rust.replace('```\nint', '```cs\nint')
        : name === 'sections.html' ? rust.replace('&amp;', '&') : rust;
    assert.equal(adjusted, local, name);
    console.log('Verified Rust reference for ' + name + (local === rust ? '' : ' (documented difference)'));
}
