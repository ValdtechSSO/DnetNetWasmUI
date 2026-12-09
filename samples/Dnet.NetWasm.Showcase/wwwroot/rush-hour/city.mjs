// Rush Hour City's map. The C# engine (RushHour.Engine) moves the passengers, in a dedicated worker by default or, to compare,
// on the page itself; this module draws what it reports every 125 ms:
// - the crowd: dots flowing along each track in its direction's lane, as many as the passengers that crossed it (one dot stands
//   for a fixed number of passengers a second, shown in the legend), and tracks that glow with their traffic;
// - trains running each line and stopping at its stations (straight through Central when it is closed);
// - stations coloured by congestion, Ana's journey, a day/night cycle whose rush hours drive the demand;
// - the frame time of the page and the demand curve, in two small canvases.
// Station IDs match Transit.Lines. No HTML is parsed here (Trusted Types).

const stops = [[414,193],[361,146],[283,146],[239,102],[285,56],[415,56],[635,56],[739,145],[739,213],
    [655,284],[548,284],[480,248],[376,266],[225,266],[143,186],[505,111],[566,171],[519,202]];
const lines = [[0,1,2,3,4,5,6,7,8,9,10,11,0], [0,12,13,14,5,15,16,17,0]];
const colors = ["#73f1b1", "#ffae6f"];
const width = 900, height = 338;
// Which line each directed track belongs to (the lines share stations, never tracks); a bypass of Central stays on its line.
const trackLine = new Map();
lines.forEach((line, l) => {
    for (let i = 0; i < line.length - 1; i++) {
        trackLine.set(line[i] * 18 + line[i + 1], l);
        trackLine.set(line[i + 1] * 18 + line[i], l);
    }
});
for (const [a, b, l] of [[11, 1, 0], [1, 11, 0], [17, 12, 1], [12, 17, 1]]) trackLine.set(a * 18 + b, l);
const TICK_MS = 125;
const HOUR_MS = 2500;            // one simulated hour every 2.5 s: a day lasts a minute
const TARGET_DOTS = 2600;
const DOT_SPEED = 0.075;         // px per ms along a track
const TRAIN_SPEED = 0.11;
const DWELL_MS = 650;

// Demand over the day: morning and evening peaks, a lunch bump, quiet nights. 0.12–1 of the target rate.
export function demand(hour) {
    const g = (m, s) => Math.exp(-((hour - m) ** 2) / (2 * s * s));
    return Math.min(1, 0.12 + 0.88 * Math.max(g(8.2, 1.3), g(18, 1.6), 0.45 * g(13.5, 2.2)));
}

// 1 at night, 0 in daylight, with dawn (5–7 h) and dusk (19–22 h).
function night(hour) {
    if (hour < 5 || hour >= 22) return 1;
    if (hour < 7) return 1 - (hour - 5) / 2;
    if (hour >= 19) return (hour - 19) / 3;
    return 0;
}

function basemap() {
    const layer = document.createElement("canvas");
    layer.width = width * 2; layer.height = height * 2;
    const c = layer.getContext("2d");
    c.scale(2, 2);
    c.fillStyle = "#0f2229"; c.fillRect(0, 0, width, height);
    c.save(); c.rotate(-0.15);
    for (let x = -50; x < 950; x += 31) {
        for (let y = -25; y < 510; y += 22) {
            const green = (x + 2 * y) % 17 === 0;
            c.fillStyle = green ? "#1f4038" : "#182d34";
            c.fillRect(x + 2, y + 1, 26, 17);
            c.fillStyle = green ? "#264a3f" : "#1c3238";
            c.fillRect(x + 3, y + 3, 10, 12);
        }
    }
    c.restore();
    for (const [stroke, thickness] of [["#274549", 29], ["#14353d", 23], ["#1f474c", 1]]) {
        c.strokeStyle = stroke; c.lineWidth = thickness;
        c.beginPath(); c.moveTo(606, -10); c.bezierCurveTo(671, 72, 499, 100, 618, 183);
        c.bezierCurveTo(708, 251, 587, 267, 640, 355); c.stroke();
    }
    c.fillStyle = "#7f9898"; c.font = "600 10px system-ui"; c.textAlign = "center";
    for (const [label, x, y] of [["LAS HUERTAS", 158, 62], ["DISTRITO NORTE", 490, 28], ["CASCO ANTIGUO", 355, 214],
        ["ENSANCHE", 794, 82], ["DÁRSENA SUR", 565, 318]]) c.fillText(label, x, y);
    return layer;
}

