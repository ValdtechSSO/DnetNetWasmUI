import { t, translate, language, localize } from "./locale.mjs";
import { methodology, photonBuild } from "./methodology.mjs";
import { aggregate, verdict } from "./benchmark.mjs";
import { operations, catalog, browserOps, samplingFilters } from "./operations.mjs";
import { attachDocs } from "./docs.mjs";

const $ = selector => document.querySelector(selector);
const all = selector => [...document.querySelectorAll(selector)];
localize(new URLSearchParams(location.search).get("lang"));
$(".rust .tag").textContent = photonBuild.label;
function labLinks() {
    for (const id of ["precision", "graphics"]) $("#" + id).href = id + ".html?lang=" + language;
}
labLinks();
const format = value => value.toLocaleString(language, { minimumFractionDigits: 2, maximumFractionDigits: 3 });
const time = value => value ? format(value) : "≈ 0";
const dimensions = ({ width, height }) => width + " × " + height;
const panels = [$("#rust"), $("#net")];
const history = [];
let worker, source, latest, busy = false, mode = "side";
const workerUrl = new URL("./worker.mjs", import.meta.url).href;
const trusted = window.trustedTypes?.createPolicy("dnet-image-lab-worker", { createScriptURL: () => workerUrl });

function element(type, text, className = "") {
    const node = document.createElement(type);
    node.textContent = text;
    node.className = className;
    return node;
}

function download(blob, name) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(blob);
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 5000);
}

function theme(dark) {
    document.documentElement.dataset.theme = dark ? "dark" : "light";
    $("#theme").setAttribute("aria-pressed", String(dark));
    $("#theme use").setAttribute("href", dark ? "#sun" : "#moon");
}
$("#theme").onclick = () => theme(document.documentElement.dataset.theme !== "dark");
function methodLink(open) {
    const url = new URL(location.href);
    url.hash = open ? "method" : "";
    window.history.replaceState(null, "", url);
}
$("#info").onclick = () => { methodLink(true); $("#method").showModal(); };
$("#method").onclose = () => methodLink(false);
methodology($("#method-content"));
if (location.hash === "#method") $("#method").showModal();

function populate() {
    $("#sampling").replaceChildren(...samplingFilters.map((label, i) => new Option(translate(label), i + 1)).reverse());
    $("#op").replaceChildren();

    for (const group of new Set(catalog.map(o => o.group))) {
        const list = document.createElement("optgroup");
        list.label = translate(group);
        for (const op of catalog.filter(o => o.group === group)) list.append(new Option(translate(op.label) + " · " + op.id, op.id));
        $("#op").append(list);
    }
}

const selected = () => catalog.find(o => o.id === $("#op").value);
function parameters() {
    const { param, id } = selected();
    $("#sampling").hidden = id !== "resize" && id !== "resize_img_browser";
    $("#sampling").value = "5";
    const [label, values, initial, unit = ""] = param ?? ["Parámetro", ["Sin ajuste"], "Sin ajuste"];
    $("#parameter").textContent = translate(label);
    $("#value").replaceChildren(...values.map(v => new Option(translate(v) + unit, v, false, v === initial)));
    $("#value").disabled = !param;
}
populate();
const initialUrl = new URL(location.href);
const initialOperation = initialUrl.searchParams.get("op");
if (catalog.some(op => op.id === initialOperation)) {
    $("#op").value = initialOperation;
    initialUrl.searchParams.delete("op");
    window.history.replaceState(null, "", initialUrl);
}
parameters();
$("#op").onchange = () => { parameters(); run(); };
attachDocs("comparison", id => {
    $("#op").value = id;
    $("#op").dispatchEvent(new Event("change"));
});
$("#sampling").onchange = $("#value").onchange = $("#runs").onchange = () => run();
$("#metric").onchange = () => { if (latest) renderTimes(); renderHistory(); summarize(); };
let batch = false, cancelled = false, lastSeries;
function updateBatch() {
    $("#batch").textContent = batch ? t("Cancelar serie", "Cancel suite") : t("Probar las " + operations.length + " funciones", "Run all " + operations.length + " functions");
    $("#batch").disabled = busy && !batch;
    $("#clear").disabled = !history.length || batch;
    $("#csv").disabled = !history.length;
}
updateBatch();
$("#batch").onclick = () => {
    if (busy) cancel();
    else {
        lastSeries = null;
        cancelled = false;
        delete $("#summary").dataset.scores;
        batch = true;
        run(true);
    }
};
function cancel() {
    generation++;
    connection?.(Error(t("Cancelado", "Cancelled")));
    if (batch) { cancelled = true; $("#summary").textContent = t("Serie cancelada", "Suite cancelled"); }
    worker?.terminate();
    worker = undefined;
    if (latest) {
        $("#op").value = latest.record.id;
        parameters();
        if (selected().param) $("#value").value = latest.record.value;
        $("#runs").value = latest.record.runs;
        $("#sampling").value = latest.record.filter;
    }
    setBusy(false);
}
$("#settings").onsubmit = event => {
    event.preventDefault();
    if (busy) cancel();
    else run();
};

