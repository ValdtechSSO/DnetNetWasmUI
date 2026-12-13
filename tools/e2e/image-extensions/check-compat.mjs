// Run after the extension tests. Independent decoders see the same encoded streams.
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';

const fixtures = new URL('./fixtures/compat/', import.meta.url);
const output = new URL('../../../artifacts/image/high/interop/', import.meta.url);
const rows = [];
for (const name of readdirSync(output).filter(n => n.endsWith('.rgba')).sort()) {
    const actual = readFileSync(new URL(name, output));
    const input = name.replace(/\.rgba$/, '').replace(/^(chromium|webkit)-/, '');
    const jpeg = input.endsWith('.jpg');
    const path = fileURLToPath(input.includes('.') ? new URL(input, fixtures) : new URL(input + '.webp', output));
    let expected;
    if (jpeg) {
        const ppm = execFileSync('djpeg', /^(cmyk|ycck)/.test(input) ? [path] : ['-rgb', path]);
        const header = Buffer.from('P6\n39 37\n255\n');
        assert.ok(ppm.subarray(0, header.length).equals(header));
        expected = Buffer.alloc(39 * 37 * 4, 255);
        for (let i = 0; i < 39 * 37; i++)
            ppm.copy(expected, 4 * i, header.length + i * 3, header.length + i * 3 + 3);
    } else {
        expected = execFileSync('ffmpeg', ['-v', 'error', '-i', path, '-frames:v', '1',
            '-pix_fmt', 'rgba', '-f', 'rawvideo', 'pipe:1']);
    }
    assert.equal(expected.length, actual.length);
    let sum = 0, max = 0, alpha = 0;
    for (let i = 0; i < actual.length; i++) {
        const d = Math.abs(expected[i] - actual[i]);
        if (i % 4 === 3) alpha += d !== 0;
        else { sum += d; max = Math.max(max, d); }
    }
    rows.push({ name, rgbMeanAbsoluteError: sum / (actual.length * 0.75), max, alpha });
}
assert.equal(rows.length, 40);
writeFileSync(new URL('reference.json', output), JSON.stringify(rows, null, 2));
for (const row of rows) {
    console.log(row.name, row.rgbMeanAbsoluteError.toFixed(3), row.max, row.alpha);
    assert.equal(row.alpha, 0);
    assert.ok(row.rgbMeanAbsoluteError < 4);
}
