// The trace viewer's worker: the C# engine (TraceViewer.Engine) reads the file and answers every view here, off the page's
// thread. The file is read in slices, so a trace is never in memory at once; a gzip file (the bundled sample) is inflated on the way.
import { open } from "./TraceViewer.Engine.mjs";

const ready = open();
const SLICE = 4 << 20;
let current = 0;   // the load in progress; a newer one makes the older stop

async function isGzip(blob) {
    const head = new Uint8Array(await blob.slice(0, 2).arrayBuffer());
    return head.length === 2 && head[0] === 0x1f && head[1] === 0x8b;
}

// The file as Uint8Array chunks of a few megabytes.
async function* chunks(blob, gzip) {
    if (!gzip) {
        for (let at = 0; at < blob.size; at += SLICE) yield new Uint8Array(await blob.slice(at, at + SLICE).arrayBuffer());
        return;
    }
    const reader = blob.stream().pipeThrough(new DecompressionStream("gzip")).getReader();
    let parts = [], size = 0;
    const flush = () => {
        const joined = new Uint8Array(size);
        let at = 0;
        for (const part of parts) { joined.set(part, at); at += part.length; }
        parts = []; size = 0;
        return joined;
    };
    for (;;) {
        const { done, value } = await reader.read();
        if (done) break;
        parts.push(value);
        size += value.length;
        if (size >= SLICE) yield flush();
    }
    if (size > 0) yield flush();
}

async function load(engine, id, blob, name) {
    const started = performance.now();
    const gzip = await isGzip(blob);
    engine.reset();
    let bytes = 0, engineMs = 0, counts = [0, 0, 0];
    for await (const chunk of chunks(blob, gzip)) {
        if (id !== current) return;
        const before = performance.now();
        counts = engine.feed(chunk);
        if (counts[3] !== 0) throw new Error(engine.readFailure());
        engineMs += performance.now() - before;
        bytes += chunk.length;
        self.postMessage({ type: "progress", id, name, bytes, total: gzip ? 0 : blob.size, counts, ms: performance.now() - started });
    }
    if (id !== current) return;
    const before = performance.now();
    const described = engine.finish();
    if (described === "") throw new Error(engine.readFailure());
    const summary = JSON.parse(described);
    const buildMs = performance.now() - before;
    self.postMessage({
        type: "loaded", id, name, bytes, summary, parseMs: engineMs, buildMs, totalMs: performance.now() - started,
        names: engine.methodNames(), modules: engine.methodModules(), categories: engine.methodCategories(),
        pauses: engine.gcPauses(), heap: engine.heapSizes(),
        allocationTypes: engine.allocationTypes(), allocationBytes: engine.allocationBytes(),
    });
}

self.onmessage = async ({ data }) => {
    const engine = await ready;
    try {
        switch (data.op) {
            case "load":
                current = data.id;
                await load(engine, data.id, data.blob, data.name);
                break;
            case "loadUrl": {
                current = data.id;
                const response = await fetch(data.url);
                if (!response.ok) throw new Error("download");
                await load(engine, data.id, await response.blob(), data.name);
                break;
            }
            case "query": {
                // One selection, every view: the flame graph at the screen's resolution, the methods and the open tree rows.
                const before = performance.now();
                const selection = engine.select(data.thread, data.from, data.to, data.managedOnly);
                const flame = engine.flame(0, selection[0] / (data.pixels * 2), 0, selection[0]);
                const hot = engine.hotMethods();
                const tree = engine.tree(data.maxRows);
                self.postMessage({ type: "result", seq: data.seq, selection, flame, hot, tree, ms: performance.now() - before });
                break;
            }
            case "flame":
                self.postMessage({
                    type: "flame", seq: data.seq,
                    flame: engine.flame(0, (data.to - data.from) / (data.pixels * 2), data.from, data.to),
                });
                break;
            case "tree":
                if (data.action === "toggle") engine.toggle(data.node);
                else if (data.action === "hot") engine.expandHotPath(data.node);
                else if (data.action === "collapse") engine.collapseAll();
                self.postMessage({ type: "tree", tree: engine.tree(data.maxRows) });
                break;
            case "method":
                self.postMessage({ type: "method", method: data.method, neighbours: engine.neighbours(data.method, 8) });
                break;
            case "timeline":
                self.postMessage({ type: "timeline", buckets: data.buckets, lanes: engine.timeline(data.buckets) });
                break;
        }
    } catch (error) {
        self.postMessage({ type: "error", id: data.id ?? 0, op: data.op, code: String(error?.message ?? error) });
    }
};
