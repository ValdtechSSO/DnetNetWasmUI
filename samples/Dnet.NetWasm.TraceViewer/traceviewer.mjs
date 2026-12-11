// The trace viewer's browser side, imported with [JSImport] (module "traceviewer.browser"): it owns the worker that runs the C#
// engine, hands the page's C# what it needs as strings and number arrays, and draws the three canvases (timeline, flame graph,
// heap). Everything else on screen is NetWasm.UI and Dnet components.
const UNIT = "\u001f", RECORD = "\u001e";
const MONO = 'ui-monospace, "SF Mono", SFMono-Regular, Menlo, Consolas, "Liberation Mono", monospace';

let report = () => { };
let worker, workerPolicy, loadId = 0;
let language = "es";
let trace = null;                 // what the worker said about the loaded trace
let query = { thread: -1, from: 0, to: 1e300, managedOnly: false };
let querySeq = 0, queryInFlight = false, queryQueued = false;
let colors = null;                // the theme's chart colours, read from CSS custom properties

// ------------------------------------------------------------------ preferences

function stored(name) { try { return localStorage.getItem(name); } catch { return null; } }
function store(name, value) { try { localStorage.setItem(name, value); } catch { } }

/** "language|theme": what the user chose before, else the browser's language and the dark theme. */
export function getPreferences() {
    const lang = stored("tv.language") ?? (navigator.language?.toLowerCase().startsWith("es") ? "es" : "en");
    return `${lang === "es" ? "es" : "en"}|${stored("tv.theme") === "light" ? "light" : "dark"}`;
}

export function setLanguage(lang) {
    language = lang;
    document.documentElement.lang = lang;
    store("tv.language", lang);
    numberFormats.clear();
    redrawAll();
}

export function setTheme(theme) {
    document.documentElement.dataset.dnetTheme = theme === "light" ? "liquid-glass" : "liquid-glass-dark";
    document.documentElement.dataset.tvTheme = theme;
    store("tv.theme", theme);
    colors = null;
    redrawAll();
}

export function copyText(text) { navigator.clipboard?.writeText(text).catch(() => { }); }

// ------------------------------------------------------------------ numbers and names

const numberFormats = new Map();
function number(value, digits = 0) {
    let format = numberFormats.get(digits);
    if (!format) numberFormats.set(digits, format = new Intl.NumberFormat(language === "es" ? "es-ES" : "en-US",
        { minimumFractionDigits: digits, maximumFractionDigits: digits, useGrouping: "always" }));
    return format.format(value);
}

function duration(ms) {
    if (ms >= 60000) return `${number(ms / 60000, 1)} min`;
    if (ms >= 1000) return `${number(ms / 1000, 2)} s`;
    return `${number(ms, ms < 10 ? 1 : 0)} ms`;
}

function megabytes(bytes) {
    return bytes >= 1 << 30 ? `${number(bytes / (1 << 30), 2)} GB` : `${number(bytes / (1 << 20), 1)} MB`;
}

const text = (es, en) => language === "es" ? es : en;

function methodName(method) {
    if (method < 0) return text("Todos los hilos", "All threads");
    if (method === 0) return text("[código nativo o en espera]", "[native code or waiting]");
    if (method === 1) return text("[sin símbolos]", "[no symbols]");
    return trace.names[method];
}

// "System.Linq.Enumerable.ToList" → "Enumerable.ToList": the last two parts, generic arguments kept whole.
const shortNames = new Map();
function shortName(method) {
    if (method < 2) return methodName(method);
    let short = shortNames.get(method);
    if (short !== undefined) return short;
    const name = trace.names[method];
    let depth = 0, dots = 0, cut = 0;
    const end = name.indexOf(" (") > 0 ? name.indexOf(" (") : name.length;
    for (let i = end - 1; i >= 0; i--) {
        const c = name[i];
        if (c === ">") depth++;
        else if (c === "<") depth--;
        else if (c === "." && depth === 0 && ++dots === 2) { cut = i + 1; break; }
    }
    short = name.slice(cut);
    shortNames.set(method, short);
    return short;
}

/** What a thread is for, from the method at the bottom of its stacks. */
function threadLabel(root) {
    if (!root) return text("Sin código gestionado", "No managed code");
    if (root.includes("WorkerThreadStart")) return "ThreadPool worker";
    if (root.includes("GateThread")) return "ThreadPool gate";
    if (root.includes("TimerQueue")) return text("Temporizadores", "Timers");
    if (root.includes("Finalizer")) return "Finalizer";
    if (/\.<?Main>?( \(MoveNext\))?$/.test(root)) return "Main";
    const name = root.replace(/ \(.*\)$/, "");
    const parts = name.split(".");
    return parts.slice(-2).join(".") + (root.endsWith(")") ? root.slice(name.length) : "");
}

// ------------------------------------------------------------------ the worker

function ensureWorker() {
    if (worker) return worker;
    // Resolved against the published module, as the showcase does for its transit engine; with Trusted Types this policy can
    // only produce that one same-origin URL.
    const url = new URL("./workers/TraceViewer.Engine/dispatch.mjs", import.meta.url);
    const workerUrl = globalThis.trustedTypes
        ? (workerPolicy ??= trustedTypes.createPolicy("trace-viewer-worker", { createScriptURL: () => url.href })).createScriptURL("")
        : url;
    worker = new Worker(workerUrl, { type: "module", name: "Trace engine" });
    worker.onmessage = ({ data }) => receive(data);
    worker.onerror = event => report("error", "worker:" + (event.message || "failed to load"), new Float64Array(0));
    return worker;
}

