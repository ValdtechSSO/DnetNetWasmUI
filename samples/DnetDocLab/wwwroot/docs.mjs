// Both languages are indexed together. Shortcuts refer to existing, non-destructive controls.
const guide = [
    ["files", "Archivos y vistas", "Files and views",
        "Abre un documento para convertirlo en el navegador. Los archivos se procesan en este equipo.",
        "Open a document to convert it in your browser. Files are processed on this device.", [
        ["Abrir archivo", "Open file",
            "Elige un archivo de hasta 64 MiB o arrástralo a la ventana. Usa Detener para cancelar la carga y Abrir ejemplo para volver a teide.md.",
            "Choose a file up to 64 MiB or drop it on the window. Use Stop to cancel loading and Load sample to return to teide.md.", "pick"],
        ["PDF digital y Office", "Digital PDF and Office",
            "Lee PDF con texto, Word (DOCX), Excel (XLSX) y PowerPoint (PPTX). Consulta el informe para localizar avisos de maquetación, fórmulas o fuentes. Los escaneos requieren OCR externo.",
            "Read text PDFs, Word (DOCX), Excel (XLSX) and PowerPoint (PPTX). Check the report for layout, formula or font warnings. Scans require external OCR.", "show-report"],
        ["Texto, web y datos", "Text, web and data",
            "Convierte Markdown (MD, GFM), TXT, TEXT, HTML, HTM, XHTML, CSV, TSV y JSON de Docling. El lector se elige por la extensión.",
            "Convert Markdown (MD, GFM), TXT, TEXT, HTML, HTM, XHTML, CSV, TSV and Docling JSON. The file extension selects the reader."],
        ["Libros, correo y otros documentos", "Books, email and other documents",
            "Importa OpenDocument (ODT, ODS, ODP), EPUB, RTF, LaTeX (TEX, LATEX), AsciiDoc (ADOC, ASCIIDOC) y mensajes EML o MSG.",
            "Import OpenDocument (ODT, ODS, ODP), EPUB, RTF, LaTeX (TEX, LATEX), AsciiDoc (ADOC, ASCIIDOC) and EML or MSG messages."],
        ["Fuentes locales", "Local fonts",
            "Selecciona un PDF sin cifrar o un archivo de Office junto con sus fuentes TTF o TTC. Usa el nombre de la familia como nombre de archivo. Se admiten hasta 32 fuentes y 64 MiB en total.",
            "Select one unencrypted PDF or Office file together with its TTF or TTC fonts. Use the family name as the filename. Supply up to 32 fonts totaling 64 MiB."],
        ["Vista previa y resultado", "Preview and output",
            "Muestra uno o ambos paneles. Usa el índice para saltar a un título, el porcentaje para restablecer el zoom y la cabecera para cambiar el idioma o el tema.",
            "Show either panel or both. Use the outline to jump to a heading, the percentage to reset zoom and the header to change language or theme."],
        ["Markdown", "Markdown",
            "Revisa títulos, listas, tablas, imágenes y código. Las flechas recorren el texto largo. Copiar y descargar incluyen todo el Markdown.",
            "Review headings, lists, tables, images and code. Use the arrows to page through long text. Copy and download include all Markdown.", "markdown"]
    ]],
    ["pdf", "Visor PDF", "PDF viewer",
        "Abre un PDF para activar las herramientas de página y de selección.",
        "Open a PDF to enable page and selection tools.", [
        ["PDF · C#", "PDF · C#",
            "Consulta la página dibujada por el motor local. Usa Abrir original para consultar el archivo fuente en otra pestaña con el visor del navegador.",
            "View the page drawn by the local engine. Use Open original to inspect the source file in a separate tab with your browser’s viewer.", "show-pdf"],
        ["Extracción", "Extracted",
            "Lee el contenido en orden lógico, con texto e imágenes. El orden de lectura puede diferir del orden en que se pintan los elementos.",
            "Read text and images in logical order. Reading order can differ from the order in which the page is painted.", "show-text"],
        ["Páginas, índice y marcadores", "Pages, outline and bookmarks",
            "Usa las flechas o pulsa el número de página, escribe el destino y confirma con Intro. El índice reúne los marcadores, títulos y estructura PDF disponibles.",
            "Use the arrows or click the page number, type the destination and press Enter. The outline includes available bookmarks, headings and PDF structure."],
        ["Miniaturas", "Thumbnails",
            "Localiza una página por su miniatura y pulsa para ir a ella.",
            "Find a page by its thumbnail and select it to jump there.", "thumbs"],
        ["Vista continua", "Continuous view",
            "Recorre las páginas en vertical y elige una para volver al visor.",
            "Scroll through pages vertically and select one to return to the viewer.", "continuous"],
        ["Ampliar y ajustar", "Expand and fit",
            "Amplía el visor, ajusta la página completa al espacio disponible o cambia la escala con los botones de zoom.",
            "Expand the viewer, fit the whole page to the available space or change the scale with the zoom buttons.", "original"],
        ["Selección de texto y áreas", "Text selection and boxes",
            "Activa Seleccionar para copiar texto. Activa Áreas para localizar bloques. Usa Tab, las flechas e Intro para elegir un área con el teclado.",
            "Enable Select text to copy text. Enable Boxes to locate blocks. Use Tab, arrow keys and Enter to choose a box with the keyboard."]
    ]],
    ["comparison", "Comparación visual", "Visual comparison",
        "En PDF elige Comparar. Para Office selecciona una página PNG en Formato de exportación y pulsa Comparar página.",
        "For PDF choose Compare. For Office select a page PNG under Export format and choose Compare page.", [
        ["En paralelo", "Side by side",
            "Compara la página inicial con la extracción actual tras editar texto, campos o fuentes. Ambas imágenes se generan con C# a la misma escala.",
            "Compare the initial page with the current extraction after changing text, fields or fonts. C# generates both images at the same scale.", "native"],
        ["Referencia PNG", "PNG reference",
            "Carga la misma página exportada desde otro visor para una comprobación independiente. Usa un PNG estático de hasta 16 MiB y 16 Mpx, con un máximo de 8192 píxeles por lado.",
            "Load the same page exported from another viewer for an independent check. Use a static PNG up to 16 MiB and 16 MP, with at most 8192 pixels per side."],
        ["Superponer", "Overlay",
            "Arrastra el divisor o mueve el deslizador con las flechas. Inicio muestra el renderizado y Fin muestra la referencia.",
            "Drag the divider or use the slider’s arrow keys. Home reveals the rendered page and End reveals the reference."],
        ["Mapa de diferencias por píxel", "Pixel difference map",
            "Ajusta el umbral de 0 a 255. El mapa resalta los píxeles cuya mayor diferencia RGB supera ese valor. Comprueba el porcentaje, usa 1:1 para ver el detalle o guarda el mapa en PNG.",
            "Adjust the threshold from 0 to 255. The map highlights pixels whose largest RGB difference exceeds it. Check the percentage, inspect at 1:1 or save the map as PNG."],
        ["Alta resolución y ejes de fuente", "High resolution and font axes",
            "Sube el límite del lado mayor de 1800 a 3000 píxeles. En PDF con fuentes variables compatibles, ajusta los ejes, aplica o restablece los valores y guarda el PNG.",
            "Raise the longest-side limit from 1800 to 3000 pixels. For PDFs with supported variable fonts, adjust the axes, apply or reset the values and save the PNG."]
    ]],
    ["blocks", "Bloques y tablas", "Blocks and tables",
        "Comprueba la estructura y corrige la extracción sin sobrescribir el documento original.",
        "Check the structure and correct the extraction while keeping the original document intact.", [
        ["Inspector de bloques", "Block inspector",
            "En Bloques pulsa Editar para ver el tipo de bloque, origen, jerarquía, página, palabras y estilos disponibles.",
            "In Blocks choose Edit to inspect the block type, source, hierarchy, page, words and available styles.", "blocks"],
        ["Buscar y localizar", "Search and locate",
            "Busca en todos los bloques y recorre los resultados. Mostrar en PDF señala el texto cuando existen coordenadas.",
            "Search all blocks and page through matches. Show in PDF highlights text when coordinates are available.", "find-blocks"],
        ["Coordenadas", "Coordinates",
            "El inspector dibuja la posición en la página. X, Y, ancho y alto se expresan en puntos desde la esquina superior izquierda de la página sin girar.",
            "The inspector shows the location on the page. X, Y, width and height are measured in points from the top left of the unrotated page."],
        ["Texto y orden de lectura", "Text and reading order",
            "Corrige el texto, cambia un párrafo a título de nivel 1 a 6 o mueve un bloque. Aplica los cambios para actualizar la extracción y las exportaciones.",
            "Correct text, turn a paragraph into a level 1–6 heading or move a block. Apply changes to update extraction and exports."],
        ["Tablas y celdas combinadas", "Tables and merged cells",
            "Consulta filas y columnas. En tablas editables de hasta 2000 celdas, enfoca una celda para ver su dirección, ancla y extensión.",
            "Check row and column counts. In editable tables up to 2000 cells, focus a cell to inspect its address, anchor and span."],
        ["Deshacer y conservar cambios", "Undo and keep changes",
            "Deshacer recupera la última revisión. Descarga JSON + Dnet antes de abrir otro archivo o recargar la página para conservar la extracción corregida.",
            "Undo restores the last revision. Download JSON + Dnet before opening another file or reloading to keep the corrected extraction.", "blocks"]
    ]],
    ["chunks", "Fragmentos", "Chunks",
        "Divide el documento para búsqueda y recuperación de información (RAG). Puedes repetir la división sin volver a cargar el archivo.",
        "Split the document for search and retrieval (RAG). Repeat chunking without reopening the file.", [
        ["Tamaño y solapamiento", "Size and overlap",
            "Elige de 1 a 4096 unidades por fragmento y un solapamiento menor que el máximo. Pulsa Aplicar para recalcular.",
            "Set 1 to 4096 units per chunk and an overlap smaller than the maximum. Choose Apply to recalculate.", "chunks"],
        ["Palabras e híbrida", "Words and hybrid",
            "Palabras crea ventanas de texto. Híbrida tiene en cuenta la estructura y el límite de palabras para agrupar contenido.",
            "Words creates text windows. Hybrid uses document structure and the word budget to group content.", "chunks"],
        ["Tokens UTF-8 y BPE", "UTF-8 and BPE tokens",
            "Cuenta bytes UTF-8 o usa un vocabulario BPE, cl100k_base u o200k_base. Carga los rangos locales en un archivo de hasta 12 MiB, con un token Base64 y su rango por línea.",
            "Count UTF-8 bytes or use a BPE, cl100k_base or o200k_base vocabulary. Load a local ranks file up to 12 MiB with a Base64 token and its rank on each line.", "chunks"],
        ["Trazabilidad y JSONL", "Provenance and JSONL",
            "Revisa la sección y la página de cada fragmento. Los modos de recuperación incluyen identificadores, unidades y bloques de origen. Exporta JSONL · RAG o descarga los fragmentos en JSON.",
            "Review each chunk’s section and page. Retrieval modes include IDs, unit counts and source blocks. Export JSONL · RAG or download chunks as JSON.", "chunks"]
    ]],
    ["forms", "Formularios y firmas", "Forms and signatures",
        "Las opciones disponibles dependen del cifrado, los permisos, los campos y las firmas del PDF.",
        "Available options depend on PDF encryption, permissions, fields and signatures.", [
        ["PDF protegido", "Protected PDF",
            "Abre el PDF por separado e introduce la contraseña localmente. Los permisos pueden limitar la extracción. Los archivos exportados quedan sin cifrar.",
            "Open the PDF separately and enter its password locally. Permissions can restrict extraction. Exported files are unencrypted.", "pick"],
        ["AcroForm y XFA", "AcroForm and XFA",
            "Abre Formulario PDF, cambia los campos y aplica los valores para revisar la vista previa. Los avisos indican qué reglas no se pudieron evaluar.",
            "Open PDF form, change fields and apply values to review the preview. Warnings identify rules that could not be evaluated.", "pdf-fields"],
        ["Guardar copia PDF", "Save PDF copy",
            "Guarda una copia de formularios compatibles sin firma ni cifrado. Los campos XFA necesitan vínculos de datos. En modo de vista previa puedes guardar la página como PNG.",
            "Save a copy of supported unsigned, unencrypted forms. XFA fields require data bindings. In preview mode you can save the page as PNG."],
        ["Integridad y huella SHA-256", "Integrity and SHA-256 fingerprint",
            "Revisa la cobertura de cada firma y su sello de tiempo. Compara la huella del certificado con una obtenida por un canal de confianza. La integridad por sí sola no acredita la identidad.",
            "Review each signature’s coverage and timestamp. Compare the certificate fingerprint with one obtained from a trusted source. Integrity alone does not establish identity."],
        ["Archivo firmado y PAdES", "Signed archives and PAdES",
            "Selecciona la firma y una raíz de confianza independiente en DER. Puedes indicar una fecha UTC. La comprobación de evidencias es local y no certifica PAdES-LTA.",
            "Select the signature and an independently trusted DER root. Optionally enter a UTC date. The local evidence check does not certify PAdES-LTA."]
    ]],
    ["export", "Exportación", "Export",
        "El selector ofrece los formatos que se pueden generar con el documento y la estrategia de fragmentación actuales.",
        "The selector lists formats available for the current document and chunking strategy.", [
        ["Copiar y descargar", "Copy and download",
            "Usa los iconos de la vista activa para copiar o descargar Markdown, bloques o fragmentos. Si la vista está recortada, algunas acciones se desactivan. La descarga de fragmentos JSON admite hasta 64 MiB.",
            "Use the active view’s buttons to copy or download Markdown, blocks or chunks. Some actions are disabled in partial previews. Chunk JSON downloads support up to 64 MiB."],
        ["Docling JSON y JSON + Dnet", "Docling JSON and JSON + Dnet",
            "Usa Docling JSON para intercambiar la estructura y la variante extendida para conservar también los recursos locales y datos de Dnet.",
            "Use Docling JSON to exchange document structure or the extended version to include local resources and Dnet data.", "format"],
        ["HTML, TXT y Markdown", "HTML, TXT and Markdown",
            "Exporta HTML o texto plano, incrusta imágenes en Markdown o elige Markdown · Docling para aplicar las convenciones del formato.",
            "Export HTML or plain text, embed images in Markdown or choose Markdown · Docling for Docling formatting conventions.", "format"],
        ["Tablas CSV y gráficos", "CSV tables and charts",
            "Selecciona cada tabla para exportarla como CSV con fórmulas tratadas como texto. Las series de barras y columnas compatibles también muestran una vista de gráfico.",
            "Select each table to export CSV with formula-like cells treated as text. Supported bar and column series also show a chart preview.", "format"],
        ["Imágenes y ZIP", "Images and ZIP",
            "Guarda una imagen original, conviértela a PNG cuando sea compatible o descarga todas en ZIP. El paquete admite hasta 10 000 imágenes y 64 MiB de datos de origen.",
            "Save an original image, convert it to PNG when supported or download all images as ZIP. The archive accepts up to 10,000 images and 64 MiB of source data.", "format"],
        ["Páginas de Office", "Office pages",
            "En DOCX, PPTX o XLSX selecciona una página PNG para compararla o exportarla. El informe indica posibles diferencias de maquetación.",
            "For DOCX, PPTX or XLSX select a page PNG to compare or export. Check the report for possible layout differences.", "format"]
    ]],
    ["bench", "Informes y lotes", "Reports and batches",
        "Consulta las métricas de una conversión o procesa una selección de documentos locales.",
        "Inspect one conversion or process a selection of local documents.", [
        ["Informe de conversión", "Conversion report",
            "Consulta los avisos, recuentos, tiempos por fase y memoria administrada .NET al finalizar cada fase. No mide picos. Descarga el informe JSON sin nombres ni contenido.",
            "Review warnings, counts, phase timings and managed .NET memory at each phase boundary. Peaks are not measured. Download a JSON report without filenames or content.", "show-report"],
        ["Comparar con Rust", "Compare with Rust",
            "Compara el Markdown de C# con docling.rs. Recorre las líneas distintas y descarga las diferencias o los resultados de ambos motores. Los PDF protegidos quedan excluidos.",
            "Compare C# Markdown with docling.rs. Step through differing lines and download the differences or both outputs. Protected PDFs are excluded.", "compare"],
        ["Medir y comprobar paridad", "Benchmark and check parity",
            "Mide el archivo actual, abre un lote o ejecuta la suite de siete ejemplos. Elige 1, 5, 10 o 20 repeticiones. Revisa p50, p95, memoria y coincidencia del Markdown.",
            "Measure the current file, open a batch or run the seven-example parity suite. Choose 1, 5, 10 or 20 runs. Check p50, p95, memory and Markdown equality.", "benchmark"],
        ["Historial CSV", "CSV history",
            "Descarga las mediciones de la pestaña en CSV o borra el historial. Se conservan hasta 500 resultados.",
            "Download measurements from this tab as CSV or clear the history. Up to 500 results are retained.", "benchmark"],
        ["Convertir a ZIP", "Convert to ZIP",
            "Selecciona hasta 250 archivos para obtener un Markdown por documento. El límite es de 64 MiB por entrada y 64 MiB de Markdown en total. Arrastrar varios documentos inicia una prueba de rendimiento.",
            "Select up to 250 files for one Markdown entry per document. Limits are 64 MiB per input and 64 MiB of Markdown in total. Dropping several documents starts a benchmark.", "benchmark"],
        ["Progreso y cancelación", "Progress and cancellation",
            "Sigue el archivo activo, el tiempo, el porcentaje y los errores. Pulsa Detener o cierra la ventana para cancelar. Solo se descargan lotes ZIP completos.",
            "Track the current file, time, percentage and errors. Choose Stop or close the window to cancel. Only complete ZIP batches are downloaded.", "benchmark"]
    ]]
];

