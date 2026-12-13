import { open } from "./Dnet.Image.Worker.mjs";

// A processor and its borrowed views belong to a single editor or worker.
// Only independent snapshots can leave the synchronous Wasm call.
export async function createProcessor() {
    let pixels, snapshot, context, retained;
    const parts = [];
    function file() {
        if (!parts.length) return snapshot;
        if (!snapshot) return parts.splice(0); // JPEG and WebP include their headers in the first part.
        // The fixed header and trailer share a buffer. The compressed IDAT
        // bytes between them can be transferred without concatenation.
        const result = [snapshot.subarray(0, 41), ...parts, snapshot.subarray(41)];
        parts.length = 0;
        return result;
    }
    const host = await open({ modules: { pixels: {
        copy(destination) {
            if (destination.byteLength !== pixels.byteLength) throw Error("Incomplete RGBA buffer");
            destination.set(pixels);
        },
        rows(first, count, destination) {
            const { data } = context.getImageData(0, first, context.canvas.width, count);
            destination.set(new Uint8Array(data.buffer, data.byteOffset, data.byteLength));
        },
        filePart(source) { parts.push(source.slice()); },
        snapshot(source) { snapshot = source.slice(); }
    } } });
    return {
        run(type, args, buffer, source) {
            pixels = buffer ? new Uint8Array(buffer) : null;
            context = source;
            try {
                switch (type) {
                    case "frame": {
                        const [sourceWidth, sourceHeight, width, height, format, quality] = args;
                        host.prepare(sourceWidth, sourceHeight, width, height, height, true, false);
                        host.reduce(0, height, pixels.length);
                        host.encode(width, height, format, quality);
                        return snapshot;
                    }
                    case "prepare": {
                        parts.length = 0;
                        const ranges = host.prepare(...args.slice(0, 6), args[9] === true);
                        // A dedicated encoder owns the incoming transfers. Reuse
                        // them for the VP8L output pass without a second resize.
                        // Larger outputs keep the bounded predictor prefix.
                        const keep = args[9] === true && args[6] === 2 && !args[8] &&
                            args[2] * args[3] * 4 <= 8 * 1024 * 1024;
                        retained = keep ? [] : null;
                        const start = args.length > 6 ? host.beginBands(args[6], args[7], args[8], keep) : 0;
                        return { ranges, start };
                    }
                    case "append":
                        host.appendBand(...args);
                        if (retained) retained.push({ args, pixels });
                        return true;
                    case "localBands": {
                        const [sw, sh, width, height, step, format, quality] = args;
                        const ranges = host.prepare(sw, sh, width, height, step, false, false);
                        for (let pass = 0; pass <= 1; pass++) {
                            parts.length = 0;
                            const start = host.beginBands(format, quality, pass === 1, false);
                            for (let y = start, i = start / step * 2; y < height; y += step, i += 2)
                                host.localBand(y, Math.min(step, height - y), ranges[i], ranges[i + 1]);
                            if (host.endBands()) return file();
                        }
                        throw Error("Image replay failed");
                    }
                    case "reduce":
                        host.reduce(...args, pixels.length);
                        return snapshot ?? true;
                    case "encode":
                        if (args.length) host.encode(...args);
                        else if (!host.endBands()) {
                            parts.length = 0;
                            if (!retained) return true;
                            host.beginBands(2, 0, true, true);
                            for (const band of retained) {
                                pixels = band.pixels;
                                host.appendBand(...band.args);
                            }
                            retained = null;
                            if (!host.endBands()) throw Error("Incomplete VP8L replay");
                        }
                        return file();
                    case "edit":
                        host.edit(...args);
                        return snapshot;
                    case "localExport": host.localExport(...args); return snapshot;
                    default: throw Error("Unknown editor operation");
                }
            } catch (error) {
                retained = null;
                parts.length = 0;
                throw error;
            } finally { pixels = snapshot = context = undefined; }
        },
        close() { return host.close(); }
    };
}

if (typeof document === "undefined") {
    const ready = createProcessor();
    // Startup can fail before the first request. The handler forwards the
    // same rejection when it arrives so the page can use its local fallback.
    ready.catch(() => {});
    self.onmessage = async ({ data }) => {
        try {
            const result = (await ready).run(data.type, data.args, data.buffer);
            const transfers = data.type === "encode" && Array.isArray(result) ? [...new Set(result.map(part => part.buffer))] :
                result.buffer ? [result.buffer] : [];
            // Return consumed strips to the allocating realm. Otherwise each
            // reducer can retain a separate backlog of detached canvas data.
            const input = data.returnInput && data.type === "reduce" ? data.buffer : null;
            if (input) transfers.push(input);
            self.postMessage({ result, input }, transfers);
        } catch (error) {
            self.postMessage({ error: String(error) });
        }
    };
}
