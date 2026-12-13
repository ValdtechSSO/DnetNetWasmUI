import { t, language, localize } from "./locale.mjs";

const $ = id => document.getElementById(id);
const catalog = [
    ["pq-reinhard", "PQ · Reinhard"], ["pq-aces", "PQ · ACES fit"], ["pq-hable", "PQ · Hable"],
    ["hlg-adjust", "HLG · −0,5 EV y balance", "HLG · −0.5 EV and balance"],
    ["p3", "ICC · P3 a sRGB perceptual", "ICC · perceptual P3 to sRGB"],
    ["gray", "ICC · gris lineal", "ICC · linear gray"],
    ["black", "ICC · gris con punto negro al 4 %", "ICC · gray with 4% black point"],
    ["cmyk", "ICC · CMYK sintético 4D", "ICC · synthetic 4D CMYK"],
    ["draw", "Dibujo · degradado y curva", "Drawing · gradient and curve"],
    ["type", "Tipografía · Roboto", "Typography · Roboto"],
    ["photo", "Exposición, temperatura y niveles", "Exposure, temperature and levels"],
    ["curves", "Curva de contraste", "Contrast curve"],
    ["blur", "Desenfoque gaussiano", "Gaussian blur"], ["invert", "Invertir RGB", "Invert RGB"],
    ["resize", "Lanczos3 · 50 %", "Lanczos3 · 50%"], ["png", "PNG · ida y vuelta", "PNG · round trip"],
    ["equalize", "Ecualizar histograma", "Histogram equalization"],
    ["clahe", "CLAHE · contraste local", "CLAHE · local contrast"],
    ["bilateral", "Filtro bilateral", "Bilateral filter"],
    ["deconvolve", "Deconvolución · Richardson–Lucy", "Deconvolution · Richardson–Lucy"],
    ["inpaint", "Rellenar la zona central", "Inpaint centre"],
    ["deskew", "Enderezar automáticamente", "Auto deskew"],
    ["lines", "Detectar líneas", "Line detection"],
    ["corners", "Detectar esquinas", "Corner detection"],
    ["erode", "Erosión", "Erosion"], ["dilate", "Dilatación", "Dilation"],
    ["open", "Apertura morfológica", "Morphological opening"],
    ["close", "Cierre morfológico", "Morphological closing"],
    ["compare", "SSIM y PSNR · redondeo a 8 bits", "SSIM and PSNR · rounding to 8 bits"]
];
const advanced = () => $("group").value === "advanced";
const operations = () => catalog.map((_, i) => i).filter(i => (i >= 16) === advanced());
const label = i => t(catalog[i][1], catalog[i][2] ?? catalog[i][1]);
const time = ms => ms === 0 ? t("Bajo resolución", "Below resolution") :
    ms.toLocaleString(language, { maximumFractionDigits: 3 }) + " ms";
const workerUrl = new URL("./precision-worker.mjs", import.meta.url).href;
const trusted = window.trustedTypes?.createPolicy("dnet-image-lab-worker", { createScriptURL: () => workerUrl });
let worker, input, active = true;
const results = [];

