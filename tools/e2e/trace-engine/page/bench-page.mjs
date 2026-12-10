// The measuring code of the trace engine benchmark: the same file for every build. A build's page opens its runtime, hands the
// engine's operations to run() as plain functions and leaves the promise in window.benchResult, which bench.mjs awaits.
// It does what the trace viewer's worker does (samples/Dnet.NetWasm.TraceViewer/wwwroot/browser/workers/TraceViewer.Engine/
// dispatch.mjs): the file in 4 MiB slices to feed(), then finish(), then select + flame + hotMethods + tree per selection.
const SLICE = 4 << 20;
const PIXELS = 1200;      // the flame graph's width: boxes narrower than half a pixel are left out
const MAX_ROWS = 5000;    // the call tree's rows, as the viewer asks
const BUCKETS = 400;      // the timeline's slices

// FNV-1a over a result's bytes: every build must give the same answers.
function fingerprint(values) {
    const numbers = values instanceof Float64Array ? values : Float64Array.from(values);
    const bytes = new Uint8Array(numbers.buffer, numbers.byteOffset, numbers.byteLength);
    let hash = 0x811c9dc5;
    for (let i = 0; i < bytes.length; i++) hash = Math.imul(hash ^ bytes[i], 0x01000193);
    return `${numbers.length}:${(hash >>> 0).toString(16).padStart(8, "0")}`;
}

// Only the calls into the engine are timed: slicing the file is the browser's work and the same for every build.
async function load(engine, blob) {
    const started = performance.now();
    engine.reset();
    let readMs = 0, chunks = 0;
    for (let at = 0; at < blob.size; at += SLICE) {
        const chunk = new Uint8Array(await blob.slice(at, at + SLICE).arrayBuffer());
        const before = performance.now();
        const counts = engine.feed(chunk);
        readMs += performance.now() - before;
        if (counts[3] !== 0) throw new Error(`the engine could not read the trace: ${engine.readFailure()}`);
        chunks++;
    }
    const before = performance.now();
    const described = engine.finish();
    const buildMs = performance.now() - before;
    if (described === "") throw new Error(`the engine could not read the trace: ${engine.readFailure()}`);
    return { readMs, buildMs, wallMs: performance.now() - started, chunks, summary: JSON.parse(described) };
}

// One selection, every view: the viewer's "query".
function query(engine, from, to) {
    const before = performance.now();
    const selection = engine.select(-1, from, to, false);
    const flame = engine.flame(0, selection[0] / (PIXELS * 2), 0, selection[0]);
    const hot = engine.hotMethods();
    const tree = engine.tree(MAX_ROWS);
    return { ms: performance.now() - before, selection, flame, hot, tree };
}

const answers = result => ({
    selectionMs: result.selection[0], samples: result.selection[1],
    flame: fingerprint(result.flame), hot: fingerprint(result.hot), tree: fingerprint(result.tree),
});

export async function run(open) {
    try {
        const options = new URLSearchParams(location.search);
        const steady = Number(options.get("steady") ?? 20), rangeMs = Number(options.get("range") ?? 15000);

        const engine = await open();
        engine.reset();   // the first call into C#
        const readyMs = performance.now();   // since the navigation started

        const blob = await (await fetch("/__bench/trace")).blob();
        const first = await load(engine, blob);
        const duration = first.summary.durationMs;
        // 15 s from the middle of the trace; a trace too short for that gives a sixth of itself.
        const span = duration >= rangeMs * 2 ? rangeMs : duration / 6;
        const from = (duration - span) / 2, to = from + span;

        const whole = query(engine, 0, 1e300);
        const range = query(engine, from, to);
        let before = performance.now();
        const lanes = engine.timeline(BUCKETS);
        const timelineMs = performance.now() - before;

        // The same two selections again and again, as when the user drags a range: what a warmed-up engine does.
        const wholeSteady = [], rangeSteady = [], timelineSteady = [];
        for (let i = 0; i < steady; i++) {
            wholeSteady.push(query(engine, 0, 1e300).ms);
            rangeSteady.push(query(engine, from, to).ms);
            before = performance.now();
            engine.timeline(BUCKETS);
            timelineSteady.push(performance.now() - before);
        }

        // The chunks again while the reader is at the end of the trace, where it ignores them: what handing the bytes to C# costs
        // without reading them. Only a complete trace allows this (a file cut short would go on being read).
        let transferMs = null;
        if (first.summary.complete) {
            transferMs = 0;
            for (let at = 0; at < blob.size; at += SLICE) {
                const chunk = new Uint8Array(await blob.slice(at, at + SLICE).arrayBuffer());
                before = performance.now();
                engine.feed(chunk);
                transferMs += performance.now() - before;
            }
        }

        // The same file once more in the same page: a second trace opened without reloading.
        const second = await load(engine, blob);
        const again = query(engine, 0, 1e300);

        const s = first.summary;
        return {
            ok: true,
            isolated: globalThis.crossOriginIsolated === true,
            bytes: blob.size, chunks: first.chunks, rangeFromMs: from, rangeToMs: to,
            times: {
                readyMs, readMs: first.readMs, buildMs: first.buildMs, loadWallMs: first.wallMs,
                wholeFirstMs: whole.ms, rangeFirstMs: range.ms, timelineFirstMs: timelineMs,
                wholeSteady, rangeSteady, timelineSteady,
                transferMs, secondReadMs: second.readMs, secondBuildMs: second.buildMs,
            },
            // What the engine answered: bench.mjs fails when two builds disagree.
            answers: {
                durationMs: s.durationMs, events: s.events, samples: s.samples, stacks: s.stacks, frames: s.frames,
                callNodes: s.callNodes, methods: s.methods, threads: s.threads.length, complete: s.complete,
                whole: answers(whole), range: answers(range), timeline: fingerprint(lanes),
                secondLoad: JSON.stringify(second.summary) === JSON.stringify(s) && answers(again).flame === answers(whole).flame,
            },
        };
    } catch (error) {
        return { ok: false, error: String(error?.stack ?? error) };
    }
}