function receive(message) {
    switch (message.type) {
        case "progress":
            if (message.id !== loadId) return;
            report("progress", message.name, Float64Array.of(message.bytes, message.total, ...message.counts, message.ms));
            break;
        case "loaded": {
            if (message.id !== loadId) return;
            const s = message.summary;
            trace = {
                name: message.name, summary: s, names: message.names, modules: message.modules, categories: message.categories,
                pauses: message.pauses, heap: message.heap, threads: s.threads.map(t => ({ ...t, label: threadLabel(t.root) })),
            };
            shortNames.clear();
            matches = null;
            selectedMethod = -1;
            query = { thread: -1, from: 0, to: 1e300, managedOnly: false };
            timeline.lanes = null;
            timeline.selection = null;
            flame.base = flame.detail = null;
            report("names", message.names.join(RECORD), Float64Array.from(message.categories));
            report("modules", message.modules.join(RECORD), new Float64Array(0));
            report("allocations", message.allocationTypes.join(RECORD), message.allocationBytes);
            const numbers = [s.durationMs, s.events, s.samples, s.stacks, s.frames, s.callNodes, s.unresolved, s.methods, s.modules,
                s.processors, s.pointerSize, s.processId, s.intervalMs, s.gen0, s.gen1, s.gen2, s.pauses, s.pauseMs, s.longestPauseMs,
                s.allocatedBytes, s.complete ? 1 : 0, message.bytes, message.parseMs, message.buildMs, message.totalMs];
            for (const thread of s.threads) numbers.push(thread.id, thread.ms, thread.managedMs);
            report("loaded", [message.name, s.startUtc, ...trace.threads.map(t => t.label)].join(UNIT), Float64Array.from(numbers));
            break;
        }
        case "result": {
            queryInFlight = false;
            if (!trace) return;
            flame.setBase(message.flame, message.selection[0]);
            const numbers = new Float64Array(5 + message.hot.length + message.tree.length);
            numbers.set([message.selection[0], message.selection[1], message.ms, message.hot.length / 3, message.tree.length / 6]);
            numbers.set(message.hot, 5);
            numbers.set(message.tree, 5 + message.hot.length);
            report("result", "", numbers);
            // The inspector's callers and callees belong to the selection too.
            if (queryQueued) sendQuery();
            else if (selectedMethod >= 0) worker.postMessage({ op: "method", method: selectedMethod });
            break;
        }
        case "flame":
            if (trace && message.seq === flame.detailSeq) flame.setDetail(message.flame);
            break;
        case "tree":
            report("tree", "", message.tree);
            break;
        case "method":
            report("method", "", Float64Array.of(message.method, ...message.neighbours));
            break;
        case "timeline":
            if (trace) timeline.setLanes(message.lanes, message.buckets);
            break;
        case "error":
            if (message.op === "load" || message.op === "loadUrl") {
                if (message.id === loadId) report("error", message.code, new Float64Array(0));
            } else {
                queryInFlight = false;
                console.error("Trace engine:", message.op, message.code);
            }
            break;
    }
}

function load(blob, name) {
    trace = null;
    queryInFlight = queryQueued = false;
    report("reading", name, Float64Array.of(blob.size));
    ensureWorker().postMessage({ op: "load", id: ++loadId, blob, name });
}

/** Starts the session: <paramref name="callback"/> receives (kind, text, numbers) for everything that happens. */
export function start(callback) {
    report = callback;
    ensureWorker();
    let depth = 0;
    const hasFiles = event => [...(event.dataTransfer?.types ?? [])].includes("Files");
    const enter = event => { if (hasFiles(event)) { depth++; document.documentElement.dataset.tvDrop = "true"; } };
    const leave = event => { if (hasFiles(event) && --depth <= 0) { depth = 0; delete document.documentElement.dataset.tvDrop; } };
    const over = event => { if (hasFiles(event)) event.preventDefault(); };
    const drop = event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        depth = 0;
        delete document.documentElement.dataset.tvDrop;
        const file = event.dataTransfer.files[0];
        if (file) load(file, file.name);
    };
    window.addEventListener("dragenter", enter);
    window.addEventListener("dragleave", leave);
    window.addEventListener("dragover", over);
    window.addEventListener("drop", drop);
    return {
        dispose() {
            window.removeEventListener("dragenter", enter);
            window.removeEventListener("dragleave", leave);
            window.removeEventListener("dragover", over);
            window.removeEventListener("drop", drop);
            worker?.terminate();
            worker = undefined;
            report = () => { };
        },
    };
}

export function pickFile() {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = ".nettrace,.gz";
    input.onchange = () => { if (input.files[0]) load(input.files[0], input.files[0].name); };
    input.click();
}

export function loadSample() {
    trace = null;
    queryInFlight = queryQueued = false;
    const name = "storefront.nettrace";
    report("reading", name, Float64Array.of(0));
    ensureWorker().postMessage({ op: "loadUrl", id: ++loadId, url: new URL("traces/storefront.nettrace.gz", document.baseURI).href, name });
}

export function closeTrace() {
    loadId++;
    trace = null;
    hideTip();
}

// ------------------------------------------------------------------ the selection every view reads

function sendQuery() {
    if (!trace) return;
    if (queryInFlight) { queryQueued = true; return; }
    queryInFlight = true;
    queryQueued = false;
    worker.postMessage({ op: "query", seq: ++querySeq, ...query, pixels: Math.max(600, flame.width), maxRows: 5000 });
}

export function setQuery(thread, from, to, managedOnly) {
    query = { thread, from, to: to <= from ? 1e300 : to, managedOnly };
    timeline.thread = thread;
    timeline.selection = to > from ? [from, to] : null;
    timeline.draw();
    sendQuery();
}

