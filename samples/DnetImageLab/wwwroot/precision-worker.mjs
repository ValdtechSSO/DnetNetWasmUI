import { open } from "./precision/browser/ImagePrecision.mjs";

let host;
function snapshot() {
    return { width: host.width(), height: host.height(), bytes: host.pixels() };
}

self.onmessage = async ({ data }) => {
    try {
        host ??= await open();
        if (data.png) {
            const png = host.png();
            postMessage({ png }, [png.buffer]);
            return;
        }
        if (data.file) {
            if (data.scan) host.prepareScan();
            else host.prepare(data.file);
            const input = snapshot();
            postMessage({ input }, [input.bytes.buffer]);
        }
        for (const id of data.operations) {
            host.run(id);
            const warm = performance.now();
            host.run(id);
            const cost = performance.now() - warm;
            // Group fast calls in a block on coarse clocks. Avoid multiplying
            // large-frame allocations and report the exact divisor per row.
            const cap = Math.max(1, Math.floor(16777216 / (host.width() * host.height())));
            const calls = Math.min(64, cap, Math.max(1, Math.ceil(4 / Math.max(.0625, cost))));
            const ms = [];
            for (let i = 0; i < data.rounds; i++) {
                const start = performance.now();
                for (let j = 0; j < calls; j++) host.run(id);
                ms.push((performance.now() - start) / calls);
            }
            const result = snapshot();
            const words = new Uint16Array(result.bytes.buffer, result.bytes.byteOffset, result.bytes.length / 2);
            let low = 0, hash = 2166136261;
            for (let i = 0; i < words.length; i++) if (i % 4 !== 3 && words[i] % 257) low++;
            for (const byte of result.bytes) hash = Math.imul(hash ^ byte, 16777619);
            const digest = (hash >>> 0).toString(16).padStart(8, "0");
            const analysis = id === 21 ? { skewDegrees: host.detail() }
                : id === 22 ? { lines: host.detail() } : id === 23 ? { corners: host.detail() }
                : id === 28 ? { psnrDb: Number.isFinite(host.detail()) ? host.detail() : "Infinity", ssim: host.similarity() }
                : undefined;
            postMessage({ id, result, ms, calls, low, digest, analysis }, [result.bytes.buffer]);
        }
        postMessage({ done: true });
    } catch (error) {
        postMessage({ error: String(error) });
    }
};