// Lit windows for the night: fixed points on the blocks.
function windowsLayer() {
    const points = [];
    let s = 7;
    const rnd = () => (s = (s * 16807) % 2147483647) / 2147483647;
    for (let i = 0; i < 420; i++) points.push([rnd() * width, rnd() * height, rnd()]);
    return points;
}

// A polyline with cumulative lengths, for placing things by distance.
function polyline(points) {
    const acc = [0];
    for (let i = 1; i < points.length; i++) acc.push(acc[i - 1] + Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]));
    return { points, acc, length: acc[acc.length - 1] };
}

function at(poly, d) {
    const { points, acc } = poly;
    let i = 1;
    while (i < acc.length - 1 && acc[i] < d) i++;
    const seg = acc[i] - acc[i - 1] || 1;
    const u = Math.min(1, Math.max(0, (d - acc[i - 1]) / seg));
    const [ax, ay] = points[i - 1], [bx, by] = points[i];
    return [ax + (bx - ax) * u, ay + (by - ay) * u, Math.atan2(by - ay, bx - ax)];
}

// The path a passenger takes over a directed track; a bypass of a closed Central still follows its rails.
function trackPath(a, b) {
    const bypass = (a === 11 && b === 1) || (a === 1 && b === 11) || (a === 17 && b === 12) || (a === 12 && b === 17);
    return polyline(bypass ? [stops[a], stops[0], stops[b]] : [stops[a], stops[b]]);
}

// A train timetable for one line: travel and dwell, Central skipped when closed.
function timetable(line, closed) {
    const legs = [];
    let t = 0;
    for (let i = 0; i < line.length - 1; i++) {
        const a = stops[line[i]], b = stops[line[i + 1]];
        const dwell = closed && line[i] === 0 ? 0 : DWELL_MS;
        legs.push({ kind: "dwell", from: t, to: t + dwell, a });
        t += dwell;
        const travel = Math.hypot(b[0] - a[0], b[1] - a[1]) / TRAIN_SPEED;
        legs.push({ kind: "move", from: t, to: t + travel, a, b });
        t += travel;
    }
    return { legs, cycle: t };
}

function trainAt(table, time) {
    const t = ((time % table.cycle) + table.cycle) % table.cycle;
    for (const leg of table.legs) {
        if (t < leg.to || leg === table.legs[table.legs.length - 1]) {
            if (leg.kind === "dwell") return { x: leg.a[0], y: leg.a[1], angle: null };
            const u = (t - leg.from) / (leg.to - leg.from);
            return { x: leg.a[0] + (leg.b[0] - leg.a[0]) * u, y: leg.a[1] + (leg.b[1] - leg.a[1]) * u, angle: Math.atan2(leg.b[1] - leg.a[1], leg.b[0] - leg.a[0]) };
        }
    }
    return { x: table.legs[0].a[0], y: table.legs[0].a[1], angle: null };
}

function compact(n) {
    if (n >= 1e6) return (n / 1e6).toFixed(1) + "M";
    if (n >= 1e4) return Math.round(n / 1e3) + "K";
    if (n >= 1e3) return (n / 1e3).toFixed(1) + "K";
    return String(n);
}

function circle(ctx, x, y, r, fill) {
    ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fillStyle = fill; ctx.fill();
}

