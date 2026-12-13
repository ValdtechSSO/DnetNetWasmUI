import { callsFor, measureBlock } from "./benchmark.mjs";
import init, * as rust from "./reference/photon_rs.js";
import { open } from "./browser/DnetImageLab.mjs";
import { canvasImports, canTransferImageData } from "./canvas.mjs";
import { measureImage, measureHelper } from "./measure.mjs";
import { checkOil, greyscaleReference, noiseReference } from "./verification.mjs";
import { catalog, operations } from "./operations.mjs";

const helpers = new Set(["run", "get_image_data", "open_image", "putImageData", "to_image_data", "to_raw_pixels",
    "base64_to_image", "base64_to_vec", "blend", "watermark", "create_gradient"]);
const encoders = ["png", "jpeg", "webp"];
let engines;

async function initialize() {
    const rustModule = await init();
    // The generated page adapter hides the Wasm instance. Observe only its
    // startup, restore both entry points before any measured call, and avoid
    // attribution when more than one module was instantiated concurrently.
    const found = new Set();
    const restore = [];
    let managed;
    try {
        for (const key of ["instantiate", "instantiateStreaming"]) {
            const original = WebAssembly[key];
            if (typeof original !== "function" || !Object.getOwnPropertyDescriptor(WebAssembly, key)?.writable) continue;
            const observe = async (...args) => {
                const result = await original(...args);
                const memory = (result.instance ?? result).exports.memory;
                if (memory instanceof WebAssembly.Memory) found.add(memory);
                return result;
            };
            WebAssembly[key] = observe;
            restore.push(() => { if (WebAssembly[key] === observe) WebAssembly[key] = original; });
        }
        managed = await open({ modules: { canvas: canvasImports } });
    } finally {
        for (const reset of restore) reset();
    }
    const names = Object.keys(rust).filter(n => /^[a-z]/.test(n) && typeof rust[n] === "function"
        && n !== "default" && n !== "initSync");
    const ids = new Set(operations.map(op => op.id));
    if (names.length !== 148 || ids.size !== operations.length || ids.size !== names.length ||
        names.some(n => !ids.has(n) || typeof managed[n] !== "function"))
        throw Error("Catalog and engine exports differ.");
    const memories = [rustModule.memory, found.size === 1 ? [...found][0] : null];
    return { managed, capacity: i => memories[i]?.buffer.byteLength ?? null };
}

function encode(managed, { pixels, width, height }, format, quality = 95) {
    let image;
    try {
        const start = performance.now();
        if (managed) managed.load(pixels, width, height);
        else image = new rust.PhotonImage(pixels, width, height);
        const loaded = performance.now();
        const bytes = managed ? managed.encode(encoders.indexOf(format), quality) :
            format === "jpeg" ? image.get_bytes_jpeg(quality) : format === "png" ? image.get_bytes() : image.get_bytes_webp();
        const end = performance.now();
        return { pixels: bytes, width, height, kernelMs: end - loaded, roundTripMs: end - start };
    } finally { image?.free(); }
}

function prepare(data) {
    const { id, width: w, height: h, pixels: bytes, value } = data;
    const source = { w, h, bytes };
    if (id === "blend" || id === "watermark") {
        // Use the same horizontal reflection as a second image for both engines.
        const other = new Uint8Array(bytes.length);
        for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
            const i = (y * w + x) * 4, j = (y * w + w - x - 1) * 4;
            other[i] = bytes[j];
            other[i + 1] = bytes[j + 1];
            other[i + 2] = bytes[j + 2];
            other[i + 3] = id === "blend" ? bytes[j + 3] : bytes[j + 3] >> 1;
        }
        Object.assign(source, { other, otherWidth: w, otherHeight: h });
    }
    if (id.startsWith("base64_")) {
        const file = encode(null, data, value).pixels;
        if (file.toBase64) source.png = file.toBase64();
        else {
            let binary = "";
            for (let i = 0; i < file.length; i += 8192) binary += String.fromCharCode(...file.subarray(i, i + 8192));
            source.png = btoa(binary);
        }
    }
    return source;
}

function equal(a, b) {
    if (a.length !== b.length) return false;
    for (let i = 0; i < a.length; i++) if (a[i] !== b[i]) return false;
    return true;
}