function setBusy(active, status) {
    busy = active;
    $("#language").disabled = active;
    $("#metric").disabled = active;
    if (!active) batch = false;
    updateBatch();
    for (const field of all("#settings select,#pick,#restore,#sampling")) field.disabled = active;
    if (!selected().param) $("#value").disabled = true;
    $("#workspace").setAttribute("aria-busy", String(active));
    $("#loading").hidden = !active;
    $("#loading").textContent = status ?? "";
    $("#state").textContent = active ? status : latest ? t("Motores listos", "Engines ready") : t("Sin resultados", "No results");
    $("#run").disabled = !source;
    $("#run span").textContent = active ? t("Cancelar", "Cancel") : t("Comparar", "Compare");
    $("#run").classList.toggle("cancel", active);
    for (const button of all("#modes button")) button.disabled = active || !comparable();
    all(".download").forEach((button, i) => button.disabled = active || !latest?.results[i].pixels);
}

function fail(error) {
    worker?.terminate();
    worker = undefined;
    $("#error").textContent = error.message || t("No se pudo completar la comparación.", "Comparison failed.");
    $("#error").hidden = false;
    setBusy(false);
}

async function decode(blob) {
    const bitmap = await createImageBitmap(blob);
    try {
        const { width, height } = bitmap;
        if (width * height > 12000000 || Math.max(width, height) > 16384)
            throw Error(t("Elige una imagen de hasta 12 megapíxeles y 16.384 px por lado.", "Choose an image up to 12 megapixels and 16,384 px per side."));
        const canvas = document.createElement("canvas");
        canvas.width = width;
        canvas.height = height;
        const ctx = canvas.getContext("2d");
        ctx.drawImage(bitmap, 0, 0);
        const pixels = new Uint8Array(ctx.getImageData(0, 0, width, height).data.buffer);
        return { width, height, pixels };
    } finally { bitmap.close(); }
}

let thumbnail;
async function load(file) {
    if (busy) return;
    setBusy(true, t("Abriendo imagen…", "Opening image…"));
    $("#run").disabled = true;
    $("#error").hidden = true;
    try {
        const blob = file ?? await (await fetch("./dolomitas.jpg")).blob();
        if (!["image/jpeg", "image/png", "image/webp"].includes(blob.type) || blob.size > 32 * 1024 ** 2)
            throw Error(t("Selecciona un PNG, JPEG o WebP de hasta 32 MiB.", "Choose a PNG, JPEG or WebP up to 32 MiB."));
        source = { ...await decode(blob), name: file?.name ?? "Dolomitas.jpg" };
        if (thumbnail) URL.revokeObjectURL(thumbnail);
        thumbnail = URL.createObjectURL(blob);
        $("#thumbnail").src = thumbnail;
        $("#filename").textContent = $("#filename").title = source.name;
        $("#source-size").textContent = dimensions(source) + " px · " + Math.ceil(blob.size / 1024) + " KB";
        $("#restore").hidden = !file;
        latest = null;
        $("#note").hidden = $("#panels").hidden = $("#performance").hidden = $("#parity").hidden = true;
        run();
    } catch (e) { fail(e.name === "InvalidStateError" ? Error(t("No se pudo leer la imagen.", "Could not read the image.")) : e); }
}
$("#pick").onclick = () => $("#file").click();
$("#file").onchange = event => {
    const file = event.target.files[0];
    if (file) load(file);
    event.target.value = "";
};
$("#restore").onclick = () => load();
window.ondragover = event => { event.preventDefault(); document.body.classList.add("drop"); };
window.ondragleave = event => { if (!event.relatedTarget) document.body.classList.remove("drop"); };
window.ondrop = event => {
    event.preventDefault();
    document.body.classList.remove("drop");
    if (event.dataTransfer.files[0]) load(event.dataTransfer.files[0]);
};

