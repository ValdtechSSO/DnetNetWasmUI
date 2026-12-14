import { attachDocs } from "./docs.mjs";
import { language, localize, t } from "./locale.mjs";

const $ = id => document.getElementById(id);
const value = id => Number($(id).value);
const demos = {
    vector: {
        title: ["Paisaje vectorial", "Vector landscape"], package: "Vector",
        note: ["Explora los degradados y trazados del paisaje. Descarga el SVG editable o su versión en píxeles.",
            "Explore gradients and paths. Download the editable SVG or its raster preview."],
        args: () => [Number($("vector").elements.palette.value), value("altitude"), $("forest").checked, $("reflections").checked]
    },
    animation: {
        title: ["Vuelo en globo", "Balloon flight"], package: "Animation",
        note: ["Tres pistas de SceneTimeline animan los globos sobre un fondo fijo. Mueve el control para guardar un fotograma en PNG.",
            "Three SceneTimeline tracks animate the balloons over a fixed background. Scrub to a frame to save it as a PNG."],
        args: () => [value("time")]
    },
    typography: {
        title: ["Cartel tipográfico", "Type poster"], package: "Typography",
        note: ["Prueba la composición de párrafos con Roboto o abre una fuente TrueType de hasta 8 MiB. Si es variable, aparecerán sus ejes.",
            "Try paragraph layout with Roboto or open a TrueType font up to 8 MiB. Variable fonts reveal their axes."],
        args: () => [$("copy").value, value("point"), value("spacing"), value("align")]
    },
    gpu: {
        title: ["Filtros de imagen", "Image filters"], package: "Gpu",
        note: ["Arrastra el divisor para comparar con el original. El PNG guarda toda la imagen filtrada. El tiempo incluye la lectura del resultado.",
            "Drag the divider to compare with the original. The PNG saves the entire filtered image. Timing includes readback."],
        args: () => [$("engine").value === "cpu", value("contrast"), value("saturation"), value("sepia")]
    }
};
const labels = [...document.querySelectorAll("[data-en]")].map(node => [node, node.textContent]);
const url = new URL("./graphics-worker.mjs", import.meta.url).href;
const trusted = window.trustedTypes?.createPolicy("dnet-image-lab-worker", { createScriptURL: () => url });
const worker = new Worker(trusted ? trusted.createScriptURL(url) : url, { type: "module" });
const reduced = matchMedia("(prefers-reduced-motion: reduce)");
let errorMessage, demo, active, pending, last, playing = false, previous, position, raf;
let font, fontId = 0, displayedFont = 0, hasPhoto = false;

function slider(input) {
    input.closest("label").querySelector(".value").textContent =
        Number(input.value).toLocaleString(language, { maximumFractionDigits: 3 }) + input.dataset.unit;
}
function status() {
    $("backend").textContent = last ? (last.gpu ? "WebGPU" : "CPU · NetWasm") : t("Cargando…", "Loading…");
    $("duration").textContent = last ? last.ms.toLocaleString(language, { maximumFractionDigits: 2 }) + " ms" : "";
    $("size").textContent = last ? $("result").width + " × " + $("result").height : "";
    $("fallback").hidden = !last?.fallback;
}
function translate() {
    for (const [node, es] of labels) node.textContent = t(es, node.dataset.en);
    document.title = "DnetImageLab · " + t("Gráficos", "Graphics");
    $("caption").textContent = t(...demos[demo].title);
    $("package").textContent = "Dnet.Image." + demos[demo].package;
    $("description").textContent = t(...demos[demo].note);
    $("back").href = "./?lang=" + language;
    $("precision").href = "precision.html?lang=" + language;
    $("divider").setAttribute("aria-label", t("Posición del divisor", "Divider position"));
    $("reset").title = t("Restablecer ajustes", "Reset settings");
    $("reset").setAttribute("aria-label", $("reset").title);
    for (const id of ["png", "svg"]) $(id).title = t("Descargar ", "Download ") + id.toUpperCase();
    if (!$("error").hidden) $("error").textContent = t(...errorMessage);
    $("duration").title = t("Última llamada en el worker, sin pintar el lienzo", "Last worker call, excluding canvas painting");
    document.querySelectorAll(".slider input").forEach(slider);
    playLabel();
    status();
    history.replaceState(null, "", "?lang=" + language + "&op=" + demo);
}
function showAxes(axes) {
    $("axes").replaceChildren(...axes.map(axis => {
        const label = document.createElement("label");
        label.className = "slider";
        const input = document.createElement("input");
        Object.assign(input, { type: "range", min: axis.min, max: axis.max, step: "any", value: axis.value });
        input.dataset.unit = "";
        const display = document.createElement("span");
        display.className = "value";
        display.ariaHidden = "true";
        label.append(axis.tag, display, input);
        slider(input);
        return label;
    }));
    $("axes").hidden = !axes.length;
    displayedFont = fontId;
}