const assemblies = [
    ["Dnet.Docling", "Dnet.Docling",
        "Conversión, estructura, edición, exportación y fragmentación.", "Conversion, structure, editing, export and chunking."],
    ["Rendering", "Dnet.Docling.Rendering",
        "Renderizado de páginas, regiones y caché de imágenes.", "Page rendering, regions and image caching."]
];
const normalize = text => text.toLowerCase().normalize("NFD").replace(/\p{M}/gu,"").trim();
const cache = new Map();

// The API generator emits one fenced declaration per type and one bullet per member.
// Keep the text inert even when it contains markup or generic C# type arguments.
async function reference(name) {
    if (cache.has(name)) return cache.get(name);
    const response = await fetch(new URL("./api/"+name+".txt", import.meta.url));
    if (!response.ok) throw Error(name);
    const types = (await response.text()).replaceAll("\r","").split(/^## /m).slice(1).map(block => {
        const [title,signature,body] = block.split(/```(?:csharp)?\n/);
        const summary = body.split(/^- /m,1)[0].trim();
        const members = Array.from(body.matchAll(/^- `([^`\n]+)`(?:: (.*))?$/gm), ([,code,info]) =>
            ({code,info,search:normalize(code+" "+(info ?? ""))}));
        return {title:title.trim(),signature:signature.trim(),summary,members,search:normalize(title+signature+summary)};
    });
    if (!types.length) throw Error(name);
    cache.set(name,types);
    return types;
}