function translate() {
    const index = Math.max(0, $("op").selectedIndex);
    $("group").setAttribute("aria-label", t("Grupo de pruebas", "Test group"));
    $("group").options[1].textContent = t("Avanzado", "Advanced");
    $("op").replaceChildren(...operations().map(i => new Option(label(i), String(i))));
    $("op").selectedIndex = index;
    $("back").href = "./?lang=" + language;
    $("action").textContent = t("Función", "Function");
    $("repeats").textContent = t("Repeticiones", "Rounds");
    $("open").textContent = t("Abrir PNG o TIFF", "Open PNG or TIFF");
    $("reset").textContent = t("Muestra", "Sample");
    $("run").textContent = t("Medir", "Measure");
    $("decision").textContent = t(
        "Explora los canales de 16 bits en Dnet.Image. Estas pruebas son independientes de las 148 funciones de Photon 0.3.3.",
        "Explore 16-bit channels in Dnet.Image. These tests are separate from the 148 Photon 0.3.3 functions.");
    $("note").textContent = t(
        "Elige una imagen fija de hasta 2.097.152 píxeles y 16 MiB. La vista previa se redondea a 8 bits. El PNG conserva los 16 bits.",
        "Choose a still image up to 2,097,152 pixels and 16 MiB. Previews round to 8 bits. The PNG keeps all 16 bits.");
    $("measurement").textContent = t("Mediana", "Median");
    $("suite").textContent = t("Última prueba", "Last test");
    $("operation").textContent = t("Función", "Function");
    $("time").textContent = t("Mediana", "Median");
    $("bits").textContent = t("Muestras RGB con precisión adicional", "RGB samples beyond 8 bits");
    const count = operations().length;
    $("batch").textContent = t("Medir las " + count, "Measure all " + count);
    $("method").textContent = t("Metodología e interpretación del color", "Methodology and colour interpretation");
    $("methodology").textContent = t(
        "La muestra combina rampas RGB, gris y alfa de 384 × 216. Los archivos se procesan en tu navegador. Se usan sus valores de canal sin metadatos. Cada prueba interpreta esos valores según su nombre. HDR usa BT.2020 a 203 nits de blanco y 1.000 nits de pico HLG. CMYK simula tintas ideales. El gris con compensación usa un perfil sintético. Se realizan dos calentamientos y se mide cada llamada a NetWasm en un worker, incluidas las asignaciones de la operación. Se excluyen el arranque, la lectura del archivo, la preparación de perfiles, la transferencia de píxeles y la vista previa. Se agrupan hasta 64 llamadas rápidas por ronda y se divide el tiempo por el número de llamadas. La mediana depende de la resolución del reloj. El recuento incluye los canales RGB cuyo valor no es múltiplo de 257. FNV-1a resume los bytes RGBA16 en orden little-endian para comprobar la reproducibilidad.",
        "The sample combines RGB, gray and alpha ramps at 384 × 216. Files stay in your browser. The tests use raw channel values without metadata and interpret them as named. HDR uses BT.2020, 203 nit white and a 1,000 nit HLG peak. CMYK simulates ideal inks. Black compensation uses a synthetic gray profile. Two warm-ups precede timed NetWasm calls in a worker, including operation allocations. Startup, file loading, profile setup, pixel transfer and preview are excluded. Up to 64 fast calls share each timed block. Block duration is divided by call count. Timer resolution limits the median. Counts cover RGB samples that are not multiples of 257. FNV-1a summarizes little-endian RGBA16 bytes for reproducibility.");
    if (advanced()) $("methodology").textContent = t(
        "La muestra de 384 × 216 simula un documento inclinado con una mancha en el centro. Cada operación parte del original y copia los píxeles. El relleno usa una máscara central de 1/12 del ancho y del alto. La detección marca hasta 12 líneas o 64 esquinas. SSIM y PSNR comparan el RGB original con su redondeo a 8 bits y vuelta a 16. Cada una de las dos llamadas de calentamiento y las rondas medidas incluye el cálculo y las marcas. La lectura, la transferencia al navegador y la vista previa quedan fuera. El resumen FNV-1a cubre los bytes RGBA16 en orden little-endian.",
        "The 384 × 216 sample simulates a tilted scan with a central blemish. Each operation copies the original pixels. Inpainting masks the central 1/12 of the width and height. Detection marks up to 12 lines or 64 corners. SSIM and PSNR compare the original RGB with an 8-bit round trip. Two warm-ups and the timed rounds include processing and overlays. File loading, transfer to the browser and preview are excluded. FNV-1a covers the little-endian RGBA16 bytes.");
    else $("methodology").textContent += t(
        " Las conversiones ICC de gris y CMYK reutilizan el búfer de salida después del calentamiento.",
        " Gray and CMYK ICC conversions reuse the output buffer after warm-up.");
    render();
}

function render() {
    $("before").textContent = input?.name || (advanced() ? t("Documento inclinado", "Tilted scan") : t("Rampa original", "Source ramp"));
    const last = results.at(-1);
    $("after").textContent = last ? label(last.id) : t("Resultado", "Result");
    const analysis = last?.analysis;
    $("analysis").hidden = !analysis;
    if (analysis) {
        const format = (n, digits) => n.toLocaleString(language, { maximumFractionDigits: digits });
        $("analysis").textContent = "skewDegrees" in analysis ? t("Inclinación detectada ", "Detected skew ") + format(analysis.skewDegrees, 1) + "°"
            : "lines" in analysis ? t("Líneas marcadas ", "Marked lines ") + analysis.lines
            : "corners" in analysis ? t("Esquinas marcadas ", "Marked corners ") + analysis.corners
            : "SSIM " + format(analysis.ssim, 8) + " · PSNR " + (analysis.psnrDb === "Infinity" ? "∞" : format(analysis.psnrDb, 2)) + " dB";
    }
    $("median").textContent = last ? time(last.median) : "—";
    $("low").textContent = last ? last.low.toLocaleString(language) + " / " +
        (last.width * last.height * 3).toLocaleString(language) + t(" canales con precisión adicional", " channels beyond 8 bits") : "";
    $("summary").textContent = last ? last.calls +
        (last.calls === 1 ? t(" llamada por ronda · ", " call per round · ") : t(" llamadas por ronda · ", " calls per round · ")) +
        last.ms.map(time).join(" · ") : "";
    document.querySelector("tbody").replaceChildren(...results.map(row => {
        const tr = document.createElement("tr");
        for (const value of [label(row.id), time(row.median), row.low.toLocaleString(language), row.digest]) {
            const td = document.createElement("td");
            td.textContent = value;
            tr.append(td);
        }
        return tr;
    }));
}

