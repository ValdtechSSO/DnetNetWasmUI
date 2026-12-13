// Global alpha restoration depends on the sign of each directional response.
// A single nonzero response in another stripe changes the result everywhere.
function alphaMask(bytes, width, height) {
    const src = new Uint16Array(bytes.buffer, bytes.byteOffset, bytes.length / 2);
    const stride = 4 * width;
    let mask = 0;
    for (let y = 1; y < height - 1; ++y) {
        for (let i = y * stride + 7; i < (y + 1) * stride - 4; i += 4) {
            const diag = src[i + stride + 4] - src[i - stride - 4];
            const cross = src[i + stride - 4] - src[i - stride + 4];
            if (diag + cross + 2 * (src[i + stride] - src[i - stride]) > 0) mask |= 1;
            if (diag - cross + 2 * (src[i + 4] - src[i - 4]) > 0) mask |= 2;
            if (mask === 3) return mask;
        }
    }
    return mask;
}

const separable = new Set(["invert", "solarize", "adjust_contrast", "alter_channels", "tint", "gamma_correction",
    "neue", "lix", "ryo", "pastel_pink", "golden", "cali", "mix_with_colour"]);

// Validate the full plan before transferring any input. A later filter
// consumes the rows required by all earlier filters, so the halos add up.
function plan8(commands, width, height) {
    if (!Array.isArray(commands) || !commands.length) throw TypeError("Expected RGBA8 operations");
    let halo = 0, guard = 0;
    const steps = [];
    const colour = (r, g, b) => {
        if (![r, g, b].every(c => Number.isInteger(c) && c >= 0 && c <= 255))
            throw RangeError("Expected RGB bytes");
        return r << 16 | g << 8 | b;
    };
    for (const command of commands) {
        if (!Array.isArray(command)) throw TypeError("Expected a filter tuple");
        let [name, ...args] = command;
        if (typeof name !== "string") throw TypeError("Expected a filter name");
        const adjustment = /^(hue_rotate|lighten|darken|saturate|desaturate)_(hsl|hsv|lch|hsluv)$/.exec(name);
        if (adjustment) {
            name = adjustment[2];
            args.unshift(adjustment[1] === "hue_rotate" ? "shift_hue" : adjustment[1]);
        }
        let mode = "", radius = 0, amount = 0, rgb = 0, target = 0, length;
        switch (name) {
            case "gamma_correction":
                if (args.length !== 3 || !args.every(n => Number.isFinite(n) && Number.isFinite(Math.fround(n))))
                    throw RangeError("Invalid gamma values");
                steps.push([name, "", ...args]);
                continue;
            case "mix_with_colour": case "monochrome_tint": case "duotone_tint": case "duotone":
                rgb = colour(args[0], args[1], args[2]);
                length = name === "duotone" ? 6 : name === "mix_with_colour" ? 4 : 3;
                if (length === 6) target = colour(args[3], args[4], args[5]);
                if (length === 4) amount = args[3];
                break;
            case "filter":
                if (typeof args[0] !== "string") throw TypeError("Expected a preset");
                mode = args[0];
                if (mode === "firenze") halo++;
                length = 1;
                break;
            case "adjust_brightness": case "inc_brightness": case "dec_brightness":
                if (!Number.isInteger(args[0]) || args[0] < (name === "adjust_brightness" ? -255 : 0) || args[0] > 255)
                    throw RangeError("Invalid brightness");
                radius = name === "dec_brightness" ? -args[0] : args[0];
                name = "adjust_brightness";
                length = 1;
                // Photon leaves the final pixel unchanged. Include one extra
                // pixel on internal edges, also for the Firenze preset.
                halo++;
                break;
            case "firenze":
                halo++;
                length = 0;
                break;
            case "neue": case "lix": case "ryo": case "lofi": case "pastel_pink":
            case "golden": case "cali": case "dramatic": case "obsidian":
            case "duotone_violette": case "duotone_horizon": case "duotone_lilac": case "duotone_ochre":
                length = 0;
                break;
            case "alter_red_channel": case "alter_green_channel": case "alter_blue_channel":
            case "alter_channels": case "tint": case "monochrome":
                length = name.endsWith("_channel") ? 1 : 3;
                if (!args.every(n => Number.isInteger(n) && n >= (name.startsWith("alter_") ? -255 : 0) && n <= 255))
                    throw RangeError("Invalid channel amount");
                if (length === 3) [radius, rgb, target] = args;
                else if (name === "alter_red_channel") radius = args[0];
                else if (name === "alter_green_channel") rgb = args[0];
                else target = args[0];
                break;
            case "adjust_contrast": amount = args[0]; length = 1; break;
            case "invert": case "solarize": case "sepia": case "grayscale": case "grayscale_human_corrected":
            case "decompose_min": case "decompose_max": case "desaturate":
            case "r_grayscale": case "g_grayscale": case "b_grayscale":
                length = 0;
                break;
            case "gaussian_blur":
                if (!Number.isSafeInteger(args[0]) || args[0] < 0) throw RangeError("Invalid blur radius");
                radius = Math.max(0, Math.min(args[0], Math.floor(Math.min(width, height) / 2) - 1));
                halo += 3 * radius;
                length = 1;
                break;
            case "oil":
                if (width < 2 || height < 2 || !Number.isSafeInteger(args[0]) || args[0] < 1)
                    throw RangeError("Invalid oil dimensions or radius");
                radius = Math.min(args[0], Math.max(width, height));
                amount = args[1];
                halo += radius;
                guard = 1; // Oil excludes the first source row, even on an internal band.
                length = 2;
                break;
            case "hsl": case "hsv": case "lch": case "hsluv":
                [mode, amount] = args;
                if (!["shift_hue", "lighten", "darken", "saturate", "desaturate"].includes(mode))
                    throw RangeError("Invalid adjustment");
                length = 2;
                break;
            case "selective_hue_rotate": case "selective_lighten":
            case "selective_saturate": case "selective_desaturate":
            case "selective_greyscale": case "selective_color_convert":
                rgb = colour(args[0], args[1], args[2]);
                length = name === "selective_color_convert" ? 7 : name === "selective_greyscale" ? 3 : 4;
                if (length === 7) target = colour(args[3], args[4], args[5]);
                if (length !== 3) amount = args[length - 1];
                break;
            default: throw RangeError("Unknown RGBA8 filter");
        }
        if (args.length !== length || !Number.isFinite(amount) || !Number.isFinite(Math.fround(amount)))
            throw RangeError("Invalid filter arguments");
        steps.push([name.startsWith("alter_") ? "alter_channels" : name, mode, radius, amount, rgb, target]);
    }
    // Fuse only adjacent component-wise transforms. Grayscale and
    // spatial operations depend on other channels or neighbours.
    for (let i = 0; i < steps.length;) {
        const first = i;
        while (i < steps.length && separable.has(steps[i][0])) i++;
        if (i - first > 1)
            for (let j = first; j < i; j++) steps[j][1] = "map";
        i++;
    }
    return { steps, halo, guard };
}

