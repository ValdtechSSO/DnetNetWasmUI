import { measureHelper as sample } from "./measure.mjs";
import { noiseReference } from "./verification.mjs";
export { sample };
import * as canvasHost from "./canvas.mjs";

const mono = [
    ["monochrome", 10, 87, 255], ["sepia"], ["grayscale"], ["grayscale_human_corrected"],
    ["desaturate"], ["decompose_min"], ["decompose_max"], ["grayscale_shades", 7],
    ["r_grayscale"], ["g_grayscale"], ["b_grayscale"], ["single_channel_grayscale", 3], ["threshold", 128]
];
const modes = "overlay over atop xor plus multiply burn difference soft_light screen hard_light dodge exclusion lighten darken fallback".split(" ");
const browser = [["run"], ["get_image_data"], ["putImageData"], ["open_image"], ["to_raw_pixels"], ["to_image_data"]];
const cases = [...mono, ["watermark", -5, 2], ["blend", "soft_light"], ["create_gradient"], ["apply_gradient"],
    ["draw_text", "Photon 0.3.3", 9, 20, 72], ["draw_text_with_border", "Photon 0.3.3", 9, 20, 72], ...browser];

export function input(rust, fixture, w, h, codecs = true) {
    const bytes = fixture(w, h);
    const other = fixture(w + 1, h + 1).reverse();
    const image = new rust.PhotonImage(bytes, w, h);
    try {
        const encoded = codecs ? {
            png: image.get_bytes().toBase64(), jpeg: image.get_bytes_jpeg(85).toBase64(),
            webp: image.get_bytes_webp().toBase64()
        } : {};
        return { w, h, bytes, other, ...encoded };
    } finally { image.free(); }
}

export async function compareRemaining(managed, rust, fixture, check, median) {
    let parityCases = 0;
    const noise = ["add_noise_rand", "pink_noise"];
    const all = [...cases, ["base64_to_vec"], ["base64_to_image"]];
    for (const [w, h] of [[1, 1], [2, 3], [7, 5], [65, 37], [257, 85]]) {
        const source = input(rust, fixture, w, h);
        const extra = [
            ["base64_to_image", source.jpeg], ["base64_to_image", source.webp],
            ...[0, 1, 2, 255].map(n => ["grayscale_shades", n]),
            ...[0, 1, 2].map(n => ["single_channel_grayscale", n]),
            ...[0, 255, 256].map(n => ["threshold", n]),
            ...[...modes, "soft light", "SoftLight", "hard light", "HARDLIGHT"].map(mode => ["blend", mode]),
            ["watermark", 0, 0], ["watermark", w, h], ["watermark", 1, -2],
            ["draw_text", "Ág fiño Ω!AbÉ", -3, 13, 39.75], ["draw_text_with_border", "Ág fiño Ω!AbÉ", -3, 13, 39.75],
            ...["", "AA", "AQ=", "abc", "+/8="].map(s => ["base64_to_vec", s])
        ];
        for (const op of [...all, ...extra]) {
            const expected = sample(rust, true, op, source);
            check(sample(managed, false, op, source).pixels, expected.pixels, op.join(" ") + " " + w + "x" + h);
            parityCases++;
        }
        for (const name of noise) check(sample(managed, false, [name, 123], source).pixels,
            noiseReference(name, source, 123), name);
    }

    for (const w of [83, 506, 632, 740, 926]) {
        const source = input(rust, fixture, w, 1, false);
        const op = ["create_gradient"];
        check(sample(managed, false, op, source).pixels, sample(rust, true, op, source).pixels, "gradient " + w);
        parityCases++;
    }
    for (const [w, png] of [
        [2, "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABEAYAAACksqPJAAAAGklEQVR4nGNg+C9ksvrsv///GWbODA1tYAAASDYIFuYqF/AAAAAASUVORK5CYII="],
        [3, "iVBORw0KGgoAAAANSUhEUgAAAAMAAAABAgMAAABmjvwnAAAACVBMVEUKCwwWGS1jxyCT5GLSAAAAAnRSTlMAaUL9FMQAAAAKSURBVHicY5AAAAAaABktiPQ2AAAAAElFTkSuQmCC"]
    ]) {
        const source = { w, h: 1, png };
        const op = ["base64_to_image"];
        check(sample(managed, false, op, source).pixels, sample(rust, true, op, source).pixels, "PNG " + w);
        parityCases++;
    }
    const alpha = input(rust, fixture, 16, 8, false);
    for (let i = 0; i < alpha.bytes.length; i += 4) {
        alpha.bytes[i + 3] = [0, 1, 254, 255][(i >> 2) % 4];
        const j = i + 4 * Math.floor(i / 64);
        alpha.other[j + 3] = [0, 1, 254, 255][(i >> 4) % 4];
        alpha.other[j] = 255;
        alpha.other[j + 1] = 0;
    }
    for (const op of [...modes.map(mode => ["blend", mode]), ["watermark", 0, 0]]) {
        check(sample(managed, false, op, alpha).pixels, sample(rust, true, op, alpha).pixels, "alpha " + op);
        parityCases++;
    }

    // Check an indexed PNG and a browser-generated subsampled JPEG as independent inputs.
    const logo = new Uint8Array(await (await fetch("./logo.png")).arrayBuffer());
    const photo = document.createElement("canvas");
    photo.width = 97;
    photo.height = 63;
    photo.getContext("2d").putImageData(new ImageData(new Uint8ClampedArray(fixture(97, 63)), 97, 63), 0, 0);
    for (const [w, h, png] of [[186, 186, logo.toBase64()], [97, 63, photo.toDataURL("image/jpeg", .91).split(",")[1]]]) {
        const op = ["base64_to_image"];
        const source = { w, h, png };
        check(sample(managed, false, op, source).pixels, sample(rust, true, op, source).pixels, "external " + w);
        parityCases++;
    }
    checkOwnership(managed, fixture, check);

    // Isolate each potential rand::thread_rng trap from the timed module.
    const failures = {};
    for (const name of noise) {
        const isolated = await import("./_content/Dnet.NetWasm.ImageEditor/photon/photon_rs.js?" + name);
        await isolated.default();
        // A trapped WASM call leaves a borrowed handle. Discard its isolated instance.
        const probe = new isolated.PhotonImage(fixture(2, 2), 2, 2);
        try {
            isolated[name](probe);
            probe.free();
        }
        catch (error) {
            if (!(error instanceof WebAssembly.RuntimeError)) throw error;
            failures[name] = error.message;
        }
    }

    function measure(op, source) {
        const name = op[0];
        const samples = failures[name] ? { netwasm: [] } : { rust: [], netwasm: [] };
        let released;
        for (let i = 0; i < 12; i++) {
            const keys = Object.keys(samples);
            const outputs = {};
            for (const key of i % 2 ? keys.reverse() : keys) {
                const original = key === "rust";
                const { pixels, kernelMs, roundTripMs, snapshot } = sample(original ? rust : managed, original,
                    op, source, canvasHost, original ? undefined : released);
                if (!original) released = snapshot;
                outputs[key] = pixels;
                if (i >= 2) samples[key].push({ kernelMs, roundTripMs });
            }
            if (!noise.includes(name)) check(outputs.netwasm, outputs.rust, op.join(" "));
        }
        const medians = {};
        for (const [key, values] of Object.entries(samples)) {
            medians[key] = { kernelMs: median(values.map(v => v.kernelMs)), roundTripMs: median(values.map(v => v.roundTripMs)) };
        }
        return { name, width: source.w, height: source.h, args: op.slice(1), medians, samples };
    }

    const source = input(rust, fixture, 512, 512);
    const rows = [...all, ...noise.map(name => [name, 0])].map(op => measure(op, source));
    const decoders = ["jpeg", "webp"].map(format =>
        ({ ...measure(["base64_to_image"], { ...source, png: source[format] }), format }));
    const large = input(rust, fixture, 1920, 1080, false);
    const largeRows = cases.slice(0, 19).map(op => measure(op, large));
    return { parityCases, noiseReferenceCases: noise.length * 5, failures, rows, largeRows, decoders };
}