/** action: "toggle", "hot" (open the heaviest path below the node) or "collapse". */
export function treeAction(action, node) {
    if (trace) worker.postMessage({ op: "tree", action, node, maxRows: 5000 });
}

let selectedMethod = -1;
export function selectMethod(method) {
    selectedMethod = method;
    flame.draw();
    if (trace && method >= 0) worker.postMessage({ op: "method", method });
}

let matches = null;   // per method: 1 when its name contains the search text
export function search(term) {
    const needle = term.trim().toLowerCase();
    if (!trace || needle.length === 0) {
        matches = null;
    } else {
        matches = new Uint8Array(trace.names.length);
        for (let i = 2; i < trace.names.length; i++) if (trace.names[i].toLowerCase().includes(needle)) matches[i] = 1;
    }
    flame.draw();
    let count = 0;
    if (matches) for (let i = 0; i < matches.length; i++) count += matches[i];
    return matches ? count : -1;
}

export function resetZoom() { flame.zoomTo(0, flame.total); }

// ------------------------------------------------------------------ canvases: shared

function readColors() {
    if (colors) return colors;
    const style = getComputedStyle(document.documentElement);
    const read = name => style.getPropertyValue(name).trim();
    // Five shades per category, so neighbouring boxes of one category can be told apart. Which way they lean is the theme's.
    const low = read("--tv-shade-low"), high = read("--tv-shade-high");
    const shades = base => [`color-mix(in oklab, ${base} 86%, ${low})`, `color-mix(in oklab, ${base} 93%, ${low})`, base,
        `color-mix(in oklab, ${base} 92%, ${high})`, `color-mix(in oklab, ${base} 84%, ${high})`];
    colors = {
        ink: read("--tv-ink"), muted: read("--tv-ink-muted"), faint: read("--tv-ink-faint"), line: read("--tv-line"),
        panel: read("--tv-panel"), accent: read("--tv-accent"), activity: read("--tv-activity"), gc: read("--tv-gc"),
        app: shades(read("--tv-app")), framework: shades(read("--tv-framework")), native: read("--tv-native"), unknown: read("--tv-unknown"),
        appInk: read("--tv-app-ink"), frameworkInk: read("--tv-framework-ink"), nativeInk: read("--tv-native-ink"),
        root: read("--tv-root"), highlight: read("--tv-highlight"),
    };
    return colors;
}

function fit(view) {
    const canvas = view.canvas;
    if (!canvas) return false;
    const box = canvas.getBoundingClientRect();
    const dpr = window.devicePixelRatio || 1;
    view.width = Math.round(box.width);
    view.height = Math.round(box.height);
    if (view.width === 0 || view.height === 0) return false;
    if (canvas.width !== Math.round(view.width * dpr) || canvas.height !== Math.round(view.height * dpr)) {
        canvas.width = Math.round(view.width * dpr);
        canvas.height = Math.round(view.height * dpr);
    }
    view.ctx = canvas.getContext("2d");
    view.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    return true;
}

function redrawAll() {
    timeline.draw();
    flame.draw();
    heap.draw();
    backdrop.draw();
}

let tip;
function showTip(x, y, build) {
    if (!tip) {
        tip = document.createElement("div");
        tip.className = "tv-tip";
        tip.setAttribute("role", "tooltip");
        document.body.appendChild(tip);
    }
    tip.replaceChildren();
    build((tag, className, content) => {
        const element = document.createElement(tag);
        element.className = className;
        element.textContent = content;
        tip.appendChild(element);
        return element;
    });
    tip.hidden = false;
    const box = tip.getBoundingClientRect();
    tip.style.left = `${Math.max(8, Math.min(x + 14, window.innerWidth - box.width - 8))}px`;
    tip.style.top = `${y + 18 + box.height > window.innerHeight ? y - box.height - 10 : y + 18}px`;
}

function hideTip() { if (tip) tip.hidden = true; }

// A "nice" step for an axis with about `count` ticks.
function niceStep(span, count) {
    const raw = span / count, power = Math.pow(10, Math.floor(Math.log10(raw))), unit = raw / power;
    return (unit >= 5 ? 10 : unit >= 2 ? 5 : unit >= 1 ? 2 : 1) * power;
}

// ------------------------------------------------------------------ timeline: thread activity, GC pauses and the time range

