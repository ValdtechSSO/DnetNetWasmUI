const $ = id => document.getElementById(id);
const root = document.documentElement;
const labels = {
    local: ["Procesamiento local", "Processed locally"],
    theme: ["Cambiar tema", "Change theme"],
    sample: ["Abrir ejemplo", "Load sample"],
    drop: ["Arrastra un PDF, DOCX o Markdown", "Drop a PDF, DOCX or Markdown file"],
    release: ["Suelta el documento aquí", "Drop your document here"],
    open: ["Abrir archivo", "Open file"],
    preview: ["Vista previa", "Preview"],
    less: ["Reducir", "Zoom out"],
    more: ["Ampliar", "Zoom in"],
    reset: ["Restablecer zoom", "Reset zoom"],
    views: ["Resultado de la conversión", "Conversion output"],
    blocks: ["Bloques", "Blocks"],
    chunks: ["Fragmentos", "Chunks"],
    copy: ["Copiar", "Copy"],
    download: ["Descargar", "Download"],
    words: ["Palabras máx.", "Max words"],
    overlap: ["Solapamiento", "Overlap"],
    apply: ["Aplicar", "Apply"],
    example: ["Documento de ejemplo", "Sample document"],
    ready: ["Conversión completada", "Conversion complete"],
    busy: ["Procesando…", "Processing…"],
    copied: ["Copiado al portapapeles", "Copied to clipboard"],
    clipboard: ["No se pudo copiar. Usa la descarga.", "Copy failed. Use download instead."],
    limit: ["Demasiados fragmentos. Aumenta el tamaño o reduce el solapamiento.", "Too many chunks. Increase size or decrease overlap."],
    range: ["El solapamiento debe ser menor que el máximo de palabras.", "Overlap must be smaller than the word limit."],
    empty: ["No hay texto que mostrar.", "No text to display."],
    scan: ["No hay texto extraíble en este PDF. El lector no incluye OCR.", "No extractable text in this PDF. OCR is unavailable."],
    unsupported: ["Formato o característica incompatible. Prueba con un PDF digital, DOCX o Markdown.", "Unsupported format or feature. Try a digital PDF, DOCX or Markdown."],
    invalid: ["No se pudo leer el documento. Comprueba el formato del archivo.", "Could not read the document. Check the file format."],
    failed: ["Error de conversión", "Conversion failed"],
    startup: ["No se pudo iniciar NetWasm. Vuelve a cargar la página.", "NetWasm could not start. Reload the page."],
    large: ["El tamaño máximo es de 32 MiB.", "The file size limit is 32 MiB."],
    limited: ["Vista parcial. El Markdown completo está disponible para descargar.", "Partial view. Download Markdown for the full text."],
    p: ["Párrafo", "Paragraph"], li: ["Elemento de lista", "List item"], pre: ["Código", "Code"],
    heading: ["Título", "Heading"], page: ["Página", "Page"], chunk: ["Fragmento", "Chunk"]
};
const workerUrl = new URL("worker.mjs", import.meta.url).href;
const policy = globalThis.trustedTypes?.createPolicy("docling-lab-worker", { createScriptURL: () => workerUrl });
let worker, file, sample, result, error, busy, zoom = 100, view = "markdown";
let language = new URL(location.href).searchParams.get("lang") === "en" ? "en" : "es";
const t = key => labels[key][language === "en" ? 1 : 0];
const element = (tag, text, className = "") => {
    const node = document.createElement(tag);
    node.textContent = text;
    node.className = className;
    return node;
};

function translate() {
    root.lang = $("lang").value = language;
    document.querySelectorAll("[data-i]").forEach(node => node.textContent = t(node.dataset.i));
    document.querySelectorAll("[data-label]").forEach(node => {
        node.title = t(node.dataset.label);
        node.setAttribute("aria-label", node.title);
    });
    if (result) renderPaper();
    renderOutput();
    status();
}

