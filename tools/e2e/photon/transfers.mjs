import init, * as rust from "./_content/Dnet.NetWasm.ImageEditor/photon/photon_rs.js";
import { open } from "./browser/PhotonBench.mjs";
import { fixture, check, median } from "./bench.mjs";
import { input, sample } from "./remaining.mjs";
import { editorImports } from "./editor.mjs";
import * as canvas from "./canvas.mjs";

function ramp(width, height) {
    const bytes = new Uint8Array(width * height * 4);
    for (let y = 0, i = 0; y < height; y++) for (let x = 0; x < width; x++) {
        bytes[i++] = x >> 2;
        bytes[i++] = y >> 2;
        bytes[i++] = (x + y) >> 3;
        bytes[i++] = (x ^ y) & 255;
    }
    return bytes;
}

function measure(engines, source, pattern, name, format) {
    const keys = Object.keys(engines);
    const samples = Object.fromEntries(keys.map(key => [key, []]));
    const data = format ? { ...source, png: source[format] } : source;
    const released = {};
    for (let i = 0; i < 15; i++) {
        const results = {};
        const start = i % keys.length;
        const order = keys.slice(start).concat(keys.slice(0, start));
        if (keys.length === 3 && i % 2) order.reverse();
        for (const key of order) {
            const { api, bindings } = engines[key];
            const { pixels, kernelMs, roundTripMs, snapshot } = sample(api, key === "rust", [name], data, bindings, released[key]);
            released[key] = snapshot;
            results[key] = pixels;
            if (i >= 3) samples[key].push({ kernelMs, roundTripMs });
        }
        for (const key of keys.slice(1)) check(results[key], results.rust, [pattern, name, format, key].join(" "));
    }
    const medians = {};
    for (const [key, values] of Object.entries(samples)) {
        medians[key] = { kernelMs: median(values.map(v => v.kernelMs)), roundTripMs: median(values.map(v => v.roundTripMs)) };
    }
    return { name, format, pattern, width: source.w, height: source.h, samples, medians };
}

export async function compare(includeBaseline) {
    await init();
    const modules = bindings => ({ modules: { editor: editorImports, canvas: bindings.canvasImports } });
    const managed = await open(modules(canvas));
    const engines = { rust: { api: rust }, netwasm: { api: managed } };
    try {
        if (includeBaseline) {
            const bindings = await import("./before/canvas.mjs");
            const previous = await import("./before/browser/PhotonBench.mjs");
            // Older builds required both editor imports at startup. Transfers never use them.
            const unused = () => { throw Error("Unexpected editor call during transfer benchmark"); };
            const options = modules(bindings);
            options.modules.editor = { ...editorImports, exportImage: unused, getResult: unused };
            engines.before = { api: await previous.open(options), bindings };
        }
        const rows = [];
        for (const [w, h, pattern, make] of [[512, 512, "noise", fixture], [1920, 1080, "ramp", ramp]]) {
            const source = input(rust, make, w, h);
            for (const name of ["get_image_data", "open_image", "putImageData", "to_image_data", "to_raw_pixels", "base64_to_vec"])
                rows.push(measure(engines, source, pattern, name));
            for (const format of ["png", "jpeg", "webp"])
                rows.push(measure(engines, source, pattern, "base64_to_image", format));
        }
        return rows;
    } finally {
        await engines.before?.api.close();
        await managed.close();
    }
}