export function start(workerUrl, names, session, report) {
    const stationNames = names.slice(0, 18);
    const [workerLabel = "Web Worker", mainLabel = "Main thread"] = names.slice(18);
    const canvas = document.querySelector("#rh-map");
    const ctx = canvas.getContext("2d");
    const framesCanvas = document.querySelector("#rh-frames");
    const demandCanvas = document.querySelector("#rh-demand");
    const streets = basemap();
    const lights = windowsLayer();
    const worker = new Worker(workerUrl, { type: "module", name: "Rush Hour City" });
    const engineUrl = new URL("./RushHour.Engine.mjs", String(workerUrl)).href;
    let pageEngine = null, pageEngineLoading = null;

    let pending = null, failed = false, snapshot = null, lastReport = -Infinity;
    let sent = 0, lastAna = 0, frames = 0, movesDone = 0, fps = 0, actualRate = 0, worst = 0, worstWindow = 0;
    let windowStart = performance.now(), frameId, camera, scale = 1, left = 0, top = 0, lastFrame = 0;
    let previousPopulation = 0, previousClosed, previousPause, previousMain;
    let hour = 7, computeMs = 0, computeWindow = 0, computeCount = 0, perDot = 1;
    let anaAnim = { from: 11, to: 11, at: 0 };
    const frameTimes = new Float32Array(120);
    let frameIndex = 0;
    const particles = new Map();      // directed track -> { path, count, seed }
    let tables = null, tablesClosed = null;

    const fail = message => {
        if (failed || session.disposed) return;
        failed = true; worker.terminate(); report("error|" + message);
    };

    function receive(job, data) {
        if (session.disposed || !job) return;
        const [population, , closed, paused, , , mainThread] = session.settings;
        if (job.population !== population || job.closed !== closed || job.paused !== paused || job.mainThread !== mainThread) return;
        const fields = data.split("|");
        const now = performance.now();
        const changed = !snapshot || snapshot.population !== population || snapshot.closed !== closed
            || snapshot.paused !== paused || snapshot.mainThread !== mainThread;
        const ana = Number(fields[1]);
        const anaFrom = Number(fields[8]);
        if (snapshot && ana !== snapshot.ana) anaAnim = { from: anaFrom, to: ana, at: now };
        const flows = new Map();
        let total = 0;
        if (fields[6]) {
            for (const pair of fields[6].split(";")) {
                const [key, count] = pair.split(":").map(Number);
                flows.set(key, count);
                total += count;
            }
        }
        snapshot = { population, closed, paused, mainThread, ana, destination: Number(fields[2]),
            loads: fields[5].split(",").map(Number), flows, total };
        // One dot stands for `perDot` passengers a tick; smoothed so the legend does not flicker.
        const unit = Math.max(1, total / TARGET_DOTS);
        perDot = changed ? unit : perDot + (unit - perDot) * 0.2;
        for (const [key, count] of flows) {
            if (!particles.has(key)) particles.set(key, { path: trackPath(Math.floor(key / 18), key % 18), count: 0, seed: Math.random() });
        }
        computeWindow += Number(fields[7]);
        computeCount++;
        movesDone += job.moves + Number(job.ana);
        if (changed || now - lastReport >= 480) {
            computeMs = computeCount ? computeWindow / computeCount : 0;
            computeWindow = 0; computeCount = 0;
            const perSecond = Math.max(1, Math.round(perDot * 1000 / TICK_MS));
            report([...fields.slice(0, 6), paused ? 0 : actualRate, fps, computeMs.toFixed(2), worst.toFixed(1),
                hour.toFixed(2), perSecond, mainThread ? 1 : 0].join("|"));
            lastReport = now;
        }
    }

    worker.onerror = event => fail(event.message || "Worker failed to load");
    worker.onmessageerror = () => fail("Invalid simulation response");
    worker.onmessage = ({ data }) => {
        if (data.error) { fail(data.error); return; }
        const job = pending;
        pending = null;
        receive(job, data);
    };

    function loadPageEngine() {
        pageEngineLoading ??= import(engineUrl).then(module => module.open()).then(engine => { pageEngine = engine; })
            .catch(error => fail(error.message || "The engine did not load on the page"));
    }

    function drawFrames() {
        if (!framesCanvas) return;
        const r = framesCanvas.getBoundingClientRect();
        const dpr = Math.min(2, window.devicePixelRatio || 1);
        const w = Math.max(1, Math.round(r.width * dpr)), h = Math.max(1, Math.round(r.height * dpr));
        if (framesCanvas.width !== w || framesCanvas.height !== h) { framesCanvas.width = w; framesCanvas.height = h; }
        const c = framesCanvas.getContext("2d");
        c.setTransform(dpr, 0, 0, dpr, 0, 0);
        c.clearRect(0, 0, r.width, r.height);
        const max = 50;   // ms at the top
        const bw = r.width / frameTimes.length;
        const budget = r.height - (1000 / 60) / max * r.height;
        for (let i = 0; i < frameTimes.length; i++) {
            const v = frameTimes[(frameIndex + i) % frameTimes.length];
            const bh = Math.min(r.height, v / max * r.height);
            c.fillStyle = v > 1000 / 55 ? "#f87171" : v > 1000 / 90 ? "#fbbf24" : "#4ade80";
            c.fillRect(i * bw, r.height - bh, Math.max(1, bw - 1), bh);
        }
        c.strokeStyle = "rgba(255,255,255,0.45)"; c.setLineDash([4, 4]); c.lineWidth = 1;
        c.beginPath(); c.moveTo(0, budget); c.lineTo(r.width, budget); c.stroke(); c.setLineDash([]);
        c.fillStyle = "rgba(255,255,255,0.7)"; c.font = "600 10px system-ui"; c.fillText("16.7 ms", 4, budget - 4);
    }

    function drawDemand() {
        if (!demandCanvas) return;
        const r = demandCanvas.getBoundingClientRect();
        const dpr = Math.min(2, window.devicePixelRatio || 1);
        const w = Math.max(1, Math.round(r.width * dpr)), h = Math.max(1, Math.round(r.height * dpr));
        if (demandCanvas.width !== w || demandCanvas.height !== h) { demandCanvas.width = w; demandCanvas.height = h; }
        const c = demandCanvas.getContext("2d");
        c.setTransform(dpr, 0, 0, dpr, 0, 0);
        c.clearRect(0, 0, r.width, r.height);
        const pad = 14;
        const ph = r.height - pad;
        const grad = c.createLinearGradient(0, 0, 0, ph);
        grad.addColorStop(0, "rgba(255, 174, 111, 0.55)");
        grad.addColorStop(1, "rgba(115, 241, 177, 0.08)");
        c.beginPath(); c.moveTo(0, ph);
        for (let x = 0; x <= r.width; x += 2) c.lineTo(x, ph - demand(x / r.width * 24) * (ph - 6));
        c.lineTo(r.width, ph); c.closePath(); c.fillStyle = grad; c.fill();
        c.beginPath();
        for (let x = 0; x <= r.width; x += 2) { const y = ph - demand(x / r.width * 24) * (ph - 6); x ? c.lineTo(x, y) : c.moveTo(x, y); }
        c.strokeStyle = "#ffae6f"; c.lineWidth = 1.5; c.stroke();
        const hx = hour / 24 * r.width;
        c.strokeStyle = "#fff"; c.lineWidth = 1.5;
        c.beginPath(); c.moveTo(hx, 0); c.lineTo(hx, ph); c.stroke();
        circle(c, hx, ph - demand(hour) * (ph - 6), 4, "#fff");
        c.fillStyle = "rgba(255,255,255,0.6)"; c.font = "600 9px system-ui"; c.textAlign = "center";
        for (const t of [0, 6, 12, 18, 24]) c.fillText(String(t).padStart(2, "0") + "h", Math.min(r.width - 10, Math.max(10, t / 24 * r.width)), r.height - 2);
    }

    function draw(now) {
        const [, , closed, paused, follow, station, mainThread] = session.settings;
        const rect = canvas.getBoundingClientRect();
        const dpr = Math.min(2, window.devicePixelRatio || 1);
        const w = Math.max(1, Math.round(rect.width * dpr)), h = Math.max(1, Math.round(rect.height * dpr));
        if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        ctx.fillStyle = "#0f2229"; ctx.fillRect(0, 0, rect.width, rect.height);

        // Ana's position, animated over her last hop.
        const anaT = Math.min(1, (now - anaAnim.at) / 700);
        const anaPath = trackPath(anaAnim.from, anaAnim.to);
        const [anaX, anaY] = anaAnim.from === anaAnim.to ? stops[anaAnim.to] : at(anaPath, anaPath.length * anaT);

        const target = follow ? [anaX, anaY, 1.9] : [width / 2, height / 2, 1];
        camera ??= [...target];
        const easing = matchMedia("(prefers-reduced-motion: reduce)").matches ? 1 : 0.1;
        for (let i = 0; i < 3; i++) camera[i] += (target[i] - camera[i]) * easing;
        scale = Math.min(rect.width / (width - 120), rect.height / height) * camera[2];
        left = rect.width / 2 - camera[0] * scale; top = rect.height / 2 - camera[1] * scale;
        ctx.save();
        ctx.translate(left, top); ctx.scale(scale, scale);
        ctx.drawImage(streets, 0, 0, width, height);

        // Day and night.
        const nf = night(hour);
        if (nf > 0) {
            ctx.fillStyle = `rgba(3, 8, 28, ${0.5 * nf})`;
            ctx.fillRect(-50, -50, width + 100, height + 100);
            ctx.fillStyle = `rgba(255, 214, 120, ${0.75 * nf})`;
            for (const [x, y, k] of lights) if (k < 0.35 + 0.65 * nf) ctx.fillRect(x, y, 1.6, 1.6);
        }
        const dusk = Math.max(0, 1 - Math.abs(hour - 6.3) / 1.2) + Math.max(0, 1 - Math.abs(hour - 20) / 1.4);
        if (dusk > 0) {
            ctx.fillStyle = `rgba(255, 128, 64, ${0.14 * Math.min(1, dusk)})`;
            ctx.fillRect(-50, -50, width + 100, height + 100);
        }

        const lineCount = (snapshot?.population ?? 0) >= 10000 ? 2 : 1;
        ctx.lineJoin = "round"; ctx.lineCap = "round";

        // Tracks, glowing with their traffic (both directions).
        let maxFlow = 1;
        const undirected = new Map();
        if (snapshot) {
            for (const [key, count] of snapshot.flows) {
                const a = Math.floor(key / 18), b = key % 18;
                const k = a < b ? a * 18 + b : b * 18 + a;
                const v = (undirected.get(k) ?? 0) + count;
                undirected.set(k, v);
                if (v > maxFlow) maxFlow = v;
            }
        }
        for (let l = 0; l < lineCount; l++) {
            const line = lines[l];
            ctx.lineWidth = 10; ctx.strokeStyle = "#0c1d23";
            ctx.beginPath(); line.forEach((id, i) => i ? ctx.lineTo(...stops[id]) : ctx.moveTo(...stops[id])); ctx.stroke();
        }
        ctx.globalCompositeOperation = "lighter";
        for (let l = 0; l < lineCount; l++) {
            const line = lines[l];
            for (let i = 0; i < line.length - 1; i++) {
                const a = line[i], b = line[i + 1];
                const k = a < b ? a * 18 + b : b * 18 + a;
                const heat = paused ? 0 : (undirected.get(k) ?? 0) / maxFlow;
                if (heat <= 0.02) continue;
                ctx.strokeStyle = colors[l] + Math.round(30 + heat * 70).toString(16).padStart(2, "0");
                ctx.lineWidth = 6 + heat * 12;
                ctx.beginPath(); ctx.moveTo(...stops[a]); ctx.lineTo(...stops[b]); ctx.stroke();
            }
        }
        ctx.globalCompositeOperation = "source-over";
        for (let l = 0; l < lineCount; l++) {
            const line = lines[l];
            ctx.lineWidth = 3.5; ctx.strokeStyle = colors[l];
            ctx.beginPath(); line.forEach((id, i) => i ? ctx.lineTo(...stops[id]) : ctx.moveTo(...stops[id])); ctx.stroke();
        }

        // The crowd: dots in each direction's lane, as many as the passengers crossing.
        if (snapshot && !paused) {
            const batches = [new Path2D(), new Path2D()];
            const dt = lastFrame ? now - lastFrame : 16;
            for (const [key, p] of particles) {
                const flow = snapshot.flows.get(key) ?? 0;
                const targetCount = Math.min(140, flow / perDot);
                p.count += (targetCount - p.count) * Math.min(1, dt / 400);
                const n = Math.floor(p.count);
                if (n <= 0) continue;
                const path = batches[trackLine.get(key) ?? 0];
                const len = p.path.length;
                const offset = (now * DOT_SPEED) / len + p.seed;
                for (let j = 0; j < n; j++) {
                    const u = (offset + j / n) % 1;
                    const [x, y, angle] = at(p.path, u * len);
                    // Keep right: each direction gets its own lane.
                    const ox = Math.sin(angle) * -3.2, oy = Math.cos(angle) * 3.2;
                    path.rect(x + ox - 1.1, y + oy - 1.1, 2.2, 2.2);
                }
            }
            ctx.fillStyle = "#c9ffe4"; ctx.fill(batches[0]);
            ctx.fillStyle = "#ffe0c4"; ctx.fill(batches[1]);
        }

        // Trains.
        if (!tables || tablesClosed !== closed) {
            tables = lines.map(line => timetable(line, closed));
            tablesClosed = closed;
        }
        for (let l = 0; l < lineCount; l++) {
            const count = l === 0 ? 5 : 4;
            for (let k = 0; k < count; k++) {
                const time = paused ? 0 : now;
                const t = trainAt(tables[l], time + k * tables[l].cycle / count);
                ctx.save();
                ctx.translate(t.x, t.y);
                ctx.rotate(t.angle ?? 0);
                ctx.shadowColor = colors[l]; ctx.shadowBlur = 10;
                ctx.fillStyle = "#f8fff9";
                ctx.beginPath(); ctx.roundRect(-9, -3.4, 18, 6.8, 3.4); ctx.fill();
                ctx.shadowBlur = 0;
                ctx.fillStyle = colors[l];
                ctx.fillRect(-6, -1.6, 12, 3.2);
                ctx.restore();
            }
        }

        // Stations: halo by share, colour by congestion.
        const population = snapshot?.population || 1;
        const count = lineCount === 2 ? 18 : 12;
        const average = population / count;
        const selected = follow ? snapshot?.ana ?? 11 : station;
        const pulse = 0.5 + 0.5 * Math.sin(now / 420);
        for (let i = 0; i < count; i++) {
            const [x, y] = stops[i];
            const load = snapshot?.loads[i] ?? 0;
            const ratio = load / average;
            const status = i === 0 && closed ? "#ff6b6b" : ratio < 0.85 ? "#4ade80" : ratio < 1.3 ? "#fbbf24" : "#f87171";
            const share = load / population;
            const r = 7 + Math.min(20, share * 140) + pulse * 2;
            const g = ctx.createRadialGradient(x, y, 2, x, y, r);
            g.addColorStop(0, status + "66"); g.addColorStop(1, status + "00");
            circle(ctx, x, y, r, g);
            circle(ctx, x, y, 6.5, "#0d2026");
            circle(ctx, x, y, 4.6, status);
            if (i === selected) {
                ctx.strokeStyle = "#fff"; ctx.lineWidth = 1.6; ctx.beginPath(); ctx.arc(x, y, 11, 0, 2 * Math.PI); ctx.stroke();
            }
            if (i === 0 && closed) {
                ctx.strokeStyle = `rgba(255, 107, 107, ${0.4 + 0.6 * pulse})`; ctx.lineWidth = 2;
                ctx.beginPath(); ctx.arc(x, y, 15 + pulse * 6, 0, 2 * Math.PI); ctx.stroke();
                ctx.strokeStyle = "#3b0d12"; ctx.lineWidth = 2;
                ctx.beginPath(); ctx.moveTo(x - 3, y - 3); ctx.lineTo(x + 3, y + 3); ctx.moveTo(x + 3, y - 3); ctx.lineTo(x - 3, y + 3); ctx.stroke();
            }
            if (rect.width < 540 && i !== 0 && i !== 5 && i !== selected) continue;
            const above = i === 5 || i === 4 || i === 6 || i === 1 || i === 15;
            const ly = y + (above ? -15 : 22);
            ctx.textAlign = "center";
            ctx.font = (i === selected ? "bold " : "600 ") + Math.max(11, 10 / scale) + "px system-ui";
            ctx.lineWidth = 4; ctx.strokeStyle = "#0d2026";
            ctx.strokeText(stationNames[i], x, ly); ctx.fillStyle = i === selected ? "#fff" : "#dbe9e4"; ctx.fillText(stationNames[i], x, ly);
            if (snapshot) {
                ctx.font = "700 " + Math.max(9, 8.5 / scale) + "px system-ui";
                const cy = ly + (above ? -11 : 11);
                ctx.strokeText(compact(load), x, cy); ctx.fillStyle = status; ctx.fillText(compact(load), x, cy);
            }
        }

        // Ana.
        if (snapshot) {
            ctx.save();
            ctx.shadowColor = "#ff5fd2"; ctx.shadowBlur = 12;
            circle(ctx, anaX, anaY, 4.2, "#ff5fd2");
            ctx.restore();
            ctx.strokeStyle = "rgba(255, 95, 210, 0.6)"; ctx.lineWidth = 1.2;
            ctx.beginPath(); ctx.arc(anaX, anaY, 7 + pulse * 3, 0, 2 * Math.PI); ctx.stroke();
            ctx.font = "700 10px system-ui"; ctx.textAlign = "left";
            ctx.lineWidth = 3; ctx.strokeStyle = "#0d2026"; ctx.strokeText("Ana", anaX + 8, anaY - 7);
            ctx.fillStyle = "#ff9be6"; ctx.fillText("Ana", anaX + 8, anaY - 7);
        }
        ctx.restore();

        // Overlay (screen space): the clock and which thread runs C#.
        const hh = Math.floor(hour), mm = Math.floor((hour - hh) * 60);
        ctx.textAlign = "left";
        ctx.fillStyle = "rgba(4, 14, 18, 0.62)";
        ctx.beginPath(); ctx.roundRect(12, 12, 118, 46, 10); ctx.fill();
        ctx.fillStyle = "#f2fff8"; ctx.font = "700 24px ui-monospace, SFMono-Regular, Menlo, monospace";
        ctx.fillText(`${String(hh).padStart(2, "0")}:${String(mm).padStart(2, "0")}`, 22, 43);
        ctx.fillStyle = nf > 0.5 ? "#9fb7ff" : "#ffd27a";
        circle(ctx, 116, 26, 5, ctx.fillStyle);
        const badge = "C# · " + (mainThread ? mainLabel : workerLabel);
        ctx.font = "700 12px system-ui";
        const bw = ctx.measureText(badge).width + 26;
        ctx.fillStyle = mainThread ? "rgba(127, 29, 29, 0.85)" : "rgba(6, 78, 59, 0.85)";
        ctx.beginPath(); ctx.roundRect(rect.width - bw - 12, 12, bw, 28, 14); ctx.fill();
        circle(ctx, rect.width - bw + 2, 26, 4, mainThread ? "#fca5a5" : "#6ee7b7");
        ctx.fillStyle = "#f8fafc"; ctx.fillText(badge, rect.width - bw + 12, 30);
        if (mainThread && !pageEngine) {
            ctx.fillStyle = "rgba(4, 14, 18, 0.7)"; ctx.fillRect(0, rect.height - 26, rect.width, 26);
            ctx.fillStyle = "#fecaca"; ctx.fillText("…", 14, rect.height - 9);
        }
    }

    function frame(now) {
        if (session.disposed || failed) return;
        const [population, rate, closed, paused, , , mainThread] = session.settings;
        const dt = lastFrame ? now - lastFrame : 16;
        if (!paused) hour = (hour + Math.min(dt, 100) / HOUR_MS) % 24;
        const changed = population !== previousPopulation || closed !== previousClosed || paused !== previousPause || mainThread !== previousMain;
        if (mainThread && !pageEngine) loadPageEngine();
        const ready = mainThread ? !!pageEngine : !pending;
        if (ready && (changed || now - sent >= TICK_MS)) {
            const elapsed = changed ? 0 : Math.min(now - sent, 250);
            if (population !== previousPopulation || previousPause !== paused || previousMain !== mainThread) {
                lastAna = now; windowStart = now; frames = 0; movesDone = 0; actualRate = 0; worstWindow = 0;
                for (const p of particles.values()) p.count = 0;
            }
            const ana = !paused && now - lastAna >= 1800;
            if (ana) lastAna = now;
            const moves = paused ? 0 : Math.floor(rate * demand(hour) * elapsed / 1000);
            const job = { population, closed, paused, ana, moves, mainThread };
            previousPopulation = population; previousClosed = closed; previousPause = paused; previousMain = mainThread; sent = now;
            if (mainThread) {
                // The same C# engine, on the page: these moves block this frame.
                try {
                    receive(job, pageEngine.advance(population, moves, closed, ana, hour));
                } catch (error) {
                    fail(error.message || "The engine failed on the page");
                    return;
                }
            } else {
                pending = job;
                worker.postMessage([population, moves, closed, ana, hour]);
            }
        }
        if (lastFrame) {
            frameTimes[frameIndex] = dt;
            frameIndex = (frameIndex + 1) % frameTimes.length;
            if (dt > worstWindow) worstWindow = dt;
        }
        frames++;
        if (now - windowStart >= 1000) {
            fps = Math.round(frames * 1000 / (now - windowStart));
            actualRate = Math.round(movesDone * 1000 / (now - windowStart));
            worst = worstWindow;
            frames = 0; movesDone = 0; worstWindow = 0; windowStart = now;
        }
        draw(now);
        drawFrames();
        drawDemand();
        lastFrame = now;
        frameId = requestAnimationFrame(frame);
    }

    function pick(event) {
        const r = canvas.getBoundingClientRect();
        const x = (event.clientX - r.left - left) / scale, y = (event.clientY - r.top - top) / scale;
        const index = stops.findIndex(([sx, sy], i) => (i < 12 || snapshot?.population >= 10000) && Math.hypot(sx - x, sy - y) < 15 / scale);
        if (index >= 0) report("station|" + index);
    }
    canvas.addEventListener("click", pick);
    frameId = requestAnimationFrame(frame);
    return () => { cancelAnimationFrame(frameId); canvas.removeEventListener("click", pick); worker.terminate(); };
}