// The pinned rand::thread_rng can trap, leaving the instance with a borrowed image.
// Probe a separate instance before invoking either random operation on the shared one.
const noiseAvailability = new Map();
async function probeNoise(id) {
    if (!noiseAvailability.has(id)) {
        const isolated = await import("./reference/photon_rs.js?" + id);
        await isolated.default();
        const probe = new isolated.PhotonImage(new Uint8Array(16), 2, 2);
        try {
            isolated[id](probe);
            probe.free();
            noiseAvailability.set(id, true);
        } catch (e) {
            if (!(e instanceof WebAssembly.RuntimeError)) throw e;
            noiseAvailability.set(id, false);
        }
    }
    return noiseAvailability.get(id);
}

export async function compare(data, progress) {
    const { managed, capacity } = await (engines ??= initialize());
    const { id, value, runs, width, height, pixels, filter } = data;
    const op = catalog.find(o => o.id === id);
    const args = op.args ? op.args(value, width, height, filter) : op.param ? [value] : [];
    const source = prepare(data);
    const noise = id === "add_noise_rand" || id === "pink_noise";
    const available = !noise || await probeNoise(id);
    const reuse = id === "to_image_data" && value === "Reutilizar" && canTransferImageData;
    const memory = [0, 1].map(i => !i && !available ? null : { before: capacity(i) });
    let released;
    const sample = original => {
        const engine = original ? rust : managed;
        if (op.mime) return encode(original ? null : managed, data, id, value);
        if (helpers.has(id)) {
            const { snapshot, ...result } = measureHelper(engine, original, [id, ...args], source, undefined, original ? undefined : released);
            if (!original && reuse) released = snapshot;
            return { width, height, ...result };
        }
        return measureImage(rust, engine, id, noise && !original ? [123] : args, pixels, width, height);
    };
    const reference = noise ? noiseReference(id, source, 123)
        : id === "selective_greyscale" ? greyscaleReference(pixels, args) : null;
    function inspect(a, b) {
        if (reference) {
            if (!equal(b.pixels, reference)) return "mismatch";
            return noise ? available ? "random" : "trap" : "reference";
        }
        if (a.width !== b.width || a.height !== b.height) return "mismatch";
        if (id === "to_image_data" && !equal(b.pixels, pixels)) return "mismatch";
        if (equal(a.pixels, b.pixels)) return "exact";
        if (id !== "oil") return "mismatch";
        try {
            const { different, tied } = checkOil(b, a, pixels, width, height, args);
            oil = { different, tied };
            return "ties";
        } catch { return "mismatch"; }
    }

    const samples = [[], []], results = [null, null], checks = [];
    let calls = 1, oil, failure;
    for (let i = 0; i <= runs; i++) {
        const blocks = [];
        for (const index of i % 2 ? [0, 1] : [1, 0]) {
            if (!index && !available) continue;
            const block = measureBlock(() => sample(index === 0), calls);
            blocks[index] = block;
            const bytes = capacity(index);
            if (i) samples[index].push({ kernel: block.kernel, total: block.total, bytes });
            else memory[index].warm = bytes;
        }
        if (!i) {
            calls = callsFor(id, blocks, pixels.byteLength);
        } else {
            const round = {};
            for (let j = 0; j < calls; j++) {
                const a = blocks[0]?.outputs[j], b = blocks[1].outputs[j];
                const status = inspect(a, b);
                round[status] = (round[status] ?? 0) + 1;
                if (status === "mismatch" && !failure) failure = { round: i, call: j + 1 };
                // Preserve the first failing output for the difference view even
                // if later calls pass. ImageData can be reused after inspection.
                if (failure?.round === i && failure.call === j + 1 || !failure && i === runs && j === calls - 1) {
                    [a, b].forEach((out, index) => {
                        if (out?.pixels) results[index] = id === "to_image_data"
                            ? { ...out, pixels: out.pixels.slice() } : out;
                    });
                }
            }
            checks.push(round);
        }
        progress({ progress: i, runs });
    }
    const status = failure ? "mismatch" : checks.some(c => c.ties) ? "ties" : Object.keys(checks[0])[0];
    return { results, samples, calls, checks, status, failure, oil, reuse, memory };
}
