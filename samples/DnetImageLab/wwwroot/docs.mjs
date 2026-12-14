import { language, t, translate } from "./locale.mjs";

const packages = [
    ["Dnet.Image", "Edición, formatos, animación y metadatos", "Editing, formats, animation and metadata"],
    ["Advanced", "Restauración, detección, morfología y comparación", "Restoration, detection, morphology and comparison"],
    ["Animation", "Lottie 2D, máscaras, degradados y texto animado", "2D Lottie, masks, gradients and animated text"],
    ["ColorManagement", "Perfiles ICC y conversión de color", "ICC profiles and colour conversion"],
    ["Drawing", "Trazados, degradados y composición de capas", "Paths, gradients and layer compositing"],
    ["Gpu.Native", "Escritorio · Metal, Vulkan y Direct3D 12", "Desktop · Metal, Vulkan and Direct3D 12"],
    ["Gpu", "WebGPU, texturas, filtros y modos de mezcla", "WebGPU textures, filters and blend modes"],
    ["Pdf", "PDF vectorial, perfiles ICC, marcadores y enlaces", "Vector PDF, ICC profiles, bookmarks and links"],
    ["Scene", "Capas, redibujado parcial y grabación de escenas", "Layers, partial redraw and scene recording"],
    ["Vector", "SVG, curvas, trazos discontinuos, máscaras y filtros", "SVG curves, dashes, masks and filters"],
    ["ModernFormats", "Códecs, edición RGBA16 y HDR", "Codecs, RGBA16 editing and HDR"],
    ["Typography", "Fuentes variables, WOFF, WOFF2, COLR y texto bidireccional", "Variable fonts, WOFF, WOFF2, COLR and bidirectional text"]
];

function node(tag, text, className) {
    const el = document.createElement(tag);
    if (text) el.textContent = text;
    if (className) el.className = className;
    return el;
}

const normalize = text => text.toLowerCase().normalize("NFD").replace(/\p{M}/gu, "").replaceAll("_", "");
const cache = new Map();

function licences() {
    const core = "precision/notices/Dnet.Image/";
    const modern = "precision/notices/Dnet.Image.ModernFormats/";
    const rust = "reference/";
    const files = [
        [core, "LICENSE.md", "Apache License 2.0"],
        [core, "THIRD-PARTY-NOTICES.md", "Photon · Roboto · font-rs · Rust · JPEG · PNG · WebP"],
        [core, "LICENSE-image-MIT.txt", "image 0.24.9 · MIT"],
        [core, "README-IJG.txt", "Independent JPEG Group"],
        [core, "NETWASM-NOTICES.txt", "NetWasm · .NET · Emscripten · NetWasmGC"],
        [modern, "THIRD-PARTY-NOTICES.md", "Meziantou.Framework.Imaging · libjxl · jixel · AV1"],
        [modern, "LICENSE-AV1.txt", "Alliance for Open Media"],
        [rust, "LICENSE.md", "Photon 0.3.3 · Apache License 2.0"],
        [rust, "THIRD-PARTY-NOTICES.md", "Silvia O’Dwyer · Photon"],
        [rust, "DEPENDENCY-LICENSES.txt", t("Dependencias de Rust", "Rust dependencies")]
    ];
    return {
        key: "licenses", title: t("Licencias", "Licenses"),
        subtitle: t("Los doce paquetes de Dnet.Image se distribuyen bajo Apache 2.0. Cada componente de terceros conserva sus condiciones. La integración del editor tiene licencia comercial.",
            "All twelve Dnet.Image packages ship under Apache 2.0. Third-party components retain their own terms. The editor integration is commercially licensed."),
        files: files.map(([folder, file, label]) => {
            const group = folder === rust ? t("Referencia Rust", "Rust reference") :
                folder === modern ? "Dnet.Image.ModernFormats" : "Dnet.Image";
            return { group, file, label, url: new URL(folder + file, import.meta.url),
                search: normalize(["licenses licencias", group, file, label].join(" ")) };
        })
    };
}

function licenceFile({ label, file, url }) {
    const details = node("details", "", "doc-licence");
    const download = node("a", translate("Descargar") + " · " + file);
    download.href = url.href;
    download.download = file;
    const text = node("pre");
    text.lang = "en";
    details.append(node("summary", label), download, text);
    details.ontoggle = async () => {
        if (!details.open) return;
        text.textContent = t("Cargando…", "Loading…");
        try {
            if (!cache.has(url.href)) {
                const response = await fetch(url);
                if (!response.ok || response.headers.get("content-type")?.includes("text/html")) throw Error(file);
                cache.set(url.href, await response.text());
            }
            text.textContent = cache.get(url.href);
        } catch {
            text.textContent = t("No se pudo leer el archivo. Vuelve a abrirlo para reintentar.",
                "Could not read the file. Reopen to retry.");
        }
    };
    return details;
}

