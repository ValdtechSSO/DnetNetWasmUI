// One rule for the cards, history, aggregate and CSV. Compare the selected
// metric only. A 5 ms floor applies to the whole timed block, before division.
export const minimumMs = 5;
export const targetMs = 10;
export const maxBlockMs = 100;
const maxCalls = 64;
const memoryBudget = 64 * 1024 * 1024;

export function callsFor(id, warmup, inputBytes) {
    // Rust can return a view into an allocation that its next call overwrites.
    if (["to_image_data", "run", "selective_greyscale", "add_noise_rand", "pink_noise"].includes(id)) return 1;
    const bytes = Math.max(inputBytes, ...warmup.map(w => w.outputs[0].pixels.length));
    const limit = Math.max(1, Math.floor(memoryBudget / (2 * bytes)));
    const durations = warmup.map(w => w.total / 1e6);
    const fastest = Math.min(...durations), slowest = Math.max(...durations);
    // A very fast implementation must not force its slower peer into a
    // multi-second block. Single calls can still exceed the target.
    const timeLimit = Math.max(1, Math.floor(maxBlockMs / slowest));
    return Math.min(maxCalls, limit, timeLimit, fastest > 0 ? Math.ceil(targetMs / fastest) : maxCalls);
}

export function measureBlock(sample, calls) {
    const outputs = new Array(calls);
    const start = performance.now();
    for (let i = 0; i < calls; i++) outputs[i] = sample();
    const elapsed = performance.now() - start;
    const kernel = outputs.reduce((sum, output) => sum + output.kernelMs, 0);
    // Keep integer nanoseconds in exported block measurements so every decision
    // can be reproduced without rounding the per-call values shown on screen.
    const ns = ms => Math.round(ms * 1e6);
    return { outputs, kernel: ns(kernel), total: outputs[0].roundTripMs == null ? null : ns(elapsed) };
}

export function stats(samples, key, calls) {
    const values = samples.map(s => s[key]).filter(Number.isFinite).sort((a, b) => a - b);
    if (!values.length) return null;
    const mid = Math.floor(values.length / 2);
    const medianNs = (values[mid] + values[Math.floor((values.length - 1) / 2)]) / 2;
    const scale = 1e6 * calls;
    return { min: values[0] / scale, max: values.at(-1) / scale, median: medianNs / scale, medianNs };
}

export function verdict(record, key) {
    const { id, status, samples, calls, runs } = record;
    const times = samples.map(s => stats(s, key, calls));
    if (status !== "exact") return { times, outcome: "parity" };
    if (id === "run" || id === "to_image_data") return { times, outcome: "scope" };
    if (samples.some(s => s.length !== runs || s.some(t => !Number.isFinite(t[key]))))
        return { times, outcome: "missing" };
    const [rust, net] = times.map(t => t.medianNs);
    const min = Math.min(rust, net);
    if (min < minimumMs * 1e6) return { times, outcome: "resolution" };
    // A conservative descriptive margin, not a significance test.
    const close = Math.abs(rust - net) <= Math.max(100000 * calls, min / 20);
    return { times, outcome: close ? "close" : rust < net ? "rust" : "net", ratio: rust / net };
}

export function aggregate(records, key) {
    const counts = { net: 0, rust: 0, close: 0, resolution: 0, parity: 0, scope: 0, missing: 0 };
    const ratios = [];
    for (const record of records) {
        const { outcome, ratio } = verdict(record, key);
        counts[outcome]++;
        if (ratio) ratios.push(ratio);
    }
    ratios.sort((a, b) => a - b);
    const n = ratios.length;
    return { ...counts, n, ratio: n ? (ratios[Math.floor(n / 2)] + ratios[Math.floor((n - 1) / 2)]) / 2 : null };
}
