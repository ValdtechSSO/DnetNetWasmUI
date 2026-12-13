// Run after the AOT browser tests. Requires FFmpeg with AV1 and HEVC, plus libjxl or macOS ImageIO.
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';

const dir = fileURLToPath(new URL('../../../artifacts/image/encode/', import.meta.url));
const input = readFileSync(join(dir, 'source.rgba'));
if (input.length !== 64 * 64 * 4) throw Error('Expected the 64 × 64 RGBA benchmark input');
const decoders = execFileSync('ffmpeg', ['-hide_banner', '-decoders'], { encoding: 'utf8' });
const useImageIO = !/\b(?:libjxl|jpegxl)\b/.test(decoders);
if (useImageIO && process.platform !== 'darwin') throw Error('FFmpeg needs a JPEG XL decoder on this platform');

function decode(file, stream, pixelFormat) {
    return execFileSync('ffmpeg', ['-v', 'error', '-i', file, '-map', '0:' + stream,
        '-frames:v', '1', '-pix_fmt', pixelFormat, '-f', 'rawvideo', '-']);
}

for (const browser of ['chromium', 'webkit']) {
    for (const format of ['avif', 'heic', 'jxl']) {
        for (const mode of ['lossless', 'q85']) {
            const name = `${browser}-${mode}.${format}`;
            let file = join(dir, name);
            let actual;
            if (format === 'jxl') {
                if (useImageIO) {
                    execFileSync('sips', ['-s', 'format', 'png', file, '--out', file + '.png']);
                    file += '.png';
                }
                actual = decode(file, 0, 'rgba');
            } else {
                // Both HEIF writers emit the colour image first and the auxiliary alpha plane second.
                const rgb = decode(file, 0, 'rgb24');
                const alpha = decode(file, 1, 'gray');
                if (rgb.length !== 3 * alpha.length) throw Error(name + ' inconsistent colour and alpha sizes');
                actual = Buffer.alloc(4 * alpha.length);
                for (let i = 0; i < alpha.length; i++) {
                    rgb.copy(actual, 4 * i, 3 * i, 3 * i + 3);
                    actual[4 * i + 3] = alpha[i];
                }
            }
            if (actual.length !== input.length) throw Error(name + ' unexpected image size');
            let error = 0;
            for (let i = 0; i < actual.length; i++) {
                if (i % 4 === 3 && actual[i] !== input[i]) throw Error(name + ' alpha differs at byte ' + i);
                error += Math.abs(actual[i] - input[i]);
            }
            const mae = error / (3 * input.length / 4);
            if (mode === 'lossless' && error) throw Error(name + ' lossless pixels differ');
            console.log(name, 'alpha exact, mean absolute RGB error', mae.toFixed(3));
        }
    }
}