let connection;
function execute(request, progress) {
    if (browserOps.has(request.id))
        return import("./compare.mjs").then(module => module.compare(request, progress));
    worker ??= new Worker(trusted?.createScriptURL(workerUrl) ?? workerUrl, { type: "module" });
    return new Promise((resolve, reject) => {
        connection = reject;
        worker.onerror = () => reject(Error(t("Error del trabajador de WebAssembly.", "WebAssembly worker error.")));
        worker.onmessage = ({ data }) => {
            if ("progress" in data) progress(data);
            else if (data.error) reject(Error(data.error));
            else resolve(data);
        };
        worker.postMessage(request);
    }).finally(() => { connection = null; });
}

function describe(status, op) {
    if (status === "reference") return t("C# verificado por fórmula", "C# checked by formula");
    if (status === "trap") return t("Fallo en Rust · C# verificado", "Rust trap · C# checked");
    if (status === "random") return t("Ruido aleatorio · C# verificado", "Random noise · C# checked");
    if (status === "ties") return t("Empates válidos", "Valid ties");
    if (status === "error") return "Error";
    if (status === "mismatch") return t("Diferencias", "Differences");
    if (op.id === "run") return t("Texto idéntico", "Identical text");
    return op.mime || op.id === "base64_to_vec" ? t("Archivos idénticos", "Identical files") : t("Píxeles idénticos", "Identical pixels");
}

function labelFor(record, lang = language) {
    const op = catalog.find(o => o.id === record.id);
    const filter = samplingFilters[record.filter - 1];
    return translate(op.label, lang) + (["resize", "resize_img_browser"].includes(record.id) ? " · " + translate(filter, lang) : "") +
        (op.param ? " · " + translate(record.value, lang) + (op.param[3] ?? "") : "");
}

function noteFor(r) {
    if (r.failure) return t("Primera diferencia en la ronda ", "First difference in round ") + r.failure.round +
        t(", llamada ", ", call ") + r.failure.call + ".";
    if (r.oil) return r.oil.different + t(" píxeles distintos entre ", " different pixels among ") + r.oil.tied +
        t(" empates en la última pareja con empates.", " ties in the last pair with ties.");
    if (r.status === "trap") return t("Photon 0.3.3 falló al iniciar el generador aleatorio. C# se comprobó con semilla fija.",
        "Photon 0.3.3 failed to start its random generator. C# was checked with a fixed seed.");
    if (r.status === "random") return t("C# se verifica por separado con semilla fija.", "C# is checked separately with a fixed seed.");
    if (r.status === "reference") return t("Rust descarta el resultado. C# se verifica con una fórmula independiente.",
        "Rust discards the result. C# is checked against an independent formula.");
    if (r.id === "to_image_data") return (r.reuse
        ? t("C# reutiliza solo la copia descartada.", "C# only reuses the discarded copy.")
        : t("C# reserva memoria nueva para cada copia.", "C# allocates fresh memory for each copy.")) +
        t(" Rust puede devolver una vista de memoria reutilizable.", " Rust can return a view into reusable memory.");
    return r.error ?? "";
}

