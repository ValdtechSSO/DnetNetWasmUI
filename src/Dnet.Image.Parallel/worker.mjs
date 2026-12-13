import { open } from "./browser/Dnet.Image.Parallel.mjs";

let host, input, result, recycle, sharedOutput, prefix;
let sourceStride, rowLength;
const pixels = {
    copy(target) {
        if (sourceStride) {
            // Clip directly into the Wasm tile. The borrowed view and the
            // shared source are used only during this synchronous upload.
            const rows = target.byteLength / rowLength;
            if (input.length !== (rows - 1) * sourceStride + rowLength) throw Error("Incomplete region");
            for (let y = 0; y < rows; y++) {
                const from = y * sourceStride;
                target.set(input.subarray(from, from + rowLength), y * rowLength);
            }
            return;
        }
        if (target.byteLength !== input.length) throw Error("Incomplete input band");
        target.set(input);
        if (prefix) target.set(prefix);
    },
    snapshot(source) {
        if (sharedOutput) {
            if (source.byteLength !== sharedOutput.byteLength) throw Error("Unexpected output size");
            if (ArrayBuffer.isView(source)) sharedOutput.set(source);
            else source.copyTo(sharedOutput);
            return;
        }
        if (!recycle) {
            result = source.slice();
            return;
        }
        // The dispatcher transferred a private band. Its bytes are dead after
        // copy(), so return the cropped result in the same transferable buffer.
        result = input.subarray(0, source.byteLength);
        if (ArrayBuffer.isView(source)) result.set(source);
        else source.copyTo(result);
    }
};
function apply(steps, width, height) {
    host.load8(width, height);
    for (const step of steps) {
        if (step[0] === "gamma_correction") host.gamma8(step[2], step[3], step[4]);
        else host.apply8(...step);
    }
}

// Both tiles read the same private strip or shared source. Preserve the
// overlapping rows until load8 has copied them into the second WASM tile.
function tiled(data) {
    const { width, height, region, steps, offset, length } = data;
    const [rows, margin] = data.tiles;
    const source = input;
    const rowBytes = width * 4;
    const stride = region ? region[3] * 4 : rowBytes;
    const first = offset / stride;
    const count = length / stride;
    const cut = Math.floor(count / 2);
    const output = sharedOutput ?? source.subarray(0, length);
    const second = Math.min(height - rows, Math.max(0, first + cut - margin));
    // Only the leading edge can need a small scratch span when recycling.
    const overlap = sharedOutput ? 0 : Math.max(0, cut * stride - second * rowBytes);
    const saved = overlap ? source.slice(second * rowBytes, cut * stride) : null;
    for (let i = 0; i < 2; i++) {
        const from = i ? cut : 0, to = i ? count : cut;
        const start = i ? second : Math.min(height - rows, Math.max(0, first - margin));
        const pitch = sourceStride || rowBytes;
        input = source.subarray(start * pitch, (start + rows - 1) * pitch + rowBytes);
        prefix = i ? saved : null;
        apply(steps, width, rows);
        prefix = null;
        sharedOutput = output.subarray(from * stride, to * stride);
        const skip = first + from - start;
        if (region) host.region8(skip, to - from, region[2], region[3]);
        else host.read8(skip * stride, (to - from) * stride);
    }
    sharedOutput = data.sharedOutput;
    result = output;
}

self.onmessage = async ({ data }) => {
    try {
        if (data.init) {
            host = await open({ modules: { pixels } });
            if (data.profiles) host.profiles(...data.profiles);
            postMessage({});
            return;
        }
        const { bytes, width, height, operation, radius, alpha, offset, length } = data;
        input = bytes;
        sourceStride = data.sourceStride;
        rowLength = width * 4;
        sharedOutput = data.sharedOutput;
        if (data.tiles) tiled(data);
        else if (data.steps) {
            // A single preview band may include guard rows. In this case the
            // caller must receive an exact-sized allocation without those rows.
            recycle = data.recycle;
            apply(data.steps, width, height);
            if (data.region) host.region8(...data.region);
            else host.read8(offset, length);
        } else {
            // Reuse every private strip after upload, including ICC. A
            // single CMYK → RGB strip must still return an exact-size buffer.
            recycle = data.recycle;
            host.filter(width, height, operation, radius, alpha, offset, length);
        }
        if (sharedOutput) postMessage({ result: sharedOutput.length });
        else postMessage({ result }, [result.buffer]);
    } catch (error) {
        postMessage({ error: String(error) });
    } finally {
        input = result = sharedOutput = prefix = undefined;
    }
};
