// Regenerate the synthetic fixtures with libjpeg-turbo and the Playwright Chromium build.
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';

const { chromium } = createRequire(import.meta.url)(
    '../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package');
const root = new URL('./fixtures/compat/', import.meta.url);
mkdirSync(root, { recursive: true });
const width = 39, height = 37;
const rgb = Buffer.alloc(width * height * 3);
for (let i = 0; i < rgb.length; i++) rgb[i] = (i * 193 + (i >> 4) * 347) & 255;
const input = Buffer.concat([Buffer.from(`P6\n${width} ${height}\n255\n`), rgb]);
for (const [name, options] of Object.entries({
    '420': ['-sample', '2x2'], '444': ['-sample', '1x1'], '422': ['-sample', '2x1'],
    '440': ['-sample', '1x2'], '411': ['-sample', '4x1'], gray: ['-grayscale'], rgb: ['-rgb']
})) {
    for (const progressive of [false, true]) {
        const flags = progressive ? ['-progressive', '-restart', '3B'] : [];
        const jpeg = execFileSync('cjpeg', ['-quality', '87', ...options, ...flags], { input });
        writeFileSync(new URL(name + (progressive ? '-progressive' : '') + '.jpg', root), jpeg);
    }
}
const scan = new URL('scans.txt', root);
writeFileSync(scan, '0; 1; 2;\n');
writeFileSync(new URL('420-multi.jpg', root), execFileSync('cjpeg',
    ['-quality', '87', '-sample', '2x2', '-scans', fileURLToPath(scan)], { input }));
// The optional libjpeg helper regenerates the four-component fixtures.
if (process.env.IMAGE_CMYK_GENERATOR) {
    for (const name of ['cmyk', 'ycck'])
        writeFileSync(new URL(name + '.jpg', root), execFileSync(process.env.IMAGE_CMYK_GENERATOR,
            name === 'cmyk' ? [] : ['ycck']));
}
const browser = await chromium.launch();
try {
    const page = await browser.newPage();
    for (const alpha of [false, true]) {
        const url = await page.evaluate(alpha => {
            const canvas = document.createElement('canvas');
            canvas.width = 67;
            canvas.height = 179;
            const ctx = canvas.getContext('2d');
            const data = ctx.createImageData(canvas.width, canvas.height);
            for (let y = 0; y < canvas.height; y++) for (let x = 0; x < canvas.width; x++)
                data.data.set([x * 3, y, (x + y) % 256, alpha ? (x + y) % 256 : 255], (y * canvas.width + x) * 4);
            ctx.putImageData(data, 0, 0);
            return canvas.toDataURL('image/webp', 0.87);
        }, alpha);
        const file = Buffer.from(url.split(',')[1], 'base64');
        assert.ok(file.includes('VP8 '));
        if (alpha) assert.equal(file[file.indexOf('ALPH') + 8] & 3, 1);
        writeFileSync(new URL(alpha ? 'alpha.webp' : 'opaque.webp', root), file);
    }
} finally { await browser.close(); }
