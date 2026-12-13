import { open } from "./browser/ImageBench.mjs";
import { canvasImports, readPixels } from "./canvas.mjs";
import { editorImports } from "./editor.mjs";
import { check, fixture, median } from "./bench.mjs";

const operations = ["histogram", "levels", "curves", "exposure", "temperature", "whiteBalance", "autoCrop", "sampleBalance"];

function input(w, h) {
    const bytes = fixture(w, h);
    const dx = Math.floor(w / 16), dy = Math.floor(h / 16);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
        const p = (y * w + x) * 4;
        if (x < dx || x >= w - dx || y < dy || y >= h - dy) {
            bytes.set([255, 254, 255, 255], p);
        } else {
            bytes[p + 2] >>= 1; // Give the automatic balance a warm cast to correct.
            bytes[p + 3] = 255;
        }
    }
    return { bytes, dx, dy };
}

// Scalar oracle for the fixed four knots used by PhotoRun. Evaluate the
// Hermite segments as cubic Bezier curves with equivalent control points.
function curve(x) {
    const slopes = [40 / 64, 176 / 128, 39 / 63];
    const join = (a, b) => 2 / (1 / a + 1 / b);
    const m = [slopes[0], join(slopes[0], slopes[1]), join(slopes[1], slopes[2]), slopes[2]];
    const xs = [0,64,192,255], ys = [0,40,216,255];
    const i = x < 64 ? 0 : x < 192 ? 1 : 2;
    const width = xs[i + 1] - xs[i], t = (x - xs[i]) / width, u = 1 - t;
    return Math.round(u ** 3 * ys[i] + 3 * u ** 2 * t * (ys[i] + m[i] * width / 3)
        + 3 * u * t ** 2 * (ys[i + 1] - m[i + 1] * width / 3) + t ** 3 * ys[i + 1]);
}

function verify(host) {
    const w = 257, h = 33;
    const { bytes, dx, dy } = input(w, h);
    const linear = b => b <= 10 ? b / 3294.6 : ((b / 255 + 0.055) / 1.055) ** 2.4;
    const encode = v => Math.min(255, Math.round(255 * (v <= 0.0031308 ? 12.92 * v : 1.055 * v ** (1 / 2.4) - 0.055)));
    const sums = [0,0,0], bins = new Uint32Array(1024);
    for (let x = dx + 1; x < w - dx - 1; x++)
        bytes[4 * (dy * w + x) + 3] = x;
    bytes[4 * ((dy + 2) * w + dx + 1) + 3] = 0;
    for (let i = 0; i < bytes.length; i += 4) {
        const a = bytes[i + 3];
        if (!a) continue;
        for (let c = 0; c < 3; c++) {
            sums[c] += linear(bytes[i + c]) * a;
            bins[256 * c + bytes[i + c]]++;
        }
        bins[768 + Math.round((2126 * bytes[i] + 7152 * bytes[i + 1] + 722 * bytes[i + 2]) / 10000)]++;
    }
    const balance = values => values.map(v => values.reduce((a, b) => a + b) / 3 / v);
    const gains = { exposure: [2 ** 0.75, 2 ** 0.75, 2 ** 0.75], temperature: [2 ** 0.35, 1, 2 ** -0.35],
        whiteBalance: balance(sums), sampleBalance: balance([145,130,115].map(linear)) };
    for (const [op, name] of operations.entries()) {
        host.load(bytes, w, h);
        host.photoRun(op);
        if (name === "histogram") {
            check(host.photoBins(), new Uint8Array(bins.buffer), "Histogram bins");
            check(readPixels(host), bytes, name);
        } else if (name === "autoCrop") {
            const width = w - 2 * dx, height = h - 2 * dy;
            if (host.imageWidth() !== width || host.imageHeight() !== height) throw Error("Auto crop dimensions");
            const actual = readPixels(host);
            for (let y = 0; y < height; y++) {
                const start = ((y + dy) * w + dx) * 4;
                check(actual.subarray(y * width * 4, (y + 1) * width * 4), bytes.subarray(start, start + width * 4), name);
            }
        } else {
            const expected = bytes.slice();
            for (let i = 0; i < bytes.length; i++) {
                const channel = i % 4;
                if (channel === 3) continue;
                const x = bytes[i];
                if (name === "levels") expected[i] = Math.round(4 + 246 * (Math.max(0, Math.min(1, (x - 16) / 219))) ** (1 / 1.2));
                else if (name === "curves") expected[i] = curve(x);
                else expected[i] = encode(linear(x) * gains[name][channel]);
            }
            check(readPixels(host), expected, name);
        }
    }
}

export async function photography() {
    const host = await open({ modules: { editor: editorImports, canvas: canvasImports } });
    try {
        verify(host);
        const results = [];
        for (const [width, height] of [[1920,1080], [3840,2160]]) {
            const { bytes } = input(width, height);
            const rows = operations.map(name => ({ name, width, height, samples: [] }));
            // Reload the same source outside the timer. Rotate order to spread GC and thermal effects.
            for (let pass = 0; pass < 20; pass++) {
                for (let i = 0; i < rows.length; i++) {
                    const op = (pass + i) % rows.length;
                    const start = performance.now();
                    host.load(bytes, width, height);
                    const loaded = performance.now();
                    host.photoRun(op);
                    const processed = performance.now();
                    if (op === 0) {
                        if (host.photoBins().length !== 4096) throw Error("Missing histogram");
                    } else {
                        const pixels = readPixels(host);
                        if (pixels.length !== host.imageWidth() * host.imageHeight() * 4) throw Error("Truncated result");
                    }
                    const end = performance.now();
                    if (pass >= 4) rows[op].samples.push({ kernelMs: processed - loaded, totalMs: end - start });
                }
            }
            for (const row of rows) {
                row.kernelMs = median(row.samples.map(s => s.kernelMs));
                row.totalMs = median(row.samples.map(s => s.totalMs));
                results.push(row);
            }
        }
        return results;
    } finally { await host.close(); }
}
