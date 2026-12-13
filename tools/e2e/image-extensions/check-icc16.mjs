// Independent D50 oracle for the five generated ICC profiles. No transform tables or matrix inversion.
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';

const read = file => readFileSync(new URL('../../../artifacts/image/icc16/' + file, import.meta.url));
const clip = x => Math.min(1, Math.max(0, x));

function profile(id) {
    const data = read(id + '.icc');
    const tags = {};
    for (let i = 0; i < data.readUInt32BE(128); i++) {
        const p = 132 + i * 12;
        tags[data.toString('ascii', p, p + 4)] = data.readUInt32BE(p + 4);
    }
    const columns = ['rXYZ', 'gXYZ', 'bXYZ'].map(tag =>
        [8, 12, 16].map(offset => data.readInt32BE(tags[tag] + offset)));
    const trc = tags.rTRC;
    assert.equal(trc, tags.gTRC);
    assert.equal(trc, tags.bTRC);
    assert.equal(data.toString('ascii', trc, trc + 4), 'para');
    const type = data.readUInt16BE(trc + 8);
    assert.ok(type === 0 || type === 3 || type === 4);
    if (type === 4) assert.equal(data.readBigUInt64BE(trc + 32), 0n); // e = f = 0
    const [g, a = 1, b = 0, c = 1, d = 0] = Array.from({ length: type === 0 ? 1 : 5 },
        (_, i) => data.readInt32BE(trc + 12 + 4 * i) / 65536);
    return {
        columns,
        decode: x => clip(x < d ? c * x : (a * x + b) ** g),
        encode: y => clip(y < c * d ? y / c : (y ** (1 / g) - b) / a)
    };
}

function det([a, b, c], [d, e, f], [g, h, i]) {
    return a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
}

const grid = read('grid.rgba64le');
const profiles = [0, 1, 2, 3, 4].map(profile);
assert.equal(grid.length, 17 ** 3 * 8);
for (const browser of ['chromium', 'webkit']) {
    const actual = read('0/' + browser + '.rgba64le');
    assert.equal(actual.length, grid.length * profiles.length ** 2);
    let offset = 0, maximum = 0, differences = 0;
    for (const src of profiles) for (const dst of profiles) {
        const [r, g, b] = dst.columns;
        const denominator = det(r, g, b);
        for (let p = 0; p < grid.length; p += 8, offset += 8) {
            assert.equal(actual.readUInt16LE(offset + 6), grid.readUInt16LE(p + 6));
            const input = [0, 2, 4].map(k => src.decode(grid.readUInt16LE(p + k) / 65535));
            const xyz = [0, 1, 2].map(j => input.reduce((sum, x, k) => sum + x * src.columns[k][j], 0));
            const channels = [det(xyz, g, b), det(r, xyz, b), det(r, g, xyz)];
            for (let k = 0; k < 3; k++) {
                const expected = Math.round(dst.encode(clip(channels[k] / denominator)) * 65535);
                const delta = Math.abs(expected - actual.readUInt16LE(offset + 2 * k));
                maximum = Math.max(maximum, delta);
                if (delta) differences++;
            }
        }
    }
    console.log(JSON.stringify({ browser, rgbSamples: actual.length / 8 * 3, differences, maximum }));
    assert.ok(maximum <= 1);
}