let generation = 0, seriesId = 0;
async function run(series = false) {
    if (!source) return;
    const token = ++generation;
    seriesId++;
    $("#error").hidden = true;
    const runs = Number($("#runs").value);
    const queue = series ? operations : [selected()];
    const startCount = history.length;
    setBusy(true, t("Preparando…", "Preparing…"));
    for (const [index, op] of queue.entries()) {
        if (series) {
            $("#op").value = op.id;
            parameters();
            $("#value").disabled = true;
        }
        const filter = Number($("#sampling").value);
        const value = op.param ? op.param[1][$("#value").selectedIndex] : null;
        const info = { id: op.id, name: source.name, runs, value, filter, input: dimensions(source), series: seriesId };
        const progress = ({ progress }) => {
            if (token !== generation) return;
            const prefix = series ? (index + 1) + "/" + operations.length + " · " : "";
            $("#state").textContent = $("#loading").textContent = prefix + (progress ? t("Midiendo " + progress + " de " + runs, "Measuring " + progress + " of " + runs) : t("Calentando…", "Warming up…"));
            if (series) $("#summary").textContent = prefix + op.id;
        };
        progress({ progress: 0 });
        try {
            const data = await execute({ ...source, ...info }, progress);
            if (token !== generation) return;
            const mime = op.id === "base64_to_vec" ? "image/" + value : op.mime;
            const results = await Promise.all(data.results.map(async result => {
                if (!result) return {};
                if (op.id === "run") return { text: new TextDecoder().decode(result.pixels) };
                if (!mime) return result;
                const file = new Blob([result.pixels], { type: mime });
                return { ...await decode(file), file };
            }));
            if (token !== generation) return;
            const { status, samples, calls, checks, failure, oil, reuse, memory } = data;
            const record = { ...info, status, samples, calls, checks, failure, oil, reuse, memory,
                size: results[1].pixels ? dimensions(results[1]) : "Text" };
            latest = { results, record };
            history.unshift(record);
            draw();
            renderTimes();
        } catch (error) {
            if (token !== generation) return;
            if (!series) return fail(error);
            worker?.terminate();
            worker = undefined;
            history.unshift({ ...info, status: "error", error: error.message, size: "—", samples: [[], []], checks: [], calls: 0 });
        }
        renderHistory();
    }
    setBusy(false);
    if (series) {
        lastSeries = history.slice(0, history.length - startCount);
        summarize();
    }
}

function summarize() {
    if (!lastSeries) return;
    const count = status => lastSeries.filter(r => r.status === status).length;
    const metric = $("#metric");
    const scores = aggregate(lastSeries, metric.value);
    const separate = count("reference") + count("trap") + count("random");
    const parity = lastSeries[0].name + " · " + lastSeries.length + t(" funciones · ", " functions · ") +
        count("exact") + t(" exactas · ", " exact · ") + count("ties") + t(" con empates válidos · ", " with valid ties · ") +
        separate + t(" verificadas por separado · ", " checked separately · ") + count("mismatch") +
        t(" diferencias · ", " mismatches · ") + count("error") + t(" errores", " errors");
    const speed = metric.selectedOptions[0].textContent + " · " + scores.n + t(" comparables · ", " eligible · ") +
        "NetWasm " + scores.net + " · Rust " + scores.rust + " · " + scores.close + t(" cercanas · ", " close · ") +
        scores.resolution + t(" bajo resolución · ", " below resolution · ") +
        (scores.scope + scores.parity + scores.missing) + t(" excluidas", " excluded") +
        (scores.n ? t(" · Mediana Rust/C# ", " · Median Rust/C# ") + format(scores.ratio) + "×" : "");
    $("#summary").dataset.scores = JSON.stringify(scores);
    $("#summary").replaceChildren(element("div", parity), element("div", speed));
}

function paint(canvas, { pixels, width, height }) {
    canvas.width = width;
    canvas.height = height;
    canvas.getContext("2d").putImageData(new ImageData(new Uint8ClampedArray(pixels.buffer, pixels.byteOffset, pixels.length), width, height), 0, 0);
}

function comparable() {
    return latest?.results.every(r => r.pixels);
}

function draw() {
    $("#note").hidden = $("#panels").hidden = $("#performance").hidden = $("#parity").hidden = false;
    const { status } = latest.record;
    const parity = describe(status, catalog.find(o => o.id === latest.record.id)), note = noteFor(latest.record);
    $("#parity").textContent = parity;
    $("#parity").className = status === "exact" ? "equal" : status === "mismatch" ? "different" : "partial";
    $("#note").textContent = note;
    $("#note").hidden = !note;
    latest.results.forEach((result, i) => {
        const msg = all(".message")[i];
        msg.hidden = !!result.pixels;
        msg.textContent = result.text ?? "";
        if (!result.pixels && !i && latest.record.id !== "run") msg.textContent = latest.record.id === "selective_greyscale"
            ? t("Rust no devuelve píxeles", "Rust returns no pixels") : t("Rust no pudo ejecutar esta función", "Rust could not run this function");
        panels[i].hidden = !result.pixels;
        if (result.pixels) paint(panels[i], result);
        all(".dimensions")[i].textContent = !result.pixels ? "" : dimensions(result) +
            (result.file ? " · " + Math.ceil(result.file.size / 1024) + " KB" : " px");
    });
    view(comparable() ? mode : "side");
}

