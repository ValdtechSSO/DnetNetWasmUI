// Run after the AOT tests. Compare browser exports with the upstream RGBA16LE reference digests.
import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';

const dir = fileURLToPath(new URL('../../../artifacts/image/hdr/', import.meta.url));
const decoders = execFileSync('ffmpeg', ['-hide_banner', '-decoders'], { encoding: 'utf8' });
const useImageIO = !/\b(?:libjxl|jpegxl)\b/.test(decoders);
if (useImageIO && process.platform !== 'darwin') throw Error('A JPEG XL decoder is required');

function decode(file, stream, pixelFormat) {
    return execFileSync('ffmpeg', ['-v', 'error', '-i', file, '-map', '0:' + stream,
        '-frames:v', '1', '-pix_fmt', pixelFormat, '-f', 'rawvideo', '-']);
}

function decodeHeif(file, bits) {
    // Read native planes directly. Asking FFmpeg to rescale to 16 bits may use a left shift.
    const rgb = decode(file, 0, 'gbrp' + bits + 'le');
    const alpha = decode(file, 1, 'gray' + bits + 'le');
    if (rgb.length !== 3 * alpha.length) throw Error('Inconsistent colour and alpha sizes');
    const max = 2 ** bits - 1;
    const rgba = Buffer.alloc(4 * alpha.length);
    for (let i = 0; i < alpha.length; i += 2) {
        const samples = [rgb.readUInt16LE(i + 2 * alpha.length), rgb.readUInt16LE(i),
            rgb.readUInt16LE(i + alpha.length), alpha.readUInt16LE(i)];
        samples.forEach((v, c) => rgba.writeUInt16LE(Math.round(v * 65535 / max), 4 * i + 2 * c));
    }
    return rgba;
}

function decodeJxl(file) {
    if (useImageIO) {
        execFileSync('sips', ['-s', 'format', 'png', file, '--out', file + '.png']);
        file += '.png';
    }
    return decode(file, 0, 'rgba64le');
}

for (const browser of ['chromium', 'webkit']) {
    for (const [name, depth, sha256] of [
        ['lossless-rgba10.avif', 10, 'e5ad04c08876c313219ed4454f1ad82a34242c3a71bd35d2edcfcb83242e8f56'],
        ['lossless-rgba12.heic', 12, '039ba76c2cfc229bcced0ca8e8116cb0ab0c1d0b7adc07b33810cfec19cc9818'],
        ['lossless-rgba16.jxl', 16, 'ed76bbacd9dea331903d3828e82b7dc0547d867709fd97d7860fc48d7f120ff2'],
        ['color-rec2100-pq.jxl', 16, '655132338cc056239e0a413fa829889baed5c6ee6ded78c6fb6430e265679a72']
    ]) {
        const file = join(dir, browser + '-' + name);
        const pixels = depth === 16 ? decodeJxl(file) : decodeHeif(file, depth);
        const hash = createHash('sha256').update(pixels).digest('hex');
        if (hash !== sha256) throw Error(browser + ' ' + name + ' RGBA16LE differs, got ' + hash);
        console.log(browser, name, 'exact RGBA16LE');
    }
}