function status() {
    $("workspace").setAttribute("aria-busy", String(busy));
    $("state").textContent = t(busy ? "busy" : result ? "ready" : "failed");
    $("error").hidden = !error;
    $("error").textContent = error ? t(error) : "";
    $("stats").textContent = result ? result.blocks.count + " " + t("blocks").toLowerCase() +
        "  ·  " + (result.chunks?.count ?? 0) + " " + t("chunks").toLowerCase() : "";
    $("time").hidden = !result;
    if (result) $("time").lastElementChild.textContent = result.elapsed.toLocaleString(language, { maximumFractionDigits: 2 }) + " ms";
    $("name").textContent = file?.name ?? "teide.md";
    $("details").textContent = [sample ? t("example") : file?.name.split(".").pop().toUpperCase(),
        file && (file.size < 1024 ? file.size + " B" : (file.size / 1024).toFixed(1) + " KiB")].filter(Boolean).join(" · ");
    $("sample").hidden = sample && !error;
    $("copy").disabled = $("download").disabled = busy || !result ||
        (view !== "markdown" && (!result[view] || result[view].limited));
    $("settings").querySelector("button").disabled = busy || !result;
}

function renderPaper() {
    const paper = $("paper");
    paper.replaceChildren();
    let list;
    for (const { kind, text, page } of result.blocks.rows) {
        if (page) paper.append(element("p", t("page") + " " + page, "folio"));
        if (kind === "li") {
            if (!list) {
                list = document.createElement(/^\s*\d/.test(text) ? "ol" : "ul");
                paper.append(list);
            }
            list.append(element("li", text.replace(/^\s*(?:\d+[.)]|[*+-])\s+/, "")));
            continue;
        }
        list = null;
        // Never load URLs from a user's document or inject its HTML.
        if (sample && text === "![El Teide al anochecer](teide.svg)") {
            const img = new Image();
            img.alt = "El Teide al anochecer";
            img.src = "teide.svg";
            paper.append(img);
        } else if (kind === "p" && /^\*[^*\n]+\*$/.test(text)) {
            paper.append(element("p", text.slice(1, -1), "subtitle"));
        } else paper.append(element(kind, text));
    }
    if (result.blocks.limited) paper.append(element("p", t("limited")));
}

function renderOutput() {
    const target = $("result");
    target.replaceChildren();
    target.scrollTop = 0;
    for (const button of document.querySelectorAll("[data-view]"))
        button.setAttribute("aria-pressed", String(button.dataset.view === view));
    $("settings").hidden = view !== "chunks";
    if (!result) return;
    if (view === "markdown") {
        const lines = result.markdown.slice(0, 120000).split("\n", 3001);
        lines.slice(0, 3000).forEach((line, i) => {
            const style = /^#{1,6}\s/.test(line) ? "heading" : line.startsWith("![") ? "link" : line.startsWith("*") ? "em" : "";
            const row = element("div", "", "line " + style);
            row.dataset.line = i + 1;
            row.append(element("span", line));
            target.append(row);
        });
        if (lines.length > 3000 || result.markdown.length > 120000) target.append(element("p", t("limited")));
        return;
    }
    const data = result[view];
    if (!data?.count) return target.append(element("p", t("empty")));
    data.rows.forEach(({ text, kind, page, section }, index) => {
        const item = element("div", "", "item");
        const label = kind ? (kind.startsWith("h") ? t("heading") + " " + kind[1] : t(kind)) : t("chunk");
        const title = [String(index + 1).padStart(2, "0"), label, section, page && t("page") + " " + page];
        item.append(element("div", title.filter(Boolean).join("  ·  "), "item-head"), element("pre", text));
        target.append(item);
    });
    if (data.limited) target.append(element("p", t("limited")));
}

function fail(key) {
    busy = false;
    error = key;
    status();
}