// Reserve a logical core for the page when possible. A small preview or
// a very wide halo can cost more to split than it saves in parallel work.
function concurrency(pixels, expensive) {
    const budget = Math.max(1, (navigator.hardwareConcurrency || 2) - 1);
    const units = pixels / (expensive ? 750_000 : 1_500_000);
    return budget >= 8 && units >= 8 ? 8 : budget >= 4 && units >= 4 ? 4 :
        budget >= 2 && units >= 1 ? 2 : 1;
}

// One in-flight frame per pool. The caller retains the original byte array.
export async function openImagePool({ workers = "auto", profiles, prewarm = 0, idleMs = 30000 } = {}) {
    if (!Number.isInteger(prewarm) || prewarm < 0 || prewarm > 8 ||
        !Number.isInteger(idleMs) || idleMs < 0 || idleMs > 2147483647)
        throw RangeError("Invalid worker lifetime");
    const adaptive = workers === "auto";
    if (!adaptive && (!Number.isInteger(workers) || workers < 1 || workers > 8))
        throw RangeError("Use auto or 1–8 workers");
    if (profiles && (profiles.length !== 2 || !profiles.every(p => p instanceof Uint8Array)))
        throw TypeError("Supply source and destination ICC bytes");
    // A worker created later must see the same profiles as the first worker.
    profiles = profiles?.map(p => new Uint8Array(p));
    const slots = [];
    let closed = false, active, lastCount = 0, idleTimer, warmTimer;
    const warmLimit = adaptive ? Math.min(prewarm, Math.max(1, (navigator.hardwareConcurrency || 2) - 1)) : 0;

    function clearTimers() {
        clearTimeout(idleTimer);
        if (globalThis.cancelIdleCallback && warmTimer != null) globalThis.cancelIdleCallback(warmTimer);
        else clearTimeout(warmTimer);
    }

    function releaseLater() {
        if (closed || active || !adaptive || !idleMs) return;
        clearTimeout(idleTimer);
        idleTimer = setTimeout(() => {
            if (active || closed) return;
            // Keep a single initialized instance. Large frames can otherwise
            // pin high-water WASM heaps and JS transfer buffers indefinitely.
            for (const slot of slots.splice(1)) retire(slot, Error("Idle worker"));
            if (slots.length) slots[0].spare = undefined;
        }, idleMs);
    }

    function warmLater() {
        if (closed || active || slots.length >= warmLimit) return;
        const warm = async () => {
            if (closed || active) return;
            try {
                await ensure(Math.min(warmLimit, Math.max(1, slots.length * 2)));
            } catch {
                // A failed speculative worker must not poison a later request.
                if (!active && !closed) {
                    for (const slot of slots.splice(0)) retire(slot, Error("Preload failed"));
                }
                return;
            }
            if (slots.length < warmLimit) warmLater();
            else releaseLater();
        };
        warmTimer = globalThis.requestIdleCallback ? globalThis.requestIdleCallback(warm) : setTimeout(warm, 32);
    }

    function retire(slot, reason) {
        slot.worker.terminate();
        slot.reject?.(reason);
        slot.reject = undefined;
    }
    function close() {
        closed = true;
        clearTimers();
        for (const slot of slots.splice(0)) retire(slot, Error("Pool closed"));
    }
    function cancel() {
        if (!active) return;
        active.cancelled = true;
        active = undefined;
        // A synchronous WASM call cannot receive a stop message. Terminate
        // only busy slots. A replacement request can start immediately.
        for (let i = slots.length - 1; i >= 0; i--)
            if (slots[i].reject) retire(slots.splice(i, 1)[0], new DOMException("Cancelled", "AbortError"));
    }
    function send(slot, data) {
        return new Promise((resolve, reject) => {
            slot.reject = reject;
            slot.worker.onmessage = event => {
                slot.reject = undefined;
                if (event.data.error) reject(Error(event.data.error));
                else resolve(event.data.result);
            };
            slot.worker.onerror = e => reject(Error(e.message || "Dnet.Image worker failed"));
            slot.worker.onmessageerror = () => reject(Error("Invalid Dnet.Image worker message"));
            slot.worker.postMessage(data, data.bytes && !data.sharedOutput ? [data.bytes.buffer] : []);
        });
    }
    function provision(count) {
        while (slots.length < count) {
            const slot = { worker: new Worker(new URL("./browser/worker.mjs", import.meta.url), { type: "module" }) };
            slots.push(slot);
            slot.ready = send(slot, { init: true, profiles }).then(() => { slot.ready = null; });
            // A later constructor may throw synchronously before Promise.all.
            slot.ready.catch(() => {});
        }
    }

    async function ensure(count) {
        provision(count);
        // An idle preload and a foreground job can meet here. Never send
        // run messages to an instance whose boot handshake is outstanding.
        await Promise.all(slots.slice(0, count).map(slot => slot.ready));
    }
    try {
        if (adaptive) warmLater();
        else await ensure(workers);
    } catch (error) {
        close();
        throw error;
    }

    async function run(name, bytes, width, height, radius = 5, { signal } = {}) {
        if (closed || active) throw Error(closed ? "Pool closed" : "Pool busy");
        const operation = ["gaussian", "sobel", "cmyk", "rgb"].indexOf(name);
        if (operation < 0 || (operation >= 2 && !profiles)) throw Error("Unknown filter or missing ICC profiles");
        if (!(bytes instanceof Uint8Array) || bytes.byteOffset % 2 ||
            ![width, height].every(n => Number.isInteger(n) && n > 0 && n <= 32768) ||
            width * height > 67108864 || bytes.length !== width * height * 8)
            throw RangeError("Expected aligned four-channel 16-bit input");
        if (!Number.isSafeInteger(radius) || radius < 0) throw RangeError("Invalid radius");
        radius = Math.max(0, Math.min(radius, Math.floor(Math.min(width, height) / 2) - 1));
        const halo = operation === 0 ? 3 * radius : operation === 1 ? 1 : 0;
        const alpha = operation === 1 ? alphaMask(bytes, width, height) : -1;
        return dispatch(bytes, width, height, 0, height, halo, 0, 8, operation === 2 ? 6 : 8, { operation, radius, alpha }, signal);
    }

    async function run8(commands, bytes, width, height, {
        firstRow = 0, rowCount = height - firstRow, firstColumn = 0, columnCount = width - firstColumn,
        signal, shared = false, latest = false, compact = false
    } = {}) {
        if (closed || (active && !latest)) throw Error(closed ? "Pool closed" : "Pool busy");
        if (!(bytes instanceof Uint8Array) ||
            ![width, height].every(n => Number.isInteger(n) && n > 0 && n <= 32768) ||
            width * height > 67108864 || bytes.length !== width * height * 4)
            throw RangeError("Expected four-channel 8-bit input");
        if (!Number.isInteger(firstRow) || !Number.isInteger(rowCount) ||
            firstRow < 0 || rowCount < 1 || firstRow + rowCount > height)
            throw RangeError("Invalid preview rows");
        if (!Number.isInteger(firstColumn) || !Number.isInteger(columnCount) ||
            firstColumn < 0 || columnCount < 1 || firstColumn + columnCount > width)
            throw RangeError("Invalid preview columns");
        if (typeof compact !== "boolean") throw TypeError("Expected a boolean compact option");
        if (shared && (!globalThis.crossOriginIsolated || typeof SharedArrayBuffer !== "function" ||
            !(bytes.buffer instanceof SharedArrayBuffer)))
            throw TypeError("Shared processing requires an isolated page and a shared input buffer");
        const { steps, halo, guard } = plan8(commands, width, height);
        signal?.throwIfAborted();
        if (latest) cancel();
        return dispatch(bytes, width, height, firstRow, rowCount, halo, guard, 4, 4, { steps },
            signal, firstColumn, columnCount, shared, compact);
    }

    async function dispatch(bytes, width, height, firstRow, rows, halo, guard, inputSize, outputSize, plan,
        signal, firstColumn = 0, columns = width, shared = false, compact = false) {
        signal?.throwIfAborted();
        const expensive = plan.steps ? plan.steps.some(s => s[0] !== "gaussian_blur") : plan.operation >= 2;
        // A chain revisits the same area for each step. Account for up to
        // four passes so a narrow but costly preview can use a second slot.
        const work = rows * columns * Math.min(4, plan.steps?.length ?? 1);
        const preview = rows < height || columns < width;
        const limit = adaptive ? concurrency(preview && expensive ? work * 2 : work, expensive) : workers;
        const bands = Math.max(1, Math.floor(rows / Math.max(1, halo * 2)));
        let count = Math.min(limit, bands);
        if (adaptive) while (count & (count - 1)) count &= count - 1;
        const left = Math.max(0, firstColumn - halo - guard);
        const right = Math.min(width, firstColumn + columns + halo);
        const bandWidth = right - left;
        const stride = columns * outputSize;
        const job = {};
        const abort = () => { if (active === job) cancel(); };
        signal?.addEventListener("abort", abort, { once: true });
        clearTimers();
        active = job;
        lastCount = count;
        try {
            if (slots.length < count) provision(count);
            if (job.cancelled) throw new DOMException("Cancelled", "AbortError");
            if (closed) throw Error("Pool closed");
            // Subdivide large chains locally for one round trip per slot.
            // Compact transfers reuse a half-size buffer for the next band.
            // Shared sources already avoid the transferable allocation.
            const split = adaptive && count > 1 && plan.steps?.length > 1 &&
                rows * columns >= 7_000_000 && rows >= count * 8 * Math.max(1, halo);
            const waves = split && compact && !shared ? 2 : 1;
            const strips = count * waves;
            const bandRows = Math.min(height, Math.ceil(rows / strips) + 2 * halo + guard);
            const tiles = split && waves === 1 ? [Math.ceil(rows / (2 * count)) + 2 * halo + guard, halo + guard] : undefined;
            const output = shared ? new Uint8Array(new SharedArrayBuffer(rows * stride)) :
                count === 1 ? null : new Uint8Array(rows * stride);
            const results = await Promise.all(slots.slice(0, count).map(async (slot, i) => {
                for (let index = i; index < strips; index += count) {
                    if (job.cancelled || closed) throw new DOMException("Cancelled", "AbortError");
                    const first = firstRow + Math.floor(rows * index / strips);
                    const last = firstRow + Math.floor(rows * (index + 1) / strips);
                    const start = Math.min(height - bandRows, Math.max(0, first - halo - guard));
                    const end = start + bandRows;
                    const length = (last - first) * stride;
                    const at = (first - firstRow) * stride;
                    const size = bandRows * bandWidth * inputSize;
                    let input;
                    if (shared) {
                        input = bytes.subarray((start * width + left) * inputSize,
                            ((end - 1) * width + right) * inputSize);
                    } else {
                        input = slot.spare?.byteLength === size ? new Uint8Array(slot.spare) : new Uint8Array(size);
                        slot.spare = undefined;
                        if (bandWidth === width) input.set(bytes.subarray(start * width * inputSize, end * width * inputSize));
                        else for (let y = start; y < end; y++) {
                            const from = (y * width + left) * inputSize;
                            input.set(bytes.subarray(from, from + bandWidth * inputSize), (y - start) * bandWidth * inputSize);
                        }
                    }
                    // Build the transferable while the module loads. Each
                    // slot can start as soon as its own imports are ready.
                    if (slot.ready) {
                        await slot.ready;
                        if (job.cancelled || closed) throw new DOMException("Cancelled", "AbortError");
                    }
                    const result = await send(slot, {
                        ...plan, width: bandWidth, height: bandRows, bytes: input,
                        offset: (first - start) * stride, length,
                        region: columns === bandWidth ? undefined : [first - start, last - first, firstColumn - left, columns],
                        tiles,
                        recycle: count > 1 || size === length,
                        sharedOutput: shared ? output.subarray(at, at + length) : undefined,
                        sourceStride: shared && width !== bandWidth ? width * inputSize : 0
                    });
                    if ((shared ? result : result.length) !== length) throw Error("Incorrect output length");
                    if (shared) return;
                    if (!output) return result;
                    output.set(result, at);
                    if (result.buffer.byteLength === size) slot.spare = result.buffer;
                }
            }));
            if (job.cancelled) throw new DOMException("Cancelled", "AbortError");
            return output ?? results[0];
        } catch (error) {
            if (!job.cancelled) close();
            throw error;
        } finally {
            if (active === job) active = undefined;
            releaseLater();
            signal?.removeEventListener("abort", abort);
        }
    }
    return { run, run8, cancel, close, get workerCount() { return slots.length; }, get lastWorkerCount() { return lastCount; } };
}
