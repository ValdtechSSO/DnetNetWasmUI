import { compareRemaining } from "./remaining.mjs";
import { effects, filters, oil, checkOil, verifyEffects } from "./effects.mjs";
import { colourOperations, greyscaleOperation, greyscaleReference, verifyColours } from "./colours.mjs";
import { measureImage } from "./measure.mjs";
import { canvasImports } from "./canvas.mjs";
import { open } from "./browser/ImageBench.mjs";
import init, * as rust from "./_content/Dnet.NetWasm.ImageEditor/photon/photon_rs.js";

export function fixture(width, height) {
    const bytes = new Uint8Array(width * height * 4);
    let state = 0xcafe;
    for (let i = 0; i < bytes.length; i++) {
        state = (Math.imul(state, 1664525) + 1013904223) >>> 0;
        bytes[i] = state >>> 24;
    }
    return bytes;
}

export function check(actual, expected, label) {
    if (actual.length !== expected.length) throw Error(label + ": pixel buffer length differs");
    for (let i = 0; i < expected.length; i++)
        if (actual[i] !== expected[i]) throw Error(label + ": byte " + i + " expected " + expected[i] + ", got " + actual[i]);
}

const sample = measureImage.bind(null, rust);

function checkImage(actual, expected, label) {
    if (actual.width !== expected.width || actual.height !== expected.height)
        throw Error(label + ": expected " + expected.width + "x" + expected.height + ", got " + actual.width + "x" + actual.height);
    check(actual.pixels, expected.pixels, label);
}

export function median(values) {
    const sorted = values.toSorted((a, b) => a - b);
    const middle = Math.floor(sorted.length / 2);
    return sorted.length % 2 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
}

// Run outside the timed comparison, starting with a fresh module for the first draw.
export async function verifyRoboto(cmap) {
    await init();
    const { editorImports } = await import("./editor.mjs");
    const managed = await open({ modules: { editor: editorImports, canvas: canvasImports } });
    const groups = new DataView(new Uint8Array(cmap).buffer);
    const pixels = fixture(92, 52);
    let count = 0;
    try {
        for (let i = 0; i < groups.getUint32(12); i++) {
            const pos = 16 + 12 * i;
            for (let c = groups.getUint32(pos); c <= groups.getUint32(pos + 4); c++) {
                for (const name of ["draw_text", "draw_text_with_border"]) {
                    const args = [String.fromCodePoint(c) + "H", 8, 8, 30.25];
                    checkImage(sample(managed, name, args, pixels, 92, 52),
                        sample(rust, name, args, pixels, 92, 52), name + " U+" + c.toString(16));
                }
                count++;
            }
        }
        return count;
    } finally { await managed.close(); }
}

export async function run() {
    await init();
    const { editorImports, compareExports } = await import("./editor.mjs");
    const managed = await open({ modules: { editor: editorImports, canvas: canvasImports } });
    try {
        const remaining = await compareRemaining(managed, rust, fixture, check, median);
        const effectParity = verifyEffects(fixture, ([name, ...args], bytes, width, height) => {
            const original = sample(rust, name, args, bytes, width, height);
            const actual = sample(managed, name, args, bytes, width, height);
            if (name === "oil") return checkOil(actual, original, bytes, width, height, args);
            checkImage(actual, original, name + "(" + args + ") " + width + "x" + height);
        });
        const colours = verifyColours(fixture, ([name, ...args], bytes, width, height) => {
            const expected = name === "selective_greyscale"
                ? { width, height, pixels: greyscaleReference(bytes, args) }
                : sample(rust, name, args, bytes, width, height);
            checkImage(sample(managed, name, args, bytes, width, height), expected,
                name + "(" + args + ") " + width + "x" + height);
        });
        const operationParityCases = verifyOperations(managed);
        return { remaining, ...colours, effectParity, operationParityCases, ...measure(managed), ...await compareExports(managed, rust) };
    } finally {
        await managed.close();
    }
}