const timeline = {
    canvas: null, ctx: null, width: 0, height: 0, lanes: null, buckets: 0, selection: null, thread: -1, hover: -1, drag: null,
    GUTTER: 204, AXIS: 24, ALL: 36, LANE: 13, GAP: 4, GC: 12, RIGHT: 12,

    plotWidth() { return Math.max(10, this.width - this.GUTTER - this.RIGHT); },
    allTop() { return this.AXIS + this.GAP; },
    gcTop() { return this.allTop() + this.ALL + this.GAP; },
    laneTop(index) { return this.gcTop() + this.GC + this.GAP + 2 + index * (this.LANE + this.GAP); },
    time(x) { return Math.max(0, Math.min(1, (x - this.GUTTER) / this.plotWidth())) * trace.summary.durationMs; },
    x(ms) { return this.GUTTER + ms / trace.summary.durationMs * this.plotWidth(); },

    mount(canvas) {
        this.canvas = canvas;
        canvas.addEventListener("pointerdown", event => this.down(event));
        canvas.addEventListener("pointermove", event => this.move(event));
        canvas.addEventListener("pointerup", event => this.up(event));
        canvas.addEventListener("pointerleave", () => { this.hover = -1; hideTip(); this.draw(); });
        this.layout();
    },

    layout() {
        if (!this.canvas || !trace) return;
        this.canvas.style.height = `${this.laneTop(trace.threads.length) + 4}px`;
        if (!fit(this)) return;
        const buckets = Math.max(40, Math.floor(this.plotWidth() / 3));
        if (buckets !== this.buckets || !this.lanes) {
            this.buckets = buckets;
            worker.postMessage({ op: "timeline", buckets });
        }
        this.draw();
    },

    setLanes(lanes, buckets) {
        if (buckets !== this.buckets) return;
        this.lanes = lanes;
        this.draw();
    },

    // -1 the row of all threads, -2 nothing, else the thread.
    lane(y) {
        if (y < this.allTop()) return -2;
        if (y < this.gcTop()) return -1;
        const index = Math.floor((y - this.laneTop(0) + this.GAP / 2) / (this.LANE + this.GAP));
        return index >= 0 && index < trace.threads.length ? index : -2;
    },

    down(event) {
        if (!trace) return;
        const box = this.canvas.getBoundingClientRect(), x = event.clientX - box.left, y = event.clientY - box.top;
        if (x < this.GUTTER) {
            const lane = this.lane(y);
            if (lane !== -2) report("thread", "", Float64Array.of(lane === this.thread ? -1 : lane));
            return;
        }
        this.canvas.setPointerCapture(event.pointerId);
        this.drag = { start: x, moved: false, pending: 0 };
    },

    move(event) {
        if (!trace) return;
        const box = this.canvas.getBoundingClientRect(), x = event.clientX - box.left, y = event.clientY - box.top;
        const lane = this.lane(y);
        this.canvas.style.cursor = x < this.GUTTER ? (lane === -2 ? "default" : "pointer") : "crosshair";
        this.hover = x >= this.GUTTER ? x : -1;
        if (this.drag) {
            if (Math.abs(x - this.drag.start) > 3) this.drag.moved = true;
            if (this.drag.moved) {
                const a = this.time(Math.min(x, this.drag.start)), b = this.time(Math.max(x, this.drag.start));
                this.selection = [a, b];
                showTip(event.clientX, event.clientY, add => {
                    add("div", "tv-tip-name", `${duration(a)} – ${duration(b)}`);
                    add("div", "tv-tip-line", text(`Intervalo de ${duration(b - a)}`, `A range of ${duration(b - a)}`));
                });
                if (!this.drag.pending) {
                    // One selection per frame while dragging: the engine answers faster than the screen refreshes.
                    this.drag.pending = requestAnimationFrame(() => {
                        if (this.drag) this.drag.pending = 0;
                        if (this.selection) report("range", "", Float64Array.from(this.selection));
                    });
                }
            }
        } else if (this.hover >= 0) {
            const at = this.time(x), bucket = Math.min(this.buckets - 1, Math.floor((x - this.GUTTER) / this.plotWidth() * this.buckets));
            showTip(event.clientX, event.clientY, add => {
                add("div", "tv-tip-name", duration(at));
                if (lane >= 0 && this.lanes) {
                    const thread = trace.threads[lane], bucketMs = trace.summary.durationMs / this.buckets;
                    const busy = Math.min(1, this.lanes[lane * 2 * this.buckets + bucket] / bucketMs);
                    add("div", "tv-tip-line", `${thread.label} · ${thread.id}`);
                    add("div", "tv-tip-line", text(`${number(busy * 100)} % en código gestionado`, `${number(busy * 100)} % in managed code`));
                }
                add("div", "tv-tip-hint", text("Arrastra para elegir un intervalo", "Drag to choose a time range"));
            });
        } else {
            hideTip();
        }
        this.draw();
    },

    up(event) {
        if (!this.drag) return;
        const moved = this.drag.moved;
        cancelAnimationFrame(this.drag.pending);
        this.drag = null;
        this.canvas.releasePointerCapture(event.pointerId);
        hideTip();
        if (moved && this.selection && this.selection[1] - this.selection[0] > 0) report("range", "", Float64Array.from(this.selection));
        else report("range", "", Float64Array.of(0, 0));
    },

    draw() {
        if (!trace || !fit(this)) return;
        const c = readColors(), ctx = this.ctx, plot = this.plotWidth(), threads = trace.threads, total = trace.summary.durationMs;
        const font = getComputedStyle(this.canvas).fontFamily, bottom = this.laneTop(threads.length);
        ctx.clearRect(0, 0, this.width, this.height);
        ctx.textBaseline = "middle";

        // Time axis, on top so it stays in view when there are many threads.
        ctx.font = `11px ${font}`;
        ctx.textAlign = "center";
        const tick = niceStep(total, Math.max(2, Math.floor(plot / 110)));
        for (let ms = 0; ms <= total; ms += tick) {
            const x = this.x(ms);
            ctx.fillStyle = c.line;
            ctx.fillRect(Math.round(x), this.AXIS - 5, 1, bottom - this.AXIS + 5);
            ctx.fillStyle = c.faint;
            ctx.fillText(duration(ms), Math.max(this.GUTTER + 14, Math.min(x, this.width - 26)), 10);
        }

        // All threads together: how many cores' worth of managed code was running.
        const allTop = this.allTop();
        ctx.font = `600 12px ${font}`;
        ctx.fillStyle = this.thread < 0 ? c.ink : c.muted;
        ctx.textAlign = "left";
        ctx.fillText(text("Todos los hilos", "All threads"), 12, allTop + this.ALL / 2 - 7);
        ctx.font = `11px ${font}`;
        const bucketMs = total / this.buckets, step = plot / this.buckets;
        let peak = 0;
        const cores = new Float64Array(this.buckets);
        if (this.lanes) {
            for (let t = 0; t < threads.length; t++) {
                const from = t * 2 * this.buckets;
                for (let b = 0; b < this.buckets; b++) cores[b] += this.lanes[from + b] / bucketMs;
            }
            for (let b = 0; b < this.buckets; b++) peak = Math.max(peak, cores[b]);
        }
        ctx.fillStyle = c.faint;
        ctx.fillText(this.lanes ? text(`pico de ${number(peak, 1)} núcleos ocupados`, `peak of ${number(peak, 1)} busy cores`) : "", 12, allTop + this.ALL / 2 + 9);
        ctx.fillStyle = c.activity;
        if (peak > 0) {
            for (let b = 0; b < this.buckets; b++) {
                const h = cores[b] / peak * (this.ALL - 2);
                if (h > 0.3) ctx.fillRect(this.GUTTER + b * step, allTop + this.ALL - h, Math.max(1, step - 1), h);
            }
        }
        ctx.fillStyle = c.line;
        ctx.fillRect(this.GUTTER, allTop + this.ALL, plot, 1);

        // Garbage collection pauses.
        const gcTop = this.gcTop();
        ctx.fillStyle = c.faint;
        ctx.textAlign = "left";
        ctx.fillText(text("Pausas del GC", "GC pauses"), 12, gcTop + this.GC / 2);
        ctx.fillStyle = c.gc;
        for (let i = 0; i + 2 < trace.pauses.length; i += 3) {
            const x = this.x(trace.pauses[i]), w = Math.max(1.5, (trace.pauses[i + 1] - trace.pauses[i]) / total * plot);
            ctx.fillRect(x, gcTop + 1, w, this.GC - 2);
        }

        // One lane per thread: bars for managed code, a wash for the time outside it.
        for (let t = 0; t < threads.length; t++) {
            const top = this.laneTop(t), chosen = this.thread === t, dim = this.thread >= 0 && !chosen;
            ctx.globalAlpha = dim ? 0.4 : 1;
            if (chosen) {
                ctx.fillStyle = c.highlight;
                ctx.fillRect(4, top - 2, this.width - 8, this.LANE + 4);
            }
            ctx.textAlign = "left";
            ctx.fillStyle = chosen ? c.ink : c.muted;
            ctx.fillText(threads[t].label, 12, top + this.LANE / 2, this.GUTTER - 62);
            ctx.textAlign = "right";
            ctx.fillStyle = c.faint;
            ctx.fillText(`${number(threads[t].managedMs / total * 100)} %`, this.GUTTER - 12, top + this.LANE / 2);
            if (this.lanes) {
                const managed = t * 2 * this.buckets, outside = managed + this.buckets;
                for (let b = 0; b < this.buckets; b++) {
                    const x = this.GUTTER + b * step, w = Math.max(1, step - 1);
                    const idle = Math.min(1, this.lanes[outside + b] / bucketMs);
                    if (idle > 0.02) {
                        ctx.globalAlpha = (dim ? 0.4 : 1) * 0.18 * idle;
                        ctx.fillStyle = c.muted;
                        ctx.fillRect(x, top, w, this.LANE);
                    }
                    const busy = Math.min(1, this.lanes[managed + b] / bucketMs);
                    if (busy > 0.02) {
                        ctx.globalAlpha = dim ? 0.4 : 1;
                        ctx.fillStyle = c.activity;
                        const h = Math.max(1.5, busy * this.LANE);
                        ctx.fillRect(x, top + this.LANE - h, w, h);
                    }
                }
            }
        }
        ctx.globalAlpha = 1;

        // The chosen time range: everything outside it recedes.
        if (this.selection) {
            const a = this.x(this.selection[0]), b = this.x(this.selection[1]);
            ctx.fillStyle = c.panel;
            ctx.globalAlpha = 0.74;
            ctx.fillRect(this.GUTTER, this.AXIS, a - this.GUTTER, bottom - this.AXIS);
            ctx.fillRect(b, this.AXIS, this.GUTTER + plot - b, bottom - this.AXIS);
            ctx.globalAlpha = 0.1;
            ctx.fillStyle = c.accent;
            ctx.fillRect(a, this.AXIS, b - a, bottom - this.AXIS);
            ctx.globalAlpha = 1;
            ctx.fillRect(a - 1, this.AXIS - 4, 2, bottom - this.AXIS + 4);
            ctx.fillRect(b - 1, this.AXIS - 4, 2, bottom - this.AXIS + 4);
        }

        if (this.hover >= 0 && !this.drag) {
            ctx.fillStyle = c.muted;
            ctx.fillRect(Math.round(this.hover), this.AXIS - 4, 1, bottom - this.AXIS + 4);
        }
    },
};

