export function noiseReference(name, { bytes, w, h }, state) {
    const p = bytes.slice();
    const random = () => ((state = (Math.imul(state, 1664525) + 1013904223) >>> 0) / 4294967296);
    for (let x = 0; x < w; x++) for (let y = 0; y < h; y++) {
        const i = (y * w + x) * 4;
        if (name === "add_noise_rand") {
            const offset = Math.floor(random() * 150);
            for (let c = i; c < i + 4; c++) p[c] = Math.min(255, p[c] + offset);
        } else {
            p[i] = Math.min(255, p[i] * 0.99 * (0.6 + random() * 0.6));
            p[i + 1] = Math.min(255, p[i + 1] * 0.99 * (0.6 + random() * 0.1));
            p[i + 2] = Math.min(255, p[i + 2] * 0.99 * (0.6 + random() * 0.4));
            p[i + 3] = 255;
        }
    }
    return p;
}

// Photon 0.3.3 takes ownership of the greyscale input and discards the result.
// Independently evaluate its Lab distance and f32 grey weights for the selected fixtures.
export function greyscaleReference(bytes, rgb) {
    function linear(x) {
        const c = x / 255;
        return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
    }
    function axis(c) {
        return c > (6 / 29) ** 3 ? Math.cbrt(c) : c * (841 / 108) + 4 / 29;
    }
    function lab(r, g, b) {
        const x = axis((0.4124564 * r + 0.3575761 * g + 0.1804375 * b) / 0.95047);
        const y = axis(0.2126729 * r + 0.7151522 * g + 0.0721750 * b);
        const z = axis((0.0193339 * r + 0.1191920 * g + 0.9503041 * b) / 1.08883);
        return [116 * y - 16, 500 * (x - y), 200 * (y - z)];
    }
    const [l, a, b] = lab(...rgb.map(linear));
    const pixels = bytes.slice();
    const f = Math.fround;
    for (let i = 0; i < pixels.length; i += 4) {
        const [pl, pa, pb] = lab(linear(bytes[i]), linear(bytes[i + 1]), linear(bytes[i + 2]));
        if (Math.floor(Math.hypot(pl - l, pa - a, pb - b)) + 1 <= 30) continue;
        const grey = f(f(f(bytes[i] * f(0.3)) + f(bytes[i + 1] * f(0.59))) + f(bytes[i + 2] * f(0.11)));
        pixels.set([grey, grey, grey, 255], i);
    }
    return pixels;
}


// Rust's HashMap iteration can select any maximally populated bin in a tie.
// Enumerate the neighbourhood directly, independently of the C# sliding histogram.
export function checkOil(managed, rust, bytes, width, height, [radius, intensity]) {
    for (const image of [managed, rust]) {
        if (image.width !== width || image.height !== height || image.pixels.length !== bytes.length)
            throw Error("oil: dimensions differ");
    }
    // Reuse storage across pixels. A Map per neighbourhood would create
    // millions of maps and arrays for every measured oil image.
    const size = Math.ceil(intensity) + 1;
    const bins = new Uint32Array(4 * size);
    const touched = new Uint32Array(size);
    function matches(pixels, i, offset, peak) {
        return pixels[i + 3] === 255 &&
            pixels[i] === Math.floor(bins[offset] / peak) &&
            pixels[i + 1] === Math.floor(bins[offset + 1] / peak) &&
            pixels[i + 2] === Math.floor(bins[offset + 2] / peak);
    }
    let tied = 0, different = 0;
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            let peak = 0, count = 0;
            for (let row = Math.max(1, y - radius); row <= Math.min(height - 1, y + radius); row++) {
                for (let col = Math.max(1, x - radius); col <= Math.min(width - 1, x + radius); col++) {
                    const p = (row * width + col) * 4;
                    const key = Math.round((bytes[p] + bytes[p + 1] + bytes[p + 2]) / 3 * intensity / 255);
                    const offset = key * 4;
                    if (!bins[offset + 3]) touched[count++] = offset;
                    for (let c = 0; c < 3; c++) bins[offset + c] += bytes[p + c];
                    peak = Math.max(peak, ++bins[offset + 3]);
                }
            }
            const i = (y * width + x) * 4;
            let winners = 0, first = Infinity, correctManaged = false, correctRust = false;
            for (let j = 0; j < count; j++) {
                const offset = touched[j];
                if (bins[offset + 3] === peak) {
                    winners++;
                    if (offset < first) {
                        first = offset;
                        correctManaged = matches(managed.pixels, i, offset, peak);
                    }
                    correctRust ||= matches(rust.pixels, i, offset, peak);
                }
                for (let c = 0; c < 4; c++) bins[offset + c] = 0;
            }
            if (!correctManaged || !correctRust)
                throw Error("oil: invalid winner at " + x + "," + y + " netwasm=" + correctManaged + " rust=" + correctRust);
            if (winners > 1) tied++;
            if (managed.pixels[i] !== rust.pixels[i] || managed.pixels[i + 1] !== rust.pixels[i + 1] ||
                managed.pixels[i + 2] !== rust.pixels[i + 2]) different++;
        }
    }
    return { unique: width * height - tied, tied, different };
}