function measure(managed) {
    const cases = [
        ["alter_channel", 2, -32768], ["alter_red_channel", 255], ["alter_green_channel", -15],
        ["alter_blue_channel", 0], ["alter_two_channels", 0, 42, 0, -7], ["alter_two_channels", 2, -4, 1, 21],
        ["alter_channels", 12, -112, 78], ["remove_channel", 1, 127], ["remove_red_channel", 255],
        ["remove_green_channel", 0], ["remove_blue_channel", 120], ["swap_channels", 2, 0],
        ["swap_channels", 1, 1], ["invert"], ["box_blur"], ["resize", 2, 4, rust.SamplingFilter.Nearest], ["resize", 7, 3, rust.SamplingFilter.Nearest]
    ];
    let parityCases = 0;
    for (const [width, height] of [[1, 1], [2, 2], [7, 3], [16, 11]]) {
        const bytes = fixture(width, height);
        for (const [name, ...args] of cases) {
            const original = sample(rust, name, args, bytes, width, height);
            checkImage(sample(managed, name, args, bytes, width, height), original, name);
            parityCases++;
        }
    }

    const resizeFilters = ["Nearest", "Triangle", "CatmullRom", "Gaussian", "Lanczos3"];
    let resizeParityCases = 0;
    for (const [width, height, outWidth, outHeight] of [
        [1, 1, 7, 9], [9, 1, 1, 7], [1, 11, 13, 1], [6, 9, 6, 9], [7, 5, 7, 13],
        [7, 5, 3, 5], [13, 7, 4, 3], [37, 29, 1, 1], [3, 2, 8, 7], [17, 11, 5, 23],
        [131, 79, 83, 47], [511, 289, 311, 191], [379, 243, 1021, 613], [1920, 1080, 673, 379]
    ]) {
        const noise = fixture(width, height);
        // Hard transitions reveal negative lobes, clipping, transparent RGB and alpha interpolation.
        const edges = new Uint8Array(noise.length);
        for (let y = 0; y < height; y++) {
            for (let x = 0; x < width; x++) {
                const v = (x + y) % 2 === 0 ? 255 : 0;
                edges.set([v, 255 - v, x % 3 === 0 ? 255 : 0, y % 3 === 0 ? 127 : v], (y * width + x) * 4);
            }
        }
        for (const bytes of [noise, edges]) {
            for (const filter of resizeFilters) {
                const args = [outWidth, outHeight, rust.SamplingFilter[filter]];
                const label = filter + " " + width + "x" + height + " to " + outWidth + "x" + outHeight;
                const original = sample(rust, "resize", args, bytes, width, height);
                checkImage(sample(managed, "resize", args, bytes, width, height), original, label);
                resizeParityCases++;
            }
        }
    }

    const warmups = 2, repetitions = 10;
    const rows = [];
    for (const [width, height] of [[512, 512], [1280, 720]]) {
        const bytes = fixture(width, height);
        const operations = [["invert"], ["box_blur"]];
        for (const filter of resizeFilters) {
            operations.push(["resize", width / 2, height / 2, rust.SamplingFilter[filter]]);
            if (width === 512) operations.push(["resize", 777, 579, rust.SamplingFilter[filter]]);
        }
        for (const operation of operations) rows.push(time(operation, bytes, width, height));
    }

    const operations = [];
    const bytes = fixture(512, 512);
    const effectRows = effects.map(operation => time(operation, bytes, 512, 512));
    effectRows.push(time(oil, bytes, 512, 512));
    const filterRows = filters.map(operation => time(operation, bytes, 512, 512));
    const colours = colourOperations.map(operation => time(operation, bytes, 512, 512));
    const greyscale = time(greyscaleOperation, bytes, 512, 512);
    for (const operation of [...convolutions, ["gaussian_blur", 4], ["crop", 32, 48, 480, 464],
        ["fliph"], ["flipv"], ["shearx", -0.25], ["sheary", 0.25], ["rotate", 30],
        ["resample", 256, 256], ...padding(16), ["resize", 256, 256, rust.SamplingFilter.Lanczos3],
        ["crop_img_browser", 448, 416, 32, 48], ["resize_img_browser", 256, 192, rust.SamplingFilter.Lanczos3],
        ["compress", 85]]) {
        operations.push(time(operation, bytes, 512, 512));
    }
    operations.push(time(["seam_carve", 126, 95], fixture(128, 96), 128, 96));
    // Resolve sub-millisecond operations on a larger fixture without changing the single-call timers.
    const largeOperations = [];
    const large = fixture(1920, 1080);
    const largeEffects = [...effects, ...filters].map(operation => time(operation, large, 1920, 1080));
    const largeColours = colourOperations
        .filter(([name]) => ["gamma_correction", "mix_with_colour", "hue_rotate_hsl", "hue_rotate_hsv",
            "hue_rotate_lch", "hue_rotate_hsluv", "selective_color_convert", "selective_saturate"].includes(name))
        .map(operation => time(operation, large, 1920, 1080));
    for (const operation of [["crop", 32, 48, 1888, 1032], ["fliph"], ["flipv"], ["resample", 960, 540],
        ...padding(16), ["crop_img_browser", 1856, 984, 32, 48], ["gaussian_blur", 4], ["sobel_global"],
        ["sheary", 0.25], ["rotate", 30]]) {
        largeOperations.push(time(operation, large, 1920, 1080));
    }
    return {
        photon: "0.3.3", userAgent: navigator.userAgent, parityCases, resizeParityCases,
        warmups, repetitions, rows, operations, largeOperations, colours, largeColours, greyscale,
        effectRows, filterRows, largeEffects
    };

    function time([name, ...args], bytes, width, height) {
        const filter = name === "resize" ? rust.SamplingFilter[args[2]] : undefined;
        const reference = name === "selective_greyscale" ? { width, height, pixels: greyscaleReference(bytes, args) } : null;
        const samples = { rust: [], netwasm: [] };
        for (let i = 0; i < warmups + repetitions; i++) {
            const results = {};
            for (const key of i % 2 ? ["netwasm", "rust"] : ["rust", "netwasm"]) {
                const value = sample(key === "rust" ? rust : managed, name, args, bytes, width, height);
                results[key] = value;
                if (i >= warmups) samples[key].push({ kernelMs: value.kernelMs, roundTripMs: reference ? undefined : value.roundTripMs });
            }
            if (name === "oil") checkOil(results.netwasm, results.rust, bytes, width, height, args);
            else checkImage(results.netwasm, reference ?? results.rust, (filter ?? name) + " " + width + "x" + height + " -> " + args.slice(0, 2));
        }
        const medians = {};
        for (const [engine, values] of Object.entries(samples)) {
            medians[engine] = {
                kernelMs: median(values.map(value => value.kernelMs)),
                roundTripMs: reference ? undefined : median(values.map(value => value.roundTripMs))
            };
        }
        return { name, filter, width, height, args, medians, samples };
    }
}