function slide() {
    const canvas = $("#composite");
    const ctx = canvas.getContext("2d");
    const fraction = $("#divider").valueAsNumber / 100;
    const x = Math.round(canvas.width * fraction);
    $("#handle").style.left = fraction * 100 + "%";
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    if (x > 0) ctx.drawImage(panels[0], 0, 0, x, canvas.height, 0, 0, x, canvas.height);
    const w = canvas.width - x;
    if (w > 0) ctx.drawImage(panels[1], x, 0, w, canvas.height, x, 0, w, canvas.height);
}

function difference() {
    const [a, b] = latest.results;
    const pixels = new Uint8Array(a.pixels.length);
    let count = 0, max = 0;
    for (let i = 0; i < pixels.length; i += 4) {
        let d = 0;
        for (let j = i; j < i + 4; j++) d = Math.max(d, Math.abs(a.pixels[j] - b.pixels[j]));
        if (d) count++;
        max = Math.max(max, d);
        pixels[i] = pixels[i + 2] = Math.min(255, d * 8);
        pixels[i + 3] = 255;
    }
    paint($("#composite"), { ...a, pixels });
    $("#diff-summary").textContent = count.toLocaleString(language) + t(" de ", " of ") +
        (a.width * a.height).toLocaleString(language) + t(" píxeles distintos · Δ máx. ", " different pixels · Max Δ ") + max + "/255";
}

function view(next) {
    mode = next;
    $("#panels").dataset.mode = mode;
    for (const button of all("#modes button")) button.setAttribute("aria-pressed", String(mode === button.dataset.mode));
    $("#overlay").hidden = mode === "side";
    if (mode === "side") return;
    const { width, height } = latest.results[0];
    $("#composite").width = width;
    $("#composite").height = height;
    $("#overlay").style.width = "min(100%, " + 58 * width / height + "vh)";
    $("#handle").hidden = $("#divider").hidden = mode !== "split";
    $("#diff-summary").hidden = mode !== "diff";
    if (mode === "split") slide();
    else difference();
}

$("#divider").oninput = slide;
for (const button of all("#modes button")) {
    button.disabled = true;
    button.onclick = () => view(button.dataset.mode);
}
all(".download").forEach((button, i) => button.onclick = () => {
    const file = latest.results[i].file;
    const save = blob => download(blob, (i ? "netwasm-" : "rust-") + latest.record.id + "." + blob.type.slice(6));
    if (file) save(file);
    else panels[i].toBlob(save);
});

function decision(outcome) {
    return {
        rust: t("Rust más rápido", "Rust faster"), net: t("NetWasm más rápido", "NetWasm faster"),
        close: t("Dentro del margen", "Within margin"), scope: t("Fuera del recuento", "Outside ranking"),
        parity: t("Sin paridad directa", "No direct parity"), missing: t("Sin medición", "Missing timing"),
        resolution: t("Bajo el umbral de tiempo", "Below timing threshold")
    }[outcome];
}

function renderTimes() {
    const { runs, id, calls } = latest.record;
    $("#test-name").textContent = id + " · " + labelFor(latest.record);
    const { times, outcome } = verdict(latest.record, $("#metric").value);
    const rounds = runs === 1 ? t("1 ronda", "1 round") : runs + t(" rondas", " rounds");
    const block = calls === 1 ? t("1 llamada", "1 call") : calls + t(" llamadas", " calls");
    $("#decision").textContent = decision(outcome) + " · " + rounds + " × " + block +
        t(" por motor · Medianas por llamada", " per engine · Per-call medians");
    const longest = Math.max(...times.map(t => t?.median ?? 0));
    all(".stats").forEach((panel, i) => {
        const line = element("div", "", "row");
        line.append(element("b", i ? "NetWasm" : "Rust"));
        if (!times[i]) {
            line.append(element("strong", "—"));
            panel.replaceChildren(line, element("small", t("Sin medición comparable", "No comparable timing")));
            return;
        }
        const { min, max, median } = times[i];
        line.append(element("strong", time(median)), element("span", "ms"));
        if (outcome === (i ? "net" : "rust"))
            line.append(element("span", format(longest / median) + t("× más rápido", "× faster"), "winner"));
        const track = element("div", "", "track");
        const fill = element("div", "");
        fill.style.width = (longest ? median / longest * 100 : 0) + "%";
        track.append(fill);
        panel.replaceChildren(line, track, element("small", t("Mediana · Mín. ", "Median · Min. ") + time(min) + t(" ms · Máx. ", " ms · Max. ") + time(max) + " ms"));
        const memory = latest.record.memory?.[i];
        const bytes = latest.record.samples[i].at(-1)?.bytes;
        if (memory?.before && bytes) {
            const mib = value => format(value / 1048576);
            const label = element("small", t("Memoria lineal WASM ", "Wasm linear memory ") +
                mib(bytes) + " MiB (+" + mib(bytes - memory.before) + " MiB)", "linear-memory");
            label.title = t("Capacidad antes del calentamiento → final. No mide memoria viva.",
                "Capacity before warm-up → final. Does not measure live memory.") +
                " " + mib(memory.before) + " → " + mib(bytes) + " MiB";
            panel.append(label);
        }
    });
}