// Read the same generated namespace files as the repository API reference. Never interpret HTML.
async function reference(name) {
    if (cache.has(name)) return cache.get(name);
    const response = await fetch(new URL("./api/" + name + ".txt", import.meta.url));
    if (!response.ok) throw Error(name);
    const types = (await response.text()).replaceAll("\r", "").split(/^## /m).slice(1).map(block => {
        const [type, declaration, ...description] = block.split(/\n\n|\n- /);
        const members = [...block.matchAll(/^- `([^`\n]+)`(?:: (.*))?$/gm)]
            .map(([, signature, summary]) => ({ signature, summary }));
        return { type, declaration: declaration.split("\n")[1], summary: description[0], members };
    });
    if (!types.length) throw Error(name);
    cache.set(name, types);
    return types;
}

async function labs() {
    const [{ operations, codecs, catalog, samplingFilters }, precision] = await Promise.all([
        import("./operations.mjs"), import("./precision-catalog.mjs")
    ]);
    return [
        { key: "comparison", title: t("Comparativa", "Comparison"),
          subtitle: t(operations.length + " funciones de Photon y " + codecs.length + " exportaciones adicionales",
              operations.length + " Photon functions and " + codecs.length + " additional encoders"),
          rows: catalog.map(({ id, label, group, param }) => {
              const [name, values, , unit = ""] = param ?? [];
              let info = values ? translate(name) + " · " + values.map(v => translate(v) + unit).join(", ") : "";
              if (id === "resize" || id === "resize_img_browser")
                  info += " · " + samplingFilters.map(v => translate(v)).reverse().join(", ");
              return { id, label: translate(label), group: translate(group), info,
                  search: normalize([id, label, translate(label, "en"), group, translate(group, "en"), info].join(" ")) };
          }) },
        { key: "graphics", title: t("Gráficos", "Graphics"),
          subtitle: t("Demos interactivas en C# y NetWasm", "Interactive C# and NetWasm demos"),
          rows: [
              ["vector", "Paisaje vectorial", "Vector landscape", "Vector", "SvgDocument · ImageScene"],
              ["animation", "Vuelo en globo", "Balloon flight", "Animation", "SceneTimeline · SceneKeyframe"],
              ["typography", "Cartel tipográfico", "Type poster", "Typography", "Paragraph · FontFace"],
              ["gpu", "Filtros de imagen", "Image filters", "Gpu", "GpuPipeline · WebGPU / CPU"]
          ].map(([id, es, en, name, info]) => ({ id, label: t(es, en), group: "Dnet.Image." + name, info,
              search: normalize([id, es, en, name, info].join(" ")) })) },
        { key: "precision", title: "RGBA16",
          subtitle: t("Procesamiento de 16 bits en NetWasm", "16-bit processing in NetWasm"),
          rows: precision.catalog.map(([id, es, en = es], index) => {
              const group = precision.isAdvanced(index) ? t("Avanzado", "Advanced") : "HDR · ICC";
              return { id, label: t(es, en), group, search: normalize([id, es, en, group].join(" ")) };
          }) }
    ];
}

function apiType({ type, declaration, summary, members }, expand) {
    const details = node("details");
    const head = node("summary", type);
    head.append(node("span", String(members.length)));
    details.append(head, node("code", declaration));
    if (summary) details.append(node("p", summary));
    for (const member of members) {
        const row = node("div", "", "doc-member");
        row.append(node("code", member.signature));
        if (member.summary) row.append(node("p", member.summary));
        details.append(row);
    }
    details.lang = "en";
    details.open = expand;
    return details;
}

export function attachDocs(current, run) {
    document.getElementById("doc").onclick = () => open(current);
    document.getElementById("licenses").onclick = () => open("licenses");
    async function open(selected) {
        const dialog = node("dialog");
        dialog.id = "docs";
        dialog.setAttribute("aria-labelledby", "doc-title");
        const heading = node("div", "", "row doc-heading");
        const title = node("h2", t("Documentación", "Documentation"));
        title.id = "doc-title";
        const close = node("button", "×", "icon");
        close.setAttribute("aria-label", t("Cerrar", "Close"));
        close.onclick = () => dialog.close();
        heading.append(title, node("span", "Dnet.Image"), node("div", "", "spacer"), close);
        const search = node("input");
        search.type = "search";
        search.autofocus = true;
        search.placeholder = t("Buscar función, tipo o método…", "Search functions, types or methods…");
        search.setAttribute("aria-label", search.placeholder);
        const nav = node("nav");
        const content = node("div", "", "doc-content");
        const notice = node("div", t("Cargando…", "Loading…"), "doc-notice");
        notice.setAttribute("role", "status");
        dialog.append(heading, search, nav, notice, content);
        document.body.append(dialog);
        dialog.onclose = () => dialog.remove();
        dialog.showModal();

        let sections;
        try {
            sections = await labs();
        } catch {
            notice.textContent = t("No se pudo cargar el catálogo.", "Could not load the catalog.");
            return;
        }
        const api = packages.map(([key, es, en]) => ({
            key, title: key, name: key === "Dnet.Image" ? key : "Dnet.Image." + key, subtitle: t(es, en)
        }));
        sections.push(licences(), ...api);

        function action(row) {
            const here = selected === current;
            const label = here ? t("Probar", "Run") : t("Abrir en otra pestaña", "Open in a new tab");
            const button = node(here ? "button" : "a", here ? label : "↗", "doc-action");
            button.setAttribute("aria-label", label + " · " + row.label);
            button.title = label;
            if (here) {
                button.onclick = () => {
                    if (document.getElementById("op")?.disabled) {
                        notice.textContent = t("Espera a que termine la prueba.", "Wait for the current test to finish.");
                        return;
                    }
                    dialog.close();
                    run(row.id);
                };
            } else {
                button.href = (selected === "comparison" ? "./" : selected + ".html") + "?" +
                    new URLSearchParams({ lang: language, op: row.id });
                button.target = "_blank";
                button.rel = "noopener";
            }
            return button;
        }

        function render(preserveReading = false) {
            const query = normalize(search.value.trim());
            const matches = text => normalize(text).includes(query);
            for (const section of sections) {
                if (section.rows || section.files) {
                    section.items = (section.rows ?? section.files).filter(row => row.search.includes(query));
                } else {
                    section.items = (section.types ?? []).flatMap(type => {
                        if (!query || matches(section.name) || matches(type.type + " " + type.summary)) return [type];
                        const members = type.members.filter(m => matches(m.signature + " " + (m.summary ?? "")));
                        return members.length ? [{ ...type, members }] : [];
                    });
                }
            }
            const first = sections.find(s => s.items.length);
            let section = sections.find(s => s.key === selected);
            if (!section.items.length && first) section = first;
            selected = section.key;
            for (const s of sections) {
                s.button.disabled = !s.items.length;
                s.button.setAttribute("aria-pressed", String(s === section));
                s.count.textContent = s.failed ? "!" : s.rows || s.files || s.types ? String(s.items.length) : "…";
            }
            if (first) section.button.scrollIntoView({ block: "nearest", inline: "nearest" });
            const failed = api.filter(s => s.failed).map(s => s.name);
            notice.textContent = failed.length ? t("No se pudo cargar ", "Failed to load ") + failed.join(", ") :
                !first ? t("Sin resultados", "No results") : "";
            if (preserveReading && section.files && first) return;
            content.replaceChildren();
            content.scrollTop = 0;
            if (!first) return;
            content.append(node("h3", section.name ?? section.title), node("p", section.subtitle));
            if (section.rows || section.files) {
                if (section.files) {
                    const credit = node("p", "This software is based in part on the work of the Independent JPEG Group.");
                    credit.lang = "en";
                    content.append(credit);
                }
                let previous;
                for (const row of section.items) {
                    if (previous !== row.group) content.append(node("h4", row.group));
                    previous = row.group;
                    if (section.files) {
                        content.append(licenceFile(row));
                        continue;
                    }
                    const entry = node("div", "", "doc-operation");
                    const text = node("div");
                    text.append(node("strong", row.label), node("code", row.id));
                    if (row.info) text.append(node("p", row.info));
                    entry.append(text, action(row));
                    content.append(entry);
                }
            } else {
                for (const type of section.items) content.append(apiType(type, !!query && section.items.length <= 4));
            }
        }

        for (const s of sections) {
            if (s === sections[0]) nav.append(node("h4", t("Laboratorio", "Lab")));
            if (s === api[0]) nav.append(node("h4", "API · C#"));
            s.button = node("button", s.title);
            s.count = node("span");
            s.button.append(s.count);
            s.button.dataset.section = s.key;
            s.button.onclick = () => { selected = s.key; render(); };
            nav.append(s.button);
        }
        search.oninput = () => render();
        render();
        await Promise.all(api.map(async s => {
            try { s.types = await reference(s.name); }
            catch { s.failed = true; }
        }));
        if (dialog.open) render(selected === "licenses");
    }
}