function node(tag,text,style) {
    const el = document.createElement(tag);
    if (text) el.textContent = text;
    if (style) el.className = style;
    return el;
}

function apiEntry(type,expand) {
    const details = node("details"), title = node("summary",type.title);
    details.lang = "en";
    title.append(node("span",String(type.members.length)));
    details.append(title,node("code",type.signature));
    if (type.summary) details.append(node("p",type.summary));
    for (const {code,info} of type.members) {
        const row = node("div",null,"doc-member");
        row.append(node("code",code));
        if (info) row.append(node("p",info));
        details.append(row);
    }
    details.open = expand;
    return details;
}

export async function showDocs(dialog,language,actionFor) {
    const localized = (es,en) => language === "en" ? en : es;
    const search = dialog.querySelector("input"), nav = dialog.querySelector("nav");
    const content = dialog.querySelector(".doc-content"), notice = dialog.querySelector(".doc-notice");
    const sections = guide.map(([key,es,en,introEs,introEn,features]) => ({
        key, title:localized(es,en), intro:localized(introEs,introEn), search:normalize(es+" "+en),
        rows:features.map(([labelEs,labelEn,infoEs,infoEn,id]) => ({
            title:localized(labelEs,labelEn), info:localized(infoEs,infoEn), id,
            search:normalize([labelEs,labelEn,infoEs,infoEn].join(" "))
        }))
    }));
    const api = assemblies.map(([key,name,es,en]) => ({key,name,title:key,intro:localized(es,en),search:normalize(name)}));
    sections.push(...api);
    let selected = sections[0];

    function featureEntry(row) {
        const entry = node("div",null,"doc-operation"), text = node("div");
        text.append(node("strong",row.title),node("p",row.info));
        entry.append(text);
        if (row.id && actionFor(row.id)) {
            const button = node("button",localized("Abrir","Open"),"doc-action");
            button.setAttribute("aria-label",button.textContent+" · "+row.title);
            button.onclick = () => {
                const open = actionFor(row.id);
                if (!open) return render();
                dialog.close();
                open();
            };
            entry.append(button);
        }
        return entry;
    }

    function render(referencesLoaded = false) {
        const previous = selected;
        const query = normalize(search.value);
        for (const section of sections) {
            const all = section.search.includes(query);
            section.matches = section.rows ? section.rows.filter(row => all || row.search.includes(query)) :
                (section.types ?? []).flatMap(type => {
                    if (all || type.search.includes(query)) return [type];
                    const members = type.members.filter(member => member.search.includes(query));
                    return members.length ? [{...type,members}] : [];
                });
            section.button.disabled = !section.matches.length;
            section.count.textContent = section.failed ? "!" : section.rows || section.types ? String(section.matches.length) : "…";
        }
        const first = sections.find(s => s.matches.length);
        if (first && !selected.matches.length) selected = first;
        for (const section of sections)
            section.button.setAttribute("aria-pressed",String(!!first && section === selected));
        const failed = api.filter(section => section.failed).map(s => s.name);
        const loading = api.some(s => !s.types && !s.failed);
        notice.textContent = failed.length ? localized("No se pudo cargar ","Could not load ")+failed.join(", ") :
            first ? "" : loading ? localized("Buscando…","Searching…") : localized("Sin resultados","No results");
        // Loading the API in the background must preserve the reader's scroll and focus.
        if (referencesLoaded && first && selected === previous && selected.rows) return;
        content.replaceChildren();
        content.scrollTop = 0;
        if (!first) return;
        selected.button.scrollIntoView({block:"nearest",inline:"nearest"});
        content.append(node("h3",selected.name ?? selected.title),node("p",selected.intro));
        for (const item of selected.matches)
            content.append(selected.rows ? featureEntry(item) : apiEntry(item,!!query && selected.matches.length <= 4));
    }

    nav.replaceChildren();
    for (const section of sections) {
        if (section === sections[0]) nav.append(node("h3",localized("Laboratorio","Lab")));
        if (section === api[0]) nav.append(node("h3","API · C#"));
        section.button = node("button",section.title);
        section.button.dataset.section = section.key;
        section.count = node("span");
        section.button.append(section.count);
        section.button.onclick = () => { selected = section; render(); };
        nav.append(section.button);
    }
    const filter = () => render();
    search.oninput = filter;
    dialog.onclose = () => {
        if (dialog.open) return;
        search.value = "";
        search.oninput = null;
        dialog.onclose = null;
        nav.replaceChildren();
        content.replaceChildren();
    };
    render();
    await Promise.all(api.map(async section => {
        try { section.types = await reference(section.name); }
        catch { section.failed = true; }
    }));
    if (dialog.open && search.oninput === filter) render(true);
}