// Only one call in flight. While it runs, replace obsolete slider positions with the latest one.
function request() {
    pending = { demo, args: demos[demo].args() };
    if (demo === "typography") Object.assign(pending, { font, fontId,
        values: [...$("axes").querySelectorAll("input")].map(input => Number(input.value)) });
    $("error").hidden = true;
    if (!playing || !last) {
        $("studio").ariaBusy = "true";
        $("svg").disabled = $("png").disabled = true;
    }
    if (!active) send();
}
async function send() {
    active = pending;
    pending = null;
    try {
        if (active.demo === "gpu" && !hasPhoto) {
            const image = new Image();
            image.src = "dolomitas.jpg";
            await image.decode();
            const canvas = $("original");
            canvas.width = 960;
            canvas.height = 540;
            const context = canvas.getContext("2d");
            context.drawImage(image, 0, 0, 960, 540);
            active.photo = new Uint8Array(context.getImageData(0, 0, 960, 540).data.buffer);
            hasPhoto = true;
        }
        worker.postMessage(active);
    } catch { failed(); }
}
function failed() {
    active = null;
    if (pending) return send();
    play(false);
    $("studio").ariaBusy = "false";
    $("backend").textContent = "—";
    if (demo === "typography" && font) {
        showError("No se pudo usar esta fuente. Prueba otra fuente o restablece los ajustes.",
            "Could not use this font. Try a different font or reset the settings.");
    } else showError("No se pudo dibujar la escena. Vuelve a cargar la página.", "Could not render the scene. Reload the page.");
}
function showError(es, en) {
    errorMessage = [es, en];
    $("error").textContent = t(es, en);
    $("error").hidden = false;
}
worker.onerror = failed;
worker.onmessage = ({ data }) => {
    if (pending) return send();
    if (data.failed) return failed();
    if (data.axes && fontId !== displayedFont) showAxes(data.axes);
    const canvas = $("result");
    const width = demo === "animation" ? 640 : 960, height = width * 9 / 16;
    if (canvas.width !== width) {
        canvas.width = width;
        canvas.height = height;
    }
    const pixels = data.pixels;
    canvas.getContext("2d").putImageData(new ImageData(
        new Uint8ClampedArray(pixels.buffer, pixels.byteOffset, pixels.byteLength), width, height), 0, 0);
    last = { ms: data.ms, svg: data.svg, gpu: data.gpu, fallback: demo === "gpu" && !active.args[0] && !data.gpu };
    $("split").hidden = demo !== "gpu";
    $("studio").ariaBusy = "false";
    $("png").disabled = $("svg").disabled = false;
    active = null;
    status();
    if (playing) raf = requestAnimationFrame(advance);
};
function advance(now) {
    if (!playing || active) return;
    if (previous && now - previous < 1000 / 30) {
        raf = requestAnimationFrame(advance);
        return;
    }
    // Keep fractional time between frames, independent of slider rounding.
    let time = position + (previous ? (now - previous) / 1000 : 0) * value("speed");
    previous = now;
    if (time >= 8) {
        if ($("loop").checked) time %= 8;
        else { time = 8; play(false); }
    }
    position = time;
    $("time").value = time;
    slider($("time"));
    request();
}
function playLabel() {
    $("play").textContent = playing ? t("Pausar", "Pause") : t("Reproducir", "Play");
}
function play(enabled) {
    cancelAnimationFrame(raf);
    previous = null;
    position = value("time");
    playing = enabled;
    playLabel();
    if (enabled && !active) raf = requestAnimationFrame(advance);
}
function divide() {
    $("handle").style.left = value("divider") + "%";
    $("original").style.clipPath = "inset(0 " + (100 - value("divider")) + "% 0 0)";
}
function select(id) {
    play(false);
    demo = id;
    last = null;
    for (const button of document.querySelectorAll("[data-demo]")) {
        const selected = button.dataset.demo === demo;
        button.setAttribute("aria-pressed", String(selected));
        $(button.dataset.demo).hidden = !selected;
    }
    $("split").hidden = true;
    $("svg").hidden = demo !== "vector";
    translate();
    request();
    if (demo === "animation" && !reduced.matches && !document.hidden) play(true);
}
function changeFont(file) {
    font = file;
    fontId++;
    $("face").textContent = file?.name ?? "Roboto";
    $("axes").replaceChildren();
    $("axes").hidden = true;
    request();
}
for (const button of document.querySelectorAll("[data-demo]")) button.onclick = () => select(button.dataset.demo);
for (const form of document.querySelectorAll("aside form")) {
    form.onsubmit = event => event.preventDefault();
    form.oninput = ({ target }) => {
        if (target.type === "file") return;
        if (target.type === "range") slider(target);
        if (target.id === "time") play(false);
        if (target.id !== "loop" && target.id !== "speed") request();
    };
}
$("reset").onclick = () => {
    play(false);
    $(demo).reset();
    if (demo === "gpu") { $("divider").value = 47; divide(); }
    $(demo).querySelectorAll(".slider input").forEach(slider);
    if (demo === "typography") changeFont(null);
    else request();
};
$("divider").oninput = divide;
$("play").onclick = () => {
    if (!playing && value("time") === 8) $("time").value = 0;
    play(!playing);
};
reduced.onchange = () => { if (reduced.matches) play(false); };
document.addEventListener("visibilitychange", () => { if (document.hidden) play(false); });
$("pick").onclick = () => $("font").click();
$("font").onchange = () => {
    const file = $("font").files[0];
    $("font").value = "";
    if (!file) return;
    if (file.size && file.size <= 8 * 1024 * 1024) changeFont(file);
    else showError("Usa un archivo TTF, WOFF o WOFF2 de hasta 8 MiB.", "Use a TTF, WOFF or WOFF2 file up to 8 MiB.");
};
function download(blob, extension, name = demo) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(blob);
    link.download = "DnetImageLab-" + name + "." + extension;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 5000);
}
$("svg").onclick = () => download(new Blob([last.svg], { type: "image/svg+xml" }), "svg");
$("png").onclick = () => {
    const name = demo;
    $("result").toBlob(blob => download(blob, "png", name));
};
$("theme").onclick = () => {
    const dark = document.documentElement.dataset.theme !== "dark";
    document.documentElement.dataset.theme = dark ? "dark" : "light";
    $("theme").setAttribute("aria-pressed", String(dark));
    $("theme").textContent = dark ? "☀" : "☾";
};
$("language").onchange = () => { localize($("language").value); translate(); };
attachDocs("graphics", select);
const query = new URLSearchParams(location.search);
localize(query.get("lang"));
divide();
select(Object.hasOwn(demos, query.get("op")) ? query.get("op") : "vector");