async function load(input) {
    worker?.terminate();
    result = file = error = null;
    sample = !input;
    busy = true;
    view = "markdown";
    $("paper").replaceChildren();
    $("paper").parentElement.scrollTop = 0;
    renderOutput();
    status();
    try {
        worker = new Worker(policy?.createScriptURL(workerUrl) ?? workerUrl, { type: "module" });
    } catch { return fail("startup"); }
    const current = worker;
    current.onerror = () => { if (worker === current) fail("startup"); };
    current.onmessage = ({ data }) => {
        if (current !== worker) return;
        busy = false;
        error = data.error;
        if (data.blocks) {
            result = data;
            renderPaper();
        } else if (data.chunks) result.chunks = data.chunks;
        else if (result) result.chunks = null;
        renderOutput();
        status();
    };
    if (!input) {
        try {
            const response = await fetch("teide.md");
            if (!response.ok) throw Error();
            input = new File([await response.blob()], "teide.md");
        } catch {
            if (worker === current) fail("startup");
            return;
        }
    }
    if (worker !== current) return;
    file = input;
    if (!/\.(pdf|docx|md|markdown)$/i.test(file.name)) return fail("unsupported");
    if (file.size > 32 * 1024 * 1024) return fail("large");
    $("settings").reset();
    status();
    current.postMessage({ file, words: $("words").valueAsNumber, overlap: $("overlap").valueAsNumber });
}

$("settings").onsubmit = event => {
    event.preventDefault();
    const words = $("words").valueAsNumber, overlap = $("overlap").valueAsNumber;
    if (overlap >= words) return fail("range");
    busy = true;
    error = null;
    status();
    worker.postMessage({ words, overlap });
};
$("pick").onclick = () => $("file").click();
$("file").onchange = event => {
    const input = event.target.files[0];
    if (input) load(input);
    event.target.value = "";
};
$("sample").onclick = () => load(null);
window.ondragover = event => {
    event.preventDefault();
    if (event.dataTransfer.types.includes("Files")) $("dropzone").hidden = false;
};
window.ondragleave = event => { if (!event.relatedTarget) $("dropzone").hidden = true; };
window.ondrop = event => {
    event.preventDefault();
    $("dropzone").hidden = true;
    if (event.dataTransfer.files[0]) load(event.dataTransfer.files[0]);
};

for (const button of document.querySelectorAll("[data-view]")) {
    button.onclick = () => {
        view = button.dataset.view;
        renderOutput();
        status();
    };
}
function scale(value) {
    zoom = value;
    $("scale").textContent = value + "%";
    $("paper").style.fontSize = (value * 1.06) + "%";
    $("less").disabled = value <= 70;
    $("more").disabled = value >= 180;
}
$("less").onclick = () => scale(zoom - 10);
$("more").onclick = () => scale(zoom + 10);
$("scale").onclick = () => scale(100);
$("theme").onclick = () => {
    const dark = root.dataset.theme === "dark";
    root.dataset.theme = dark ? "light" : "dark";
    $("theme").firstElementChild.firstElementChild.setAttribute("href", dark ? "#moon" : "#sun");
};
$("lang").onchange = () => {
    language = $("lang").value;
    const url = new URL(location.href);
    url.searchParams.set("lang", language);
    history.replaceState(null, "", url);
    translate();
};

function output() {
    return view === "markdown" ? result.markdown : JSON.stringify(result[view].rows, null, 2);
}
$("copy").onclick = async () => {
    try {
        await navigator.clipboard.writeText(output());
        $("state").textContent = t("copied");
    } catch { fail("clipboard"); }
};
$("download").onclick = () => {
    const link = document.createElement("a");
    const md = view === "markdown";
    link.download = file.name.replace(/\.[^.]+$/, "") + (md ? ".md" : "." + view + ".json");
    link.href = URL.createObjectURL(new Blob([output()], { type: md ? "text/markdown" : "application/json" }));
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 30000);
};
translate();
load(null);