// ------------------------------------------------------------------ flame graph

const flame = {
    canvas: null, ctx: null, width: 0, height: 0, ROW: 22,
    base: null, detail: null, detailFrom: 0, detailTo: 0, detailSpan: 0, detailSeq: 0, detailTimer: 0,
    total: 0, from: 0, to: 1, scroll: 0, rows: 1, hover: -1, hoverBoxes: null, drag: null, animation: 0, zoomed: false,

    mount(canvas) {
        this.canvas = canvas;
        canvas.addEventListener("pointerdown", event => this.down(event));
        canvas.addEventListener("pointermove", event => this.move(event));
        canvas.addEventListener("pointerup", event => this.up(event));
        canvas.addEventListener("pointerleave", () => { this.hover = -1; hideTip(); this.draw(); });
        canvas.addEventListener("dblclick", event => this.zoomBox(event));
        canvas.addEventListener("wheel", event => this.wheel(event), { passive: false });
        this.draw();
    },

    setBase(boxes, total) {
        const changed = Math.abs(total - this.total) > 1e-6;
        this.base = boxes;
        this.detail = null;
        this.total = total;
        this.rows = 1;
        for (let i = 1; i < boxes.length; i += 6) if (boxes[i] + 1 > this.rows) this.rows = boxes[i] + 1;
        if (changed || this.to <= this.from) {
            // A new selection is a new picture: show all of it.
            cancelAnimationFrame(this.animation);
            this.from = 0;
            this.to = Math.max(total, 1e-6);
            this.scroll = 0;
            this.zoomed = false;
            report("zoom", "", Float64Array.of(0));
        } else {
            this.requestDetail();
        }
        this.hover = -1;
        this.draw();
    },

    setDetail(boxes) {
        this.detail = boxes;
        for (let i = 1; i < boxes.length; i += 6) if (boxes[i] + 1 > this.rows) this.rows = boxes[i] + 1;
        this.draw();
    },

    // The boxes to draw: the detailed ones if they still cover what is on screen at a useful resolution.
    boxes() {
        const span = this.to - this.from;
        return this.detail && this.detailFrom <= this.from && this.detailTo >= this.to && this.detailSpan <= span * 2.5 ? this.detail : this.base;
    },

    requestDetail() {
        clearTimeout(this.detailTimer);
        if (!trace || !this.base) return;
        const span = this.to - this.from;
        if (span >= this.total * 0.999) { this.detail = null; return; }
        this.detailTimer = setTimeout(() => {
            this.detailFrom = Math.max(0, this.from - span);
            this.detailTo = Math.min(this.total, this.to + span);
            this.detailSpan = span;
            worker.postMessage({ op: "flame", seq: this.detailSeq = ++querySeq, from: this.detailFrom, to: this.detailTo, pixels: Math.max(600, this.width) * 3 });
        }, 70);
    },

    setView(from, to) {
        const least = this.total / 4e6;
        let span = Math.max(least, Math.min(this.total, to - from));
        from = Math.max(0, Math.min(this.total - span, from));
        this.from = from;
        this.to = from + span;
        const zoomed = span < this.total * 0.999;
        if (zoomed !== this.zoomed) {
            this.zoomed = zoomed;
            report("zoom", "", Float64Array.of(zoomed ? 1 : 0));
        }
        this.requestDetail();
        this.draw();
    },

    zoomTo(from, to) {
        cancelAnimationFrame(this.animation);
        if (!this.base) return;
        const startFrom = this.from, startTo = this.to, started = performance.now();
        const still = matchMedia("(prefers-reduced-motion: reduce)").matches;
        const frame = now => {
            const t = still ? 1 : Math.min(1, (now - started) / 240), k = 1 - Math.pow(1 - t, 3);
            this.setView(startFrom + (from - startFrom) * k, startTo + (to - startTo) * k);
            if (t < 1) this.animation = requestAnimationFrame(frame);
        };
        this.animation = requestAnimationFrame(frame);
    },

    hit(x, y) {
        const boxes = this.boxes();
        if (!boxes) return -1;
        const depth = Math.floor((y + this.scroll) / this.ROW), at = this.from + x / this.width * (this.to - this.from);
        for (let i = 0; i < boxes.length; i += 6) {
            if (boxes[i + 1] === depth && boxes[i + 3] <= at && at < boxes[i + 3] + boxes[i + 4]) { this.hoverBoxes = boxes; return i; }
        }
        return -1;
    },

    down(event) {
        this.canvas.setPointerCapture(event.pointerId);
        this.drag = { x: event.clientX, y: event.clientY, from: this.from, scroll: this.scroll, moved: false };
    },

    move(event) {
        const box = this.canvas.getBoundingClientRect(), x = event.clientX - box.left, y = event.clientY - box.top;
        if (this.drag) {
            const dx = event.clientX - this.drag.x, dy = event.clientY - this.drag.y;
            if (Math.abs(dx) + Math.abs(dy) > 4) this.drag.moved = true;
            if (this.drag.moved) {
                hideTip();
                this.scroll = this.clampScroll(this.drag.scroll - dy);
                const span = this.to - this.from;
                this.setView(this.drag.from - dx / this.width * span, this.drag.from - dx / this.width * span + span);
                return;
            }
        }
        const hit = this.hit(x, y);
        if (hit !== this.hover) { this.hover = hit; this.draw(); }
        this.canvas.style.cursor = hit >= 0 ? "pointer" : "default";
        if (hit < 0) { hideTip(); return; }
        const boxes = this.hoverBoxes, method = boxes[hit + 2], width = boxes[hit + 4], own = boxes[hit + 5];
        showTip(event.clientX, event.clientY, add => {
            add("div", "tv-tip-name", methodName(method));
            if (method >= 2 && trace.modules[method]) add("div", "tv-tip-module", trace.modules[method]);
            const share = this.total > 0 ? width / this.total * 100 : 0;
            add("div", "tv-tip-line", `${text("Total", "Total")}  ${duration(width)} · ${number(share, 1)} %`);
            if (method >= 0) add("div", "tv-tip-line", `${text("Propio", "Self")}  ${duration(own)} · ${number(this.total > 0 ? own / this.total * 100 : 0, 1)} %`);
            add("div", "tv-tip-hint", text("Clic para inspeccionar · doble clic para ampliar", "Click to inspect · double-click to zoom"));
        });
    },

    up(event) {
        const drag = this.drag;
        this.drag = null;
        this.canvas.releasePointerCapture(event.pointerId);
        if (!drag || drag.moved) return;
        const box = this.canvas.getBoundingClientRect(), hit = this.hit(event.clientX - box.left, event.clientY - box.top);
        report("pick", "", Float64Array.of(hit >= 0 ? this.hoverBoxes[hit + 2] : -1));
    },

    zoomBox(event) {
        const box = this.canvas.getBoundingClientRect(), hit = this.hit(event.clientX - box.left, event.clientY - box.top);
        if (hit < 0) return;
        hideTip();
        const boxes = this.hoverBoxes;
        this.zoomTo(boxes[hit + 3], boxes[hit + 3] + boxes[hit + 4]);
    },

    clampScroll(value) { return Math.max(0, Math.min(value, this.rows * this.ROW + 12 - this.height)); },

    wheel(event) {
        if (!this.base) return;
        event.preventDefault();
        hideTip();
        const box = this.canvas.getBoundingClientRect(), span = this.to - this.from;
        if (event.ctrlKey || event.metaKey) {
            // Pinch, or the wheel with Ctrl/⌘: zoom around the pointer.
            const at = this.from + (event.clientX - box.left) / this.width * span, factor = Math.exp(event.deltaY * 0.012);
            cancelAnimationFrame(this.animation);
            this.setView(at - (at - this.from) * factor, at - (at - this.from) * factor + span * factor);
        } else {
            this.scroll = this.clampScroll(this.scroll + event.deltaY);
            if (Math.abs(event.deltaX) > 0.5) this.setView(this.from + event.deltaX / this.width * span, this.to + event.deltaX / this.width * span);
            else this.draw();
        }
    },

    draw() {
        if (!fit(this)) return;
        const ctx = this.ctx, c = readColors();
        ctx.clearRect(0, 0, this.width, this.height);
        const boxes = this.boxes();
        if (!trace || !boxes) return;
        this.scroll = this.clampScroll(this.scroll);
        const scale = this.width / (this.to - this.from), row = this.ROW;
        ctx.font = `11.5px ${MONO}`;
        ctx.textBaseline = "middle";
        ctx.textAlign = "left";
        const charWidth = ctx.measureText("M").width;
        const categories = trace.categories;
        for (let i = 0; i < boxes.length; i += 6) {
            const y = boxes[i + 1] * row - this.scroll;
            if (y > this.height || y + row < 0) continue;
            const left = (boxes[i + 3] - this.from) * scale, right = left + boxes[i + 4] * scale;
            if (right < 0 || left > this.width) continue;
            const x = Math.max(left, 0), w = Math.min(right, this.width) - x - (right - left > 3 ? 1 : 0);
            if (w < 0.3) continue;
            const method = boxes[i + 2];
            const category = method < 0 ? -1 : categories[method];
            const dimmed = matches ? method < 0 || !matches[method] : false;
            let ink;
            if (category === -1) { ctx.fillStyle = c.root; ink = c.muted; }
            else if (category === 0) { ctx.fillStyle = c.native; ink = c.nativeInk; }
            else if (category === 1) { ctx.fillStyle = c.unknown; ink = c.nativeInk; }
            else if (category === 2) { ctx.fillStyle = c.app[method % 5]; ink = c.appInk; }
            else { ctx.fillStyle = c.framework[method % 5]; ink = c.frameworkInk; }
            ctx.globalAlpha = dimmed ? 0.22 : 1;
            ctx.fillRect(x, y, w, row - 1);
            const chosen = method === selectedMethod && method >= 0;
            if (i === this.hover && boxes === this.hoverBoxes || chosen) {
                ctx.globalAlpha = chosen ? 1 : 0.9;
                ctx.strokeStyle = c.ink;
                ctx.lineWidth = chosen ? 2 : 1;
                ctx.strokeRect(x + 0.5, y + 0.5, Math.max(1, w - 1), row - 2);
            }
            if (w > 40) {
                const room = Math.floor((w - 10) / charWidth);
                let label = method < 0 ? this.rootLabel() : methodName(method);
                if (label.length > room) label = shortName(method);
                if (label.length > room) label = room > 4 ? label.slice(0, room - 1) + "…" : "";
                if (label) {
                    ctx.globalAlpha = dimmed ? 0.35 : 1;
                    ctx.fillStyle = ink;
                    ctx.fillText(label, x + 5, y + row / 2);
                }
            }
        }
        ctx.globalAlpha = 1;
    },

    rootLabel() {
        const who = query.thread >= 0 && trace.threads[query.thread] ? `${trace.threads[query.thread].label} · ${trace.threads[query.thread].id}` : text("Todos los hilos", "All threads");
        return `${who} · ${duration(this.total)}`;
    },
};