const convolutions = [
    "noise_reduction", "sharpen", "edge_detection", "identity", "box_blur", "detect_horizontal_lines",
    "detect_vertical_lines", "detect_45_deg_lines", "detect_135_deg_lines", "laplace", "edge_one", "emboss",
    "sobel_horizontal", "sobel_vertical", "prewitt_horizontal", "sobel_global"
].map(name => [name]);

function padding(size) {
    return ["uniform", "left", "right", "top", "bottom"].map(side => ["padding_" + side, size, 12, 34, 56, 78]);
}

function verifyOperations(managed) {
    let count = 0;
    for (const [w, h] of [[1, 1], [1, 7], [2, 2], [7, 5], [16, 11], [65, 37]]) {
        const cases = [
            ...convolutions, ["fliph"], ["flipv"], ["crop", 0, 0, w, h], ["crop", w >> 1, h >> 1, w, h],
            ...padding(0), ...padding(3), ["resample", 0, 3], ["resample", 5, 9], ["resample", w + 3, 1],
            ...[-0.3, 0, 0.75].flatMap(s => [["shearx", s], ["sheary", s]]),
            ...[-90, -17.5, 0.5, 30, 45, 90, 180, 270, 360, 390].map(angle => ["rotate", angle]),
            ["seam_carve", w + 1, h + 1], ["seam_carve", Math.max(1, w - 3), Math.max(1, h - 2)],
            ["crop_img_browser", 3.75, 4.5, 0.5, 0.25], ["crop_img_browser", w, h, 0, 0],
            ...[1, 2, 3, 4, 5].map(filter => ["resize_img_browser", 5, filter % 2 ? 9 : 3, filter]),
            ...[1, 50, 82, 100].map(quality => ["compress", quality])
        ];
        if (Math.min(w, h) >= 2) cases.push(["gaussian_blur", 0], ["gaussian_blur", 1], ["gaussian_blur", 100]);
        for (const alpha of [null, 0, 255]) {
            const bytes = fixture(w, h);
            if (alpha !== null) for (let i = 3; i < bytes.length; i += 4) bytes[i] = alpha;
            for (const [name, ...args] of cases) {
                const label = name + "(" + args + ") " + w + "x" + h + " alpha=" + alpha;
                const original = sample(rust, name, args, bytes, w, h);
                checkImage(sample(managed, name, args, bytes, w, h), original, label);
                count++;
            }
        }
    }
    return count;
}