function busy(value) {
    active = value;
    document.querySelector("main").setAttribute("aria-busy", String(value));
    for (const el of document.querySelectorAll("main button, main select, #language")) el.disabled = value;
    $("save").disabled = $("png").disabled = value || !results.length;
    $("status").textContent = value ? t("Procesando…", "Processing…") : "";
}

function preview(id, { width, height, bytes }) {
    const canvas = $(id);
    canvas.width = width;
    canvas.height = height;
    const words = new Uint16Array(bytes.buffer, bytes.byteOffset, bytes.length / 2);
    const pixels = new Uint8ClampedArray(words.length);
    for (let i = 0; i < pixels.length; i++) pixels[i] = Math.floor((words[i] + 128) / 257);
    canvas.getContext("2d").putImageData(new ImageData(pixels, width, height), 0, 0);
    $(id + "-size").textContent = width + " × " + height;
}

function download(data, type, extension) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([data], { type }));
    link.download = "DnetImageLab-rgba16." + extension;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 5000);
}

function fail(message) {
    worker?.terminate();
    worker = undefined;
    input = undefined;
    results.length = 0;
    for (const id of ["input", "output"]) {
        $(id).getContext("2d").clearRect(0, 0, $(id).width, $(id).height);
        $(id + "-size").textContent = "";
    }
    $("error").textContent = t("No se pudo procesar la imagen. Prueba la muestra o una imagen fija PNG/TIFF.",
        "Processing failed. Try the sample or a still PNG/TIFF image.");
    $("error").hidden = false;
    console.warn(message);
    render();
    busy(false);
}

async function start(all = false, file = undefined) {
    busy(true);
    results.length = 0;
    render();
    $("error").hidden = true;
    try {
        if (!worker) {
            worker = new Worker(trusted?.createScriptURL("") ?? workerUrl, { type: "module" });
            worker.onerror = event => fail(event.message);
            worker.onmessage = ({ data }) => {
                if (data.error) return fail(data.error);
                if (data.png) download(data.png, "image/png", "png");
                if (data.done || data.png) return busy(false);
                if (data.input) {
                    preview("input", data.input);
                    input = { name: input?.name, width: data.input.width, height: data.input.height };
                    return;
                }
                const { id, result, ms, calls, low, digest, analysis } = data;
                preview("output", result);
                results.push({ id, operation: catalog[id][0], ms, calls, low, digest, analysis, width: result.width,
                    height: result.height, median: [...ms].sort((a, b) => a - b)[Math.floor(ms.length / 2)] });
                $("op").value = id;
                render();
            };
        }
        if (file?.size > 16777216) throw Error("File too large");
        const bytes = file ? new Uint8Array(await file.arrayBuffer()) : file === null || !input ? new Uint8Array() : undefined;
        if (bytes) input = { name: file?.name };
        worker.postMessage({ operations: all ? operations() : [Number($("op").value)], scan: advanced() && !file,
            rounds: Number($("runs").value), file: bytes }, bytes ? [bytes.buffer] : []);
    } catch (error) { fail(error); }
}

function updateUrl() {
    history.replaceState(null, "", "?lang=" + language + (advanced() ? "&group=advanced" : ""));
}
$("group").onchange = () => {
    updateUrl();
    $("op").selectedIndex = 0;
    translate();
    if (advanced()) $("op").value = "21";
    start(false, input?.name ? undefined : null);
};
$("language").onchange = () => {
    localize($("language").value);
    updateUrl();
    translate();
};
$("theme").onclick = () => {
    const dark = document.documentElement.dataset.theme !== "dark";
    document.documentElement.dataset.theme = dark ? "dark" : "light";
    $("theme").setAttribute("aria-pressed", String(dark));
    $("theme").textContent = dark ? "☀" : "☾";
};
$("controls").onsubmit = event => { event.preventDefault(); if (!active) start(); };
$("batch").onclick = () => start(true);
$("open").onclick = () => $("file").click();
$("file").onchange = () => {
    if ($("file").files.length) start(false, $("file").files[0]);
    $("file").value = "";
};
$("reset").onclick = () => start(false, null);
$("png").onclick = () => { busy(true); worker.postMessage({ png: true }); };
$("save").onclick = () => download(JSON.stringify({ engine: "Dnet.Image / NetWasm", browser: navigator.userAgent,
    input, group: $("group").value, warmups: 2, format: "RGBA16LE", results }, null, 2), "application/json", "json");
const query = new URLSearchParams(location.search);
localize(query.get("lang"));
if (query.get("group") === "advanced") $("group").value = "advanced";
translate();
if (advanced()) $("op").value = "21";
start();