// ------------------------------------------------------------------ heap after each collection

const heap = {
    canvas: null, ctx: null, width: 0, height: 0, hover: -1,

    mount(canvas) {
        this.canvas = canvas;
        canvas.addEventListener("pointermove", event => { this.hover = event.clientX - canvas.getBoundingClientRect().left; this.draw(event); });
        canvas.addEventListener("pointerleave", () => { this.hover = -1; hideTip(); this.draw(); });
        this.draw();
    },

    draw(event) {
        if (!trace || !this.canvas?.isConnected || !fit(this)) return;
        const ctx = this.ctx, c = readColors(), points = trace.heap, total = trace.summary.durationMs;
        const left = 58, right = 12, top = 10, bottom = 24, plot = this.width - left - right, tall = this.height - top - bottom;
        ctx.clearRect(0, 0, this.width, this.height);
        if (points.length < 2) return;
        let most = 0;
        for (let i = 1; i < points.length; i += 2) most = Math.max(most, points[i]);
        const step = niceStep(most / (1 << 20), 3) * (1 << 20), ceiling = Math.ceil(most / step) * step;
        const x = ms => left + ms / total * plot, y = bytes => top + tall - bytes / ceiling * tall;
        ctx.font = `11px ${getComputedStyle(this.canvas).fontFamily}`;
        ctx.textBaseline = "middle";
        for (let bytes = 0; bytes <= ceiling + 1; bytes += step) {
            ctx.fillStyle = c.line;
            ctx.fillRect(left, Math.round(y(bytes)), plot, 1);
            ctx.fillStyle = c.faint;
            ctx.textAlign = "right";
            ctx.fillText(megabytes(bytes), left - 8, y(bytes));
        }
        ctx.textAlign = "center";
        const tick = niceStep(total, Math.max(2, Math.floor(plot / 110)));
        for (let ms = 0; ms <= total; ms += tick) ctx.fillText(duration(ms), Math.max(left + 12, Math.min(x(ms), this.width - 24)), this.height - 10);

        // The heap is only known right after a collection: a step line, not a slope.
        ctx.beginPath();
        ctx.moveTo(x(points[0]), y(points[1]));
        for (let i = 2; i < points.length; i += 2) {
            ctx.lineTo(x(points[i]), y(points[i - 1]));
            ctx.lineTo(x(points[i]), y(points[i + 1]));
        }
        ctx.lineTo(x(total), y(points[points.length - 1]));
        ctx.strokeStyle = c.gc;
        ctx.lineWidth = 2;
        ctx.lineJoin = "round";
        ctx.stroke();
        ctx.lineTo(x(total), y(0));
        ctx.lineTo(x(points[0]), y(0));
        ctx.closePath();
        ctx.globalAlpha = 0.12;
        ctx.fillStyle = c.gc;
        ctx.fill();
        ctx.globalAlpha = 1;

        if (this.hover >= left && this.hover <= left + plot) {
            const at = (this.hover - left) / plot * total;
            let index = 0;
            for (let i = 0; i < points.length; i += 2) if (points[i] <= at) index = i;
            ctx.fillStyle = c.muted;
            ctx.fillRect(Math.round(this.hover), top, 1, tall);
            ctx.beginPath();
            ctx.arc(this.hover, y(points[index + 1]), 4.5, 0, Math.PI * 2);
            ctx.fillStyle = c.gc;
            ctx.fill();
            ctx.strokeStyle = c.panel;
            ctx.lineWidth = 2;
            ctx.stroke();
            if (event) {
                showTip(event.clientX, event.clientY, add => {
                    add("div", "tv-tip-name", megabytes(points[index + 1]));
                    add("div", "tv-tip-line", text(`Tras la colección de ${duration(points[index])}`, `After the collection at ${duration(points[index])}`));
                });
            }
        }
    },
};