function renderHistory() {
    $("#history").hidden = false;
    updateBatch();
    $("#count").textContent = history.length;
    $("tbody").replaceChildren(...history.map(record => {
        const row = element("tr", "");
        row.dataset.status = record.status;
        row.title = noteFor(record);
        const score = verdict(record, $("#metric").value);
        const times = score.times.map(t => t ? time(t.median) + " ms" : "—");
        const op = catalog.find(o => o.id === record.id);
        for (const cell of [record.name, record.id, labelFor(record), record.size === "Text" ? t("Texto", "Text") : record.size,
            ...times, describe(record.status, op), decision(score.outcome)]) row.append(element("td", cell));
        for (const [i, series] of record.samples.entries()) {
            const bytes = series.at(-1)?.bytes;
            if (bytes) row.cells[4 + i].append(element("small", format(bytes / 1048576) + " MiB WASM"));
        }
        return row;
    }));
}
$("#clear").onclick = () => { cancelled = false; lastSeries = null; delete $("#summary").dataset.scores; history.length = 0; $("#summary").textContent = ""; renderHistory(); };
$("#csv").onclick = () => {
    const rows = [["Series", "Image", "Input", "Function", "Operation", "Output", "Engine", "Round", "First engine",
        "Calls", "Operation block (ns)", "Total block (ns)", "Operation (ms/call)", "Total (ms/call)", "Status",
        "Round checks", "Operation verdict", "Total verdict", "First failure", "Error",
        "Wasm before warmup (bytes)", "Wasm after warmup (bytes)", "Wasm after block (bytes)", "Context", "Photon build"]];
    for (const r of history) r.samples.forEach((series, i) => {
        (series.length ? series : Array(r.runs).fill(null)).forEach((s, j) => {
            const perCall = ns => ns == null ? "" : (ns / (1e6 * r.calls)).toFixed(9);
            rows.push([r.series, r.name, r.input, r.id, labelFor(r, "en"), r.size, i ? "NetWasm" : "Rust", j + 1,
                r.status === "trap" ? "net only" : j % 2 ? "net" : "rust", r.calls, s?.kernel ?? "", s?.total ?? "",
                perCall(s?.kernel), perCall(s?.total), r.status, JSON.stringify(r.checks[j] ?? {}),
                verdict(r, "kernel").outcome, verdict(r, "total").outcome,
                r.failure ? r.failure.round + "/" + r.failure.call : "", r.error ?? "",
                r.memory?.[i]?.before ?? "", r.memory?.[i]?.warm ?? "", s?.bytes ?? "",
                browserOps.has(r.id) ? "page" : "worker", photonBuild.name]);
        });
    });
    const escape = value => '"' + String(value).replace(/^[\s=+@-]/, "'$&").replaceAll('"', '""') + '"';
    download(new Blob(["\uFEFF", rows.map(r => r.map(escape).join(",")).join("\r\n")], { type: "text/csv" }), "DnetImageLab.csv");
};

$("#language").onchange = () => {
    const id = selected().id, index = $("#value").selectedIndex, filter = $("#sampling").value;
    localize($("#language").value);
    labLinks();
    const url = new URL(location.href);
    url.searchParams.set("lang", language);
    window.history.replaceState(null, "", url);
    methodology($("#method-content"));
    populate();
    $("#op").value = id;
    parameters();
    $("#value").selectedIndex = index;
    $("#sampling").value = filter;
    if (latest) { draw(); renderTimes(); }
    if (history.length) renderHistory();
    if (cancelled) $("#summary").textContent = t("Serie cancelada", "Suite cancelled");
    summarize();
    setBusy(false);
};

load();