// Borrowed memory is valid only for a synchronous call. No returned bytes may alias it.
function checkOwnership(managed, fixture, check) {
    const { canvases, imageData, canvasImports } = canvasHost;
    const bytes = fixture(17, 9);
    const input = bytes.slice();
    try {
        managed.load(input, 17, 9);
        input.fill(0);
        const previous = canvasHost.readPixels(managed);
        const snapshot = managed.to_image_data();
        const raw = managed.to_raw_pixels(snapshot);
        managed.invert();
        check(previous, bytes, "pixel snapshot after managed mutation");
        check(imageData[snapshot].data, bytes, "ImageData after managed mutation");
        imageData[snapshot].data.fill(0);
        check(raw, bytes, "raw pixels after ImageData mutation");

        // Upload twice at the same size, then change dimensions. The previous
        // ImageData must retain the original pixels across both replacements.
        const first = imageData.push(new ImageData(new Uint8ClampedArray(bytes), 17, 9)) - 1;
        managed.load_image_data(first);
        const saved = managed.to_image_data();
        imageData[first].data.fill(97);
        managed.load_image_data(first);
        check(canvasHost.readPixels(managed), imageData[first].data, "reused upload destination");
        const other = fixture(9, 17).reverse();
        const second = imageData.push(new ImageData(new Uint8ClampedArray(other), 9, 17)) - 1;
        managed.load_image_data(second);
        imageData[second].data.fill(0);
        if (managed.imageWidth() !== 9 || managed.imageHeight() !== 17) throw Error("ImageData dimensions were not updated");
        check(canvasHost.readPixels(managed), other, "resized upload destination");
        check(imageData[saved].data, bytes, "previous ImageData after reusing the destination");
        managed.load(bytes, 17, 9);

        const canvas = canvasImports.create(17, 9);
        managed.putImageData(canvas);
        const expected = canvases[canvas].getContext("2d").getImageData(0, 0, 17, 9).data;
        managed.open_image(canvas);
        imageData.at(-1).data.fill(0);
        canvases[canvas].getContext("2d").clearRect(0, 0, 17, 9);
        check(canvasHost.readPixels(managed), expected, "managed image after canvas and ImageData mutation");
    } finally {
        imageData.length = canvases.length = 0;
    }
}