// ------------------------------------------------------------------ the start screen's backdrop: a flame graph that never ran

const backdrop = {
    canvas: null, ctx: null, width: 0, height: 0, boxes: null,

    mount(canvas) {
        this.canvas = canvas;
        let seed = 20261210;
        const random = () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296;
        const boxes = [];
        const grow = (x, w, depth) => {
            boxes.push(x, w, depth, random() < 0.34 ? 1 : 0, Math.floor(random() * 5));
            if (depth > 26 || w < 0.004) return;
            let at = x, left = w * (0.82 + random() * 0.18);
            while (left > 0.003) {
                const part = Math.min(left, w * (0.12 + random() * 0.7));
                if (random() < 0.86) grow(at, part, depth + 1);
                at += part;
                left -= part;
            }
        };
        grow(0, 1, 0);
        this.boxes = boxes;
        this.draw();
    },

    draw() {
        if (!this.canvas?.isConnected || !this.boxes || !fit(this)) return;
        const ctx = this.ctx, c = readColors(), row = Math.max(16, this.height / 30);
        ctx.clearRect(0, 0, this.width, this.height);
        for (let i = 0; i < this.boxes.length; i += 5) {
            const x = this.boxes[i] * this.width, w = this.boxes[i + 1] * this.width - 1.5, y = this.height - (this.boxes[i + 2] + 1) * row;
            if (w < 1) continue;
            ctx.fillStyle = (this.boxes[i + 3] ? c.app : c.framework)[this.boxes[i + 4]];
            ctx.fillRect(x, y, w, row - 1.5);
        }
    },
};

// ------------------------------------------------------------------ mounting

let observer;
function observe(canvas, view) {
    observer ??= new ResizeObserver(entries => {
        for (const entry of entries) entry.target.tvView?.[entry.target.tvView === timeline ? "layout" : "draw"]();
    });
    canvas.tvView = view;
    observer.observe(canvas.parentElement);
    canvas.parentElement.tvView = view;
}

/** Called once the workspace is in the document: binds the timeline and the flame graph to their canvases. */
export function mountWorkspace() {
    const timelineCanvas = document.getElementById("tv-timeline"), flameCanvas = document.getElementById("tv-flame");
    if (!timelineCanvas || !flameCanvas) return;
    timeline.mount(timelineCanvas);
    flame.mount(flameCanvas);
    observe(timelineCanvas, timeline);
    observe(flameCanvas, flame);
}

export function mountHeap() {
    const canvas = document.getElementById("tv-heap");
    if (!canvas) return;
    heap.mount(canvas);
    observe(canvas, heap);
}

export function mountBackdrop() {
    const canvas = document.getElementById("tv-backdrop");
    if (!canvas) return;
    backdrop.mount(canvas);
    observe(canvas, backdrop);
}

/** Called when the workspace or a canvas leaves: stops watching elements that are gone. */
export function unmount() {
    hideTip();
    observer?.disconnect();
    observer = undefined;
    for (const view of [timeline, flame, heap, backdrop]) if (view.canvas && !view.canvas.isConnected) view.canvas = null;
    for (const view of [timeline, flame, heap, backdrop]) if (view.canvas) observe(view.canvas, view);
}
