import { setChoices, disableChoices, removeChoices, selectLanguage } from "./selects.mjs";
import { compareMarkdown } from "./compare.mjs";
import { benchmark } from "./benchmark.mjs";
import { pdfPreview } from "./pdf-view.mjs";
import { markdownPage } from "./output-pages.mjs";
import { blockEditor } from "./editor.mjs";

const $ = id => document.getElementById(id);
const root = document.documentElement;
const labels = {
    documentation: ["Documentación","Documentation"],
    docSearch: ["Buscar función, tipo o método…","Search features, types or methods…"],
    docSections: ["Secciones de la documentación","Documentation sections"],
    docError: ["No se pudo cargar la documentación.","Could not load documentation."],
    layout: ["Distribución de paneles","Panel layout"],
    previewOnly: ["Solo vista previa","Preview only"], both: ["Ambos paneles","Both panels"],
    outputOnly: ["Solo resultado","Output only"], report: ["Informe","Report"],
    reportTitle: ["Informe de conversión","Conversion report"],
    elapsed: ["Tiempo","Elapsed"], managed: ["Memoria .NET","Managed memory"], inputSize: ["Archivo","File size"],
    pageTotal: ["Páginas","Pages"], tableTotal: ["Tablas","Tables"], imageTotal: ["Imágenes","Images"],
    textSize: ["Markdown (UTF-16)","Markdown (UTF-16)"], lines: ["Líneas","Lines"], warnings: ["Avisos de compatibilidad","Compatibility warnings"],
    otherWarnings: ["Otros avisos","Other warnings"],
    noneReported: ["Sin avisos registrados.","No warnings reported."],
    phaseTitle: ["Tiempos y memoria por fase","Time and memory by phase"], phase: ["Fase","Phase"],
    convertModel: ["Conversión","Conversion"], updateModel: ["Edición","Edit"],
    markdownPhase: ["Metadatos y Markdown","Metadata and Markdown"], prepareViews: ["Vistas previas","Previews"],
    measurementNote: ["El resumen mide hasta generar Markdown. La tabla muestra la duración de cada fase y la memoria administrada al terminarla, sin medir picos. Incluye la última división en fragmentos.",
        "The summary ends at Markdown generation. Each row gives phase duration and managed memory at phase end, including the latest chunking run. Peaks are not measured."],
    rows: ["Filas","Rows"], columns: ["Columnas","Columns"], anchor: ["Ancla","Anchor"],
    widthPt: ["Ancho","Width"], heightPt: ["Alto","Height"], noBox: ["Sin coordenadas de página","No page coordinates"],
    progress: ["Progreso del lote","Batch progress"], succeeded: ["Correctos","Succeeded"], failedFiles: ["Fallidos","Failed"],
    processing: ["Procesando","Processing"], packing: ["Generando ZIP…","Building ZIP…"],
    comparePage: ["Comparar página","Compare page"], sideBySide: ["En paralelo","Side by side"],
    pixelDiff: ["Diferencias","Differences"], saveMap: ["Guardar mapa","Save map"],
    actualPixels: ["Mostrar el mapa a tamaño real","Show map at actual size"],
    threshold: ["Umbral","Threshold"], changed: ["Píxeles distintos","Changed pixels"],
    mapLegend: ["Gris oscuro hasta el umbral. De amarillo a rojo según aumenta la diferencia máxima entre canales RGB (0–255).",
        "Dark gray up to the threshold. Yellow to red as the largest RGB channel difference increases (0–255)."],
    loadReference: ["Cargar referencia PNG","Load reference PNG"], resetReference: ["Usar original C#","Use C# original"],
    initialPage: ["Original · C#","Original · C#"], externalPage: ["Referencia PNG","PNG reference"],
    renderedPage: ["Renderizado","Rendered"], resized: ["Referencia ajustada a","Reference resized to"],
    referenceError: ["Elige un PNG estático válido de hasta 16 MiB y 16 Mpx (máximo 8192 por lado).",
        "Choose a valid static PNG up to 16 MiB and 16 MP (8192 per side maximum)."],
    reportPrivacy: ["El JSON incluye métricas y códigos de aviso. Omite el nombre y el contenido del archivo.",
        "JSON includes metrics and warning codes. File name and content are omitted."],
    chunkExportLimit: ["El JSON de fragmentos supera el límite de 64 MiB. Reduce el solapamiento o aumenta el tamaño de los fragmentos.",
        "Chunk JSON exceeds 64 MiB. Reduce overlap or increase the chunk size."],
    clippedChunk: ["Fragmento recortado en pantalla. Descarga el JSON para leerlo completo.",
        "Chunk shortened on screen. Download JSON for its full text."],
    "issue-embedded-font": ["No se ha podido usar una fuente incrustada.","An embedded font could not be used."],
    "issue-latin1-input": ["Se ha interpretado el archivo como Latin-1. Comprueba los acentos.","The file was read as Latin-1. Check accented characters."],
    "issue-font-substitution": ["Se han usado métricas de una fuente de sustitución. Puedes abrir el documento junto con sus fuentes TTF o TTC.",
        "Substitute font metrics were used. You can open the document with its TTF or TTC files."],
    "issue-word-wrap-contour": ["El texto rodea el rectángulo de la imagen.","Text wraps around the image rectangle."],
    "issue-text-clipped": ["Hay texto recortado en la vista previa.","Some preview text is clipped."],
    "issue-word-note-overflow": ["Una línea de nota no cabe en el área imprimible. El texto sigue disponible en la extracción.","A note line exceeds the printable area. The extracted text is still available."],
    "issue-word-row-overflow": ["Una fila o combinación de filas supera el espacio de la página.","A row or merged group is taller than the available page area."],
    "issue-sheet-paper": ["Se ha supuesto papel A4 para la vista de impresión.","The print preview assumes A4 paper."],
    "issue-sheet-pagination": ["La hoja supera la página y se muestra como cuadrícula.","The sheet exceeds the page and is shown as a grid."],
    "issue-sheet-print-area": ["No se pudo interpretar el área de impresión. La tabla sigue disponible.","The print area could not be resolved. The table is still available."],
    "issue-sheet-scale": ["La hoja supera el número de páginas solicitado incluso al 10 %.","The sheet exceeds the requested page count even at 10% scale."],
    "issue-sheet-chart-fit": ["Se ha ajustado un gráfico al área de impresión.","A chart was fitted to the printable area."],
    "issue-sheet-limit": ["La vista previa de la hoja alcanzó un límite.","The worksheet preview reached a limit."],
    "issue-sheet-rule": ["Se omitió una regla de formato condicional.","A conditional formatting rule was skipped."],
    "issue-sheet-formula": ["Hay fórmulas sin evaluar.","Some formulas could not be evaluated."],
    "issue-slide-geometry": ["Se omitió una forma de la diapositiva.","A slide shape was skipped."],
    "issue-slide-animation": ["Las diapositivas se muestran sin animación.","Slide animations are omitted."],
    "issue-xfa-script": ["No se pudo ejecutar una regla XFA.","An XFA rule could not be evaluated."],
    "issue-xfa-layout": ["Se muestra la representación PDF disponible del formulario XFA.","Showing the available PDF representation of the XFA form."],
    compareCertificate: ["Comparar huella SHA-256 del certificado","Compare certificate SHA-256 fingerprint"],
    expectedFingerprint: ["Pega la huella obtenida de una fuente de confianza","Paste the fingerprint from a trusted source"],
    invalidFingerprint: ["Introduce 64 dígitos hexadecimales, con o sin separadores de dos puntos.","Enter 64 hexadecimal digits, optionally separated by colons."],
    fingerprintMatch: ["La huella coincide con la firma","Fingerprint matches signature"],
    noMatch: ["La huella no coincide con ningún certificado de firma.","No signing certificate matches this fingerprint."],
    timestampVerified: ["Integridad del sello de tiempo verificada","Timestamp integrity verified"],
    timestampInvalid: ["Sello de tiempo no válido","Invalid timestamp"],
    timestampUnknown: ["Sello de tiempo sin verificar","Timestamp not verified"],
    checkArchive: ["Comprobar archivo firmado","Check signed archive"],
    archiveHint: ["Usa una raíz de confianza independiente. Comprobación local de evidencias, sin certificación PAdES-LTA.",
        "Choose an independently trusted root. Local evidence check only. No PAdES-LTA certification."],
    rootCert: ["Raíz de confianza (DER)","Trusted root (DER)"],
    verifyTime: ["Fecha UTC (por defecto, ahora)","UTC time (defaults to now)"],
    archiveVerified: ["Evidencias verificadas","Evidence verified"],
    archiveFailed: ["Validación fallida","Validation failed"],
    indeterminateArchive: ["Resultado indeterminado","Indeterminate"],
    archiveStamps: ["Sellos de documento","Document timestamps"],
    archiveProofs: ["Pruebas verificadas","Verified proofs"],
    signature: ["Firma del PDF original","Original PDF signature"],
    verified: ["Integridad verificada · archivo completo","Integrity verified · full file"],
    partial: ["Integridad verificada · hay bytes posteriores sin cubrir","Integrity verified · later bytes are outside the signature"],
    invalidSignature: ["Firma o contenido no válido","Invalid signature or content"],
    unchecked: ["Comprobación no disponible","Verification unavailable"],
    noTrust: ["Identidad del firmante sin verificar.","Signer identity has not been verified."],
    fields: ["Formulario PDF","PDF form"],
    previewFields: ["Solo vista previa. Los cambios se reflejan en el PNG. No se puede guardar una revisión de un PDF firmado o con campos XFA sin vincular.",
        "Preview only. Changes appear in the PNG. Saving a revision of a signed document or an unbound XFA form is unavailable."],
    fieldSave: ["Guardar copia PDF","Save PDF copy"],
    fieldSaveError: ["No se pudo guardar la copia. Comprueba las firmas, los valores y los vínculos XFA.",
        "Could not save this copy. Check signatures, values and XFA data bindings."],
    fieldNote: ["Aplica los cambios para ver el PNG o guarda una copia del formulario. La copia conserva los valores anteriores en el historial del PDF. No la uses para ocultar datos.",
        "Apply changes to preview the PNG or save a form copy. The PDF copy retains previous values in its history. Do not use it to redact information."],
    calculated: ["Calculado al aplicar los cambios","Calculated when changes are applied"],
    validationFailed: ["El valor no cumple la regla de validación.","The value failed validation."],
    unresolved: ["No se pudo calcular. La vista previa conserva el valor original.","Could not calculate. The preview retains the original value."],
    fieldApply: ["Aplicar cambios","Apply changes"],
    fieldError: ["No se pudieron aplicar los valores del formulario.","Could not apply the form values."],
    local: ["Procesamiento local", "Processed locally"],
    theme: ["Cambiar tema", "Change theme"],
    sample: ["Abrir ejemplo", "Load sample"],
    drop: ["Arrastra documentos o un PDF u Office con sus fuentes TTF o TTC", "Drop documents or one PDF or Office file with its TTF or TTC fonts"],
    original: ["Sin editar", "Before edits"], openSource: ["Abrir original ↗","Open original ↗"],
    pdfView: ["PDF · C#","PDF · C#"], boxes: ["Áreas","Boxes"],
    block: ["Bloque","Block"], locate: ["Ver en PDF","Show in PDF"],
    findBlocks: ["Buscar en todos los bloques","Search all blocks"],
    prevResults: ["Resultados anteriores","Previous results"], nextResults: ["Más resultados","More results"],
    noResults: ["No hay coincidencias.","No matching blocks."],
    fit: ["Ajustar página completa","Fit entire page"],
    goPage: ["Ir a la página","Go to page"],
    outline: ["Índice","Outline"], goSection: ["Ir a una sección…","Go to a section…"],
    edit: ["Inspeccionar y editar","Inspect and edit"], editShort: ["Editar","Edit"],
    role: ["Función","Role"], keepRole: ["Conservar función","Keep role"], cell: ["Celda","Cell"],
    undo: ["Deshacer","Undo"], up: ["Subir","Move up"], downBlock: ["Bajar","Move down"],
    saveEdit: ["Aplicar cambios","Apply changes"],
    editNote: ["Se actualizan la extracción y las exportaciones. El archivo original se conserva.","Updates extraction and exports. The original file stays unchanged."],
    readOnly: ["Este bloque admite cambios de orden.","This block can be reordered."],
    thumbs: ["Miniaturas","Thumbnails"], continuous: ["Continuo","Continuous"], selectText: ["Seleccionar","Select text"],
    rebuild: ["Comparar","Compare"], savePng: ["Guardar PNG","Save PNG"],
    hd: ["Alta resolución","High resolution"],
    nativeNote: ["El original C# muestra la página antes de editar. Para contrastar con otro visor, usa su PNG.",
        "The C# original shows the page before edits. To compare with another viewer, load its PNG."],
    applyAxes: ["Aplicar al PNG","Apply to PNG"], resetAxes: ["Restablecer ejes","Reset axes"],
    axisWeight: ["Peso","Weight"], axisWidth: ["Ancho","Width"], axisSize: ["Tamaño óptico","Optical size"],
    axisItalic: ["Cursiva","Italic"], axisSlant: ["Inclinación","Slant"],
    superimpose: ["Superponer","Overlay"],
    reveal: ["Porcentaje visible de referencia","Visible percentage of reference"],
    embeddedWords: ["Palabras con contornos de fuente","Words with font outlines"],
    fallbackFont: ["Se usa Roboto para el resto.","Roboto is used for the rest."],
    renderError: ["No se pudo reconstruir la página.","Could not reconstruct this page."],
    batchZip: ["Convertir a ZIP","Convert to ZIP"], zipImages: ["Todas las imágenes","All images"],
    batchLimit: ["Elige hasta 250 archivos.","Choose up to 250 files."],
    vocabulary: ["Vocabulario BPE","BPE vocabulary"],
    ranksError: ["Elige un archivo de tokens Base64 y rangos de hasta 12 MiB.","Choose a Base64 token and rank file up to 12 MiB."],
    structure: ["Estructura PDF","PDF structure"],
    bookmarks: ["Marcadores","Bookmarks"], headings: ["Títulos","Headings"],
    limitedOutline: ["Se muestran hasta 1000 entradas por grupo.","Showing up to 1000 entries per group."],
    typePage: ["Número de página. Intro para ir y Esc para cancelar.","Page number. Enter to go and Escape to cancel."],
    limitedAreas: ["Se muestran hasta 500 áreas por página. Usa la búsqueda para localizar otras.","Showing up to 500 areas per page. Search to locate others."],
    inspectError: ["No se pudo consultar el documento.","Could not inspect this document."],
    extracted: ["Extracción","Extracted"], expand: ["Ampliar","Expand"],
    viewerError: ["El visor no pudo mostrar esta página.","Could not render this page."],
    benchmark: ["Pruebas y lotes","Benchmarks & batches"], format: ["Formato de exportación","Export format"],
    export: ["Exportar","Export"], embedded: ["Markdown con imágenes","Markdown with images"],
    previous: ["Anterior","Previous"], next: ["Siguiente","Next"], changes: ["Descargar diferencias","Download differences"],
    mode: ["Estrategia","Strategy"], wordsMode: ["Palabras","Words"], hybrid: ["Híbrida","Hybrid"], bytes: ["Tokens UTF-8","UTF-8 tokens"],
    file: ["Archivo","File"], runs: ["Repeticiones","Repetitions"], measure: ["Medir archivo","Measure file"],
    batch: ["Abrir lote","Open batch"], suite: ["Suite de paridad","Parity suite"], stop: ["Detener","Stop"],
    equal: ["Sí","Yes"], unequal: ["No","No"], heap: ["Memoria C# (MiB)","C# heap (MiB)"], match: ["Coincide","Match"],
    historyCsv: ["Descargar CSV","Download CSV"], clear: ["Borrar historial","Clear history"],
    finished: ["Pruebas completadas","Tests completed"], stopped: ["Detenido","Stopped"],
    benchNote: ["Una ronda de calentamiento y tiempos en ms alternando el orden de los motores. Se compara todo el Markdown salvo saltos de línea. La memoria es el máximo observado del montón administrado después de cada conversión. El historial conserva hasta 500 resultados en esta pestaña.",
        "One warm-up round followed by timings in ms with alternating engine order. Full Markdown comparison except line endings. Memory is the highest observed managed heap after conversion. History keeps up to 500 results in this tab."],
    exportError: ["No se pudo exportar. Para imágenes no compatibles con Dnet.Image, descarga el original.","Export failed. Download the original for images unsupported by Dnet.Image."],
    picture: ["Imagen","Picture"], figcaption: ["Leyenda","Caption"], formula: ["Fórmula","Formula"],
    blockquote: ["Cita","Quote"], aside: ["Nota","Note"], header: ["Encabezado","Header"], footer: ["Pie","Footer"],
    release: ["Suelta el documento aquí", "Drop your document here"],
    open: ["Abrir archivo", "Open file"],
    compare: ["Comparar con Rust", "Compare with Rust"],
    comparison: ["Comparación de Markdown", "Markdown comparison"],
    comparing: ["Cargando docling.rs y convirtiendo el archivo localmente…", "Loading docling.rs and converting locally…"],
    close: ["Cerrar", "Close"],
    different: ["Primera diferencia en la línea ", "First difference on line "],
    same: ["Markdown idéntico", "Identical Markdown"],
    lineEndings: ["Coinciden salvo los saltos de línea", "Match except for line endings"],
    end: ["[fin del texto]", "[end of text]"],
    refError: ["La referencia de Rust no pudo abrir el archivo o iniciar el motor.", "The Rust reference could not open this file or start the engine."],
    refText: ["docling.rs no detectó una capa de texto en este PDF. Dnet.Docling sí extrajo texto. No se pueden comparar las dos salidas.", "docling.rs did not detect a text layer in this PDF. Dnet.Docling extracted text. There are no two outputs to compare."],
    method: ["Se compara todo el texto. Se resaltan las primeras líneas distintas tras normalizar los saltos de línea y omitir un salto final. Los tiempos miden una conversión por motor, sin la carga inicial. Descarga los archivos para ver la salida íntegra.",
        "The full texts are compared. The first differing lines are highlighted after normalizing line endings and removing one final newline. Times measure one conversion per engine, excluding startup. Download both files for the complete outputs."],
    preview: ["Vista previa", "Preview"],
    less: ["Reducir", "Zoom out"],
    more: ["Ampliar", "Zoom in"],
    reset: ["Restablecer zoom", "Reset zoom"],
    views: ["Resultado de la conversión", "Conversion output"],
    blocks: ["Bloques", "Blocks"],
    chunks: ["Fragmentos", "Chunks"],
    copy: ["Copiar", "Copy"],
    download: ["Descargar", "Download"],
    words: ["Máx. unidades", "Max units"],
    overlap: ["Solapamiento", "Overlap"],
    apply: ["Aplicar", "Apply"],
    example: ["Documento de ejemplo", "Sample document"],
    ready: ["Conversión completada", "Conversion complete"],
    busy: ["Procesando…", "Processing…"],
    protectedPdf: ["PDF protegido", "Protected PDF"],
    viewOnly: ["Solo lectura", "View only"],
    passwordRequired: ["Abre este PDF por separado para introducir la contraseña.", "Open this PDF separately to enter its password."],
    pdfPassword: ["Contraseña del PDF", "PDF password"],
    enterPassword: ["Introducir contraseña", "Enter password"],
    unlockPdf: ["Abrir PDF", "Open PDF"],
    cancelPassword: ["Cancelar", "Cancel"],
    passwordNote: ["La contraseña se usa localmente. Si el PDF se abre sin contraseña, deja el campo vacío. Los archivos exportados no estarán cifrados.",
        "The password is used locally. Leave it blank if the PDF opens without a password. Exported files will be unencrypted."],
    wrongPassword: ["Contraseña incorrecta. Vuelve a intentarlo.", "Incorrect password. Try again."],
    restrictedPdf: ["Este PDF no permite extraer el contenido con esta contraseña. Abre el original en el navegador para verlo.", "This PDF does not allow extraction with this password. Open the original in your browser to view it."],
    copied: ["Copiado al portapapeles", "Copied to clipboard"],
    clipboard: ["No se pudo copiar. Usa la descarga.", "Copy failed. Use download instead."],
    limit: ["Demasiados fragmentos. Aumenta el tamaño o reduce el solapamiento.", "Too many chunks. Increase size or decrease overlap."],
    range: ["El solapamiento debe ser menor que el máximo de palabras.", "Overlap must be smaller than the word limit."],
    empty: ["No hay texto que mostrar.", "No text to display."],
    scan: ["No hay texto extraíble en este PDF. El lector no incluye OCR.", "No extractable text in this PDF. OCR is unavailable."],
    unsupported: ["Formato o característica incompatible.", "Unsupported format or feature."],
    invalid: ["No se pudo leer el documento. Comprueba el formato del archivo.", "Could not read the document. Check the file format."],
    failed: ["Error de conversión", "Conversion failed"],
    startup: ["No se pudo ejecutar NetWasm. Vuelve a abrir el documento.", "NetWasm could not run. Reopen the document."],
    csvText: ["fórmulas como texto", "formulas as text"],
    large: ["El tamaño máximo es de 64 MiB.", "The file size limit is 64 MiB."],
    limited: ["Vista parcial. El Markdown completo está disponible para descargar.", "Partial view. Download Markdown for the full text."],
    p: ["Párrafo", "Paragraph"], li: ["Elemento de lista", "List item"], pre: ["Código", "Code"],
    table: ["Tabla", "Table"],
    heading: ["Título", "Heading"], page: ["Página", "Page"], chunk: ["Fragmento", "Chunk"]
};
const engineUrl = new URL("worker.mjs", import.meta.url).href;
const referenceUrl = new URL("reference-worker.mjs", import.meta.url).href;
const benchmarkUrl = new URL("benchmark-worker.mjs", import.meta.url).href;
const policy = globalThis.trustedTypes?.createPolicy("dnet-doc-lab-worker", {
    createScriptURL(url) {
        if (![engineUrl,referenceUrl,benchmarkUrl].includes(url)) throw new TypeError("Unexpected worker URL.");
        return url;
    }
});
const trustedUrl = url => policy?.createScriptURL(url) ?? url;
let worker, file, sample, result, error, busy, zoom = 100, view = "markdown";
let language = new URL(location.href).searchParams.get("lang") === "en" ? "en" : "es";
const t = key => labels[key][language === "en" ? 1 : 0];
const send = data => worker.postMessage(data);
const pdf = pdfPreview(t, send, pickBlock, updateSelection, save);
let splitSettings, lastEdit, protectedPdf = false;
const editor = blockEditor(t,send,edit => {
    if (busy) return;
    resetSearch();
    busy = true;
    error = null;
    status();
    send({edit,...splitSettings});
});
let found, timer, request = 0, searching = false, selectedHeading;
const element = (tag, text, className = "") => {
    const node = document.createElement(tag);
    node.textContent = text;
    node.className = className;
    return node;
};

const fieldDialog = $("field-dialog");
$("pdf-fields").onclick = () => {
    const previewOnly = (result.hasXfa && !result.boundXfa) || result.signatures?.length > 0;
    $("field-save").hidden = previewOnly;
    $("field-note").textContent = t(previewOnly ? "previewFields" : "fieldNote");
    const list = $("field-list");
    removeChoices(list);
    list.replaceChildren();
    for (const [index,field] of result.fields.entries()) {
        const label = element("label",field.name);
        if (["calculated","unresolved","validationFailed"].includes(field.kind)) {
            label.append(element("output",field.value),element("small",t(field.kind)));
            list.append(label);
            continue;
        }
        const choose = field.kind === "choice" || field.kind === "radio";
        const input = document.createElement(choose ? "span" : field.kind === "multiline" ? "textarea" : "input");
        label.append(input);
        list.append(label);
        if (choose) {
            input.id = "pdf-choice-" + index;
            input.className = "lab-select";
            const rows = [...field.options];
            if (!rows.some(([value]) => value === field.value)) rows.push([field.value,field.value]);
            setChoices(input,field.name,rows,field.value);
        } else if (field.kind === "checkbox") {
            input.type = "checkbox";
            input.checked = field.value !== "Off";
        } else {
            input.value = field.value;
            input.maxLength = field.max > 0 && field.max < 4096 ? Math.min(4096,field.max*2) : 4096;
        }
    }
    fieldDialog.showModal();
};
fieldDialog.addEventListener("close", () => {
    if (fieldDialog.open) return;
    removeChoices($("field-list"));
    $("field-list").replaceChildren();
});
$("field-cancel").onclick = () => fieldDialog.close();
$("field-editor").onsubmit = event => {
    event.preventDefault();
    if (busy) return;
    const values = Object.create(null);
    const controls = $("field-list").querySelectorAll("input,textarea,.lab-select");
    result.fields.filter(f => !["calculated","unresolved","validationFailed"].includes(f.kind)).forEach((field,i) => {
        const input = controls[i];
        const value = input.type === "checkbox" ? input.checked ? field.options.find(([key]) => key !== "Off")[0] : "Off" : input.value;
        if (value !== field.value || field.name in appliedFields) values[field.name] = value;
    });
    fieldDialog.close();
    removeChoices($("field-list"));
    $("field-list").replaceChildren();
    if (event.submitter === $("field-save")) {
        busy = true;
        error = null;
        status();
        send({file,export:{format:"form",values}});
        return;
    }
    resetSearch();
    busy = true;
    error = null;
    pendingFields = values;
    status();
    send({file,fields:values,...splitSettings});
};
let appliedFields = Object.create(null), pendingFields;

function translate() {
    root.lang = language;
    selectLanguage(language);
    setChoices($("lang"),"Idioma / Language",[["es","ES"],["en","EN"]],language);
    setChoices($("runs"),t("runs"),["1","5","10","20"].map(n => [n,n]),$("runs").value ?? "5");
    setModes($("mode").value);
    setSignatures();
    if (!result) setChoices($("format"),t("format"),[]);
    document.querySelectorAll("[data-i]").forEach(node => node.textContent = t(node.dataset.i));
    document.querySelectorAll("[data-label]").forEach(node => {
        node.title = t(node.dataset.label);
        node.setAttribute("aria-label", node.title);
    });
    $("find-blocks").placeholder = t("findBlocks");
    $("doc-search").placeholder = t("docSearch");
    renderOutline();
    if (result) { renderPaper(); formats(); }
    renderOutput();
    status();
}

let archiveId = 0;
function resetArchive() {
    archiveId++;
    $("archive-result").textContent = "";
    $("archive-run").disabled = false;
}
$("archive-check").oninput = resetArchive;
$("archive-check").onsubmit = event => {
    event.preventDefault();
    const root = $("archive-root").files[0];
    const time = $("archive-time").value;
    if (!root || !file || busy) return;
    $("archive-result").textContent = t("busy");
    $("archive-run").disabled = true;
    send({archive:{id:++archiveId,original:file,name:$("archive-name").value,root,
        seconds:Math.floor((time ? Date.parse(time+"Z") : Date.now())/1000)}});
};

function compareFingerprint() {
    const pin = $("certificate-pin").value.trim().toLowerCase();
    const valid = /^(?:[a-f0-9]{64}|(?:[a-f0-9]{2}:){31}[a-f0-9]{2})$/.test(pin);
    const matches = (result?.signatures ?? []).flatMap(([,hash],i) =>
        valid && hash === pin.replaceAll(":","") ? [i+1] : []);
    $("pin-match").textContent = !pin ? "" : !valid ? t("invalidFingerprint") :
        matches.length ? t("fingerprintMatch")+" "+matches.join(", ") : t("noMatch");
}

$("certificate-pin").addEventListener("input",compareFingerprint);

function layout(value) {
    $("workspace").dataset.layout = value;
    $("preview").hidden = value === "output";
    $("output-pane").hidden = value === "preview";
    for (const button of $("layout").querySelectorAll("button"))
        button.setAttribute("aria-pressed", String(value === button.dataset.layout));
}
for (const button of $("layout").querySelectorAll("button"))
    button.onclick = () => layout(button.dataset.layout);

// Serialize only counters and recognized warning codes. A model may carry imported metadata.
function report() {
    return {
        inputBytes:file.size, elapsedMs:result.elapsed, managedBytes:result.memory,
        pages:result.pageCount || null, tables:result.tables.length, images:result.images.length,
        blocks:result.blocks.count, chunks:result.chunks?.count ?? null, markdownCodeUnits:result.markdown.length,
        chunking:result.chunks?.settings ?? null,
        phases:result.chunks ? [...result.phases,result.chunks.measurement] : result.phases,
        warnings:result.warnings.filter(code => Object.hasOwn(labels,"issue-"+code)),
        warningCount:result.warnings.length
    };
}

$("show-report").onclick = () => {
    const data = report();
    const number = value => value == null ? "—" : value.toLocaleString(language,{maximumFractionDigits:2});
    const bytes = value => value < 1024 ? number(value)+" B" : value < 1048576
        ? number(value/1024)+" KiB" : number(value/1048576)+" MiB";
    const metrics = [
        ["inputSize",bytes(data.inputBytes)], ["elapsed",number(data.elapsedMs)+" ms"], ["managed",bytes(data.managedBytes)],
        ["pageTotal",number(data.pages)], ["tableTotal",number(data.tables)], ["imageTotal",number(data.images)],
        ["blocks",number(data.blocks)], ["chunks",number(data.chunks)], ["textSize",number(data.markdownCodeUnits)]
    ];
    $("metrics").replaceChildren(...metrics.map(([key,value]) => {
        const group = element("div");
        group.append(element("dt",t(key)),element("dd",value));
        return group;
    }));
    const longest = Math.max(...data.phases.map(p => p.elapsedMs),0.001);
    const body = $("phase-monitor").tBodies[0];
    body.replaceChildren();
    for (const point of data.phases) {
        const row = body.insertRow(), title = element("th",t(point.phase));
        title.scope = "row";
        row.append(title);
        const duration = row.insertCell();
        duration.textContent = number(point.elapsedMs)+" ms";
        duration.style.setProperty("--portion",(100*point.elapsedMs/longest)+"%");
        row.insertCell().textContent = bytes(point.managedBytes);
    }
    const warnings = data.warnings.map(code => element("li",t("issue-"+code)));
    if (!data.warningCount) warnings.push(element("li",t("noneReported")));
    else if (data.warningCount > warnings.length)
        warnings.push(element("li",t("otherWarnings")+" · "+(data.warningCount-warnings.length)));
    $("report-warnings").replaceChildren(...warnings);
    $("report").showModal();
};
$("save-report").onclick = () => save(JSON.stringify(report(),null,2),".report.json","docling");

function monitor(elapsed,bytes,phase) {
    $("time").hidden = false;
    const number = value => value.toLocaleString(language,{maximumFractionDigits:2});
    $("time").lastElementChild.textContent = (phase ? t(phase)+" · " : "")+number(elapsed)+" ms · "+number(bytes/1048576)+" MiB";
}

function status() {
    $("show-report").disabled = busy || !result;
    $("back-output").disabled = busy || !(view === "markdown" ? markdownHistory.length : chunkHistory.length);
    $("next-output").disabled = busy || (view === "markdown" ? !nextMarkdown :
        !result?.chunks || result.chunks.start + result.chunks.rows.length >= result.chunks.count);
    $("export").disabled = $("compare-office").disabled = busy || !result;
    $("compare-office").hidden = !result || !$("format").value?.startsWith("page:");
    disableChoices($("format"),busy || !result);
    const signatures = result?.signatures ?? [];
    $("signatures").hidden = signatures.length === 0;
    $("signatures").textContent = signatures.length ? signatures.map(([value,,stamp,utc],i) => {
        const label = t("signature")+" "+(i+1)+" · "+t(value === "invalid" ? "invalidSignature" : value);
        if (!stamp) return label;
        return label+" · "+(stamp === "verified" ? t("timestampVerified")+" · "+utc :
            t(stamp === "invalid" ? "timestampInvalid" : "timestampUnknown"));
    }).join(" / ")+" · "+t("noTrust") : "";
    const hashes = signatures.flatMap(([,hash],i) => hash ? [t("signature")+" "+(i+1)+" · "+hash] : []);
    $("archive").hidden = !result?.signatureNames?.length;
    $("certificate-check").hidden = !hashes.length;
    $("fingerprints").textContent = hashes.join("\n");
    compareFingerprint();
    const issues = (result?.warnings ?? []).map(code=>"issue-"+code).filter(key=>Object.hasOwn(labels,key));
    $("compatibility").hidden = !issues.length;
    $("compatibility").textContent = issues.map(t).join(" ");
    $("xfa-warning").hidden = !result?.fields?.some(field => field.kind === "unresolved");
    $("pdf-fields").hidden = !result?.fields?.length || protectedPdf;
    $("pdf-fields").disabled = busy;
    $("workspace").setAttribute("aria-busy", String(busy));
    $("state").textContent = t(busy ? "busy" : result ? "ready" : "failed");
    $("error").hidden = !error;
    $("error").textContent = error ? t(error) : "";
    const chunkCount = result?.chunks?.count ?? 0;
    $("stats").textContent = result ? result.blocks.count + " " + t(result.blocks.count === 1 ? "block" : "blocks").toLowerCase() +
        "  ·  " + chunkCount + " " + t(chunkCount === 1 ? "chunk" : "chunks").toLowerCase() : "";
    $("time").hidden = !result;
    if (result) monitor(result.elapsed,result.memory);
    $("name").textContent = file?.name ?? (sample ? "teide.md" : "");
    $("details").textContent = [sample ? t("example") : file?.name.split(".").pop().toUpperCase(),
        file && (file.size < 1024 ? file.size + " B" : (file.size / 1024).toFixed(1) + " KiB")].filter(Boolean).join(" · ");
    $("sample").hidden = sample && !error;
    $("stop-load").hidden = !busy || !!result;
    const filtered = view === "blocks" && found?.query;
    const unavailable = busy || !result || (view === "blocks" && searching);
    const partial = filtered ? !found.total || found.total !== found.rows.length || found.rows.some(row => row.truncated)
        : view !== "markdown" && (!result?.[view] || result[view].limited);
    $("copy").disabled = unavailable || partial;
    $("download").disabled = unavailable || (view === "chunks" ? !result?.chunks : partial);
    $("settings").querySelector("button").disabled = busy || !result;
    $("compare").disabled = busy || !result || protectedPdf;
    $("retry-password").hidden = !protectedPdf || busy || !!result;
    if (protectedPdf && !busy && !result && !error) $("state").textContent = t("protectedPdf");
    if (error === "restrictedPdf") $("state").textContent = t("viewOnly");
    $("undo").hidden = !result?.canUndo;
    $("undo").disabled = busy;
}

function setModes(value = "words") {
    setChoices($("mode"),t("mode"),[
        ["words",t("wordsMode")],["hybrid",t("hybrid")],["bytes",t("bytes")],
        ["bpe","BPE"],["cl100k","cl100k_base"],["o200k","o200k_base"]
    ],value);
}

function setSignatures() {
    const rows = (result?.signatureNames ?? []).map(name => [name,name]);
    const current = $("archive-name").value;
    setChoices($("archive-name"),t("signature"),rows,rows.some(([name]) => name === current) ? current : undefined);
}

function renderOutline() {
    const list = $("outline"), data = result?.outline;
    const rows = [];
    if (data) for (const key of ["bookmarks","headings","structure"]) {
        if (key === "bookmarks" && !pdf.active) continue;
        data[key].forEach(({title,level,page},i) => {
            const indent = "　".repeat(Math.min(6,level-1));
            const suffix = page ? " · " + t("page") + " " + page : "";
            rows.push([key + "-" + i, indent + title + suffix, t(key)]);
        });
    }
    setChoices(list,t("outline"),rows,"",t("goSection"));
    $("outline-bar").hidden = !rows.length;
    $("outline-limit").hidden = !data?.limited;
}

$("outline").onchange = event => {
    const [key,i] = event.target.value.split("-");
    if (!key) return;
    const entry = result.outline[key][i];
    if (key === "bookmarks") return pdf.goToBookmark(entry);
    if (pdf.active && entry.page) {
        pdf.locate(entry.page,entry.block);
        updateSelection();
        return;
    }
    selectedHeading = entry.block;
    const paper = $("paper");
    paper.querySelector(".current")?.classList.remove("current");
    const heading = paper.querySelector('[data-heading="' + entry.block + '"]');
    if (heading) {
        heading.classList.add("current");
        const bed = paper.parentElement;
        bed.scrollTop += heading.getBoundingClientRect().top - bed.getBoundingClientRect().top - 16;
    }
    pickBlock(entry.block);
};

function barChart(rows) {
    // The accessible source table follows the preview. Keep missing values blank.
    if (rows.length < 2 || rows.length > 33 || rows[0].length > 9) return null;
    const series = rows.slice(1).map(row => row.slice(1).map(value => value.trim() ? Number(value) : NaN));
    const numbers = series.flat().filter(Number.isFinite);
    const min = Math.min(0,...numbers), max = Math.max(0,...numbers);
    if (min === max || !Number.isFinite(max-min)) return null;
    const canvas = element("canvas","","chart-preview");
    canvas.setAttribute("aria-hidden","true");
    const step = Math.max(36,series[0].length*14+12);
    canvas.width = 1240;
    canvas.height = (step*series.length+42)*2;
    const g = canvas.getContext("2d");
    g.scale(2,2);
    g.font = "12px system-ui";
    const x = n => 126+((n-min)/(max-min))*456;
    const colors = ["#126aab","#d57826","#008276","#8654af","#a63855","#515c83","#52702d","#865033"];
    g.fillStyle = "#fff";
    g.fillRect(0,0,canvas.width,canvas.height);
    series.forEach((values,i) => {
        const y = 35+step*i;
        g.fillStyle = "#233344";
        g.fillText(rows[i+1][0],10,y+12,110);
        values.forEach((value,j) => {
            if (!Number.isFinite(value)) return;
            g.fillStyle = colors[j];
            g.fillRect(x(0),y+j*14,x(value)-x(0),11);
        });
    });
    rows[0].slice(1).forEach((label,i) => {
        g.fillStyle = colors[i];
        g.fillText(label,12+i*600/series[0].length,20,590/series[0].length);
    });
    return canvas;
}

function renderPaper() {
    const paper = $("paper");
    paper.replaceChildren();
    let list, previousPage;
    for (const [index,{ kind, text, page, cells, image, alt, chart }] of result.blocks.rows.entries()) {
        if (page && page !== previousPage) {
            paper.append(element("p", t("page") + " " + page, "folio"));
            list = null;
        }
        previousPage = page;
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
        if (/^h[1-6]$/.test(kind)) {
            const heading = element(kind,text);
            heading.dataset.heading = index;
            heading.classList.toggle("current",index === selectedHeading);
            paper.append(heading);
        } else if (kind === "table") {
            // Avoid building thousands of DOM nodes for unusually large tables.
            if (!cells || cells.reduce((n, row) => n + row.length, 0) > 2000) {
                paper.append(element("pre", text));
                continue;
            }
            if (chart) {
                const preview = barChart(cells);
                if (preview) paper.append(preview);
            }
            const scroll = element("div", "", "table-scroll");
            const table = document.createElement("table");
            cells.forEach((row, i) => {
                const tr = table.insertRow();
                for (const cell of row) tr.append(element(i ? "td" : "th", cell));
            });
            scroll.append(table);
            paper.append(scroll);
        } else if (kind === "picture" && result.previews[image]) {
            const img = new Image();
            img.alt = alt;
            img.loading = "lazy";
            img.src = result.previews[image];
            paper.append(img);
        } else if (sample && text === "![El Teide al anochecer](teide.svg)") {
            const img = new Image();
            img.alt = "El Teide al anochecer";
            img.src = "teide.svg";
            paper.append(img);
        } else if (kind === "p" && /^\*[^*\n]+\*$/.test(text)) {
            paper.append(element("p", text.slice(1, -1), "subtitle"));
        } else paper.append(element(kind === "picture" || kind === "formula" ? "p" : kind, text));
    }
    if (result.blocks.limited) paper.append(element("p", t("limited")));
}

function browse(start = 0, { delay = 0, reveal = null, backwards = false } = {}) {
    clearTimeout(timer);
    const query = $("find-blocks").value.trim();
    const id = ++request;
    searching = true;
    $("earlier").disabled = $("later").disabled = true;
    $("found-count").textContent = "…";
    status();
    timer = setTimeout(() => {
        worker.postMessage({browse:{query,start,request:id,reveal,backwards}});
    },delay);
}

function resetSearch() {
    pdf.search("");
    clearTimeout(timer);
    pdf.clearHit();
    request++;
    searching = false;
    found = null;
    $("find-blocks").value = "";
}

$("find-blocks").oninput = () => {
    if (!$("find-blocks").value.trim()) {
        resetSearch();
        renderOutput();
        status();
    } else browse(0,{delay:160});
};
$("earlier").onclick = () => browse(found.start,{backwards:true});
$("later").onclick = () => {
    const start = found?.start ?? 0;
    browse(start + (found ?? result.blocks).rows.length);
};

function updateSelection(reveal = false) {
    const target = $("result");
    for (const item of target.querySelectorAll("[data-block]")) {
        const selected = Number(item.dataset.block) === (pdf.active ? pdf.selection : selectedHeading ?? lastEdit);
        item.classList.toggle("selected",selected);
        if (selected && reveal) {
            const button = item.querySelector(".locate");
            button?.focus({preventScroll:true});
            item.scrollIntoView({block:"nearest"});
        }
    }
}

function pickBlock(index) {
    if ($("output-pane").hidden) layout("both");
    view = "blocks";
    if (searching || !(found ?? result.blocks).rows.some((row,i) => (row.index ?? i) === index)) {
        resetSearch();
        if (index >= result.blocks.rows.length) {
            browse(index,{reveal:index});
        }
    }
    renderOutput();
    status();
    updateSelection(true);
}

let markdownCursor, nextMarkdown;
const markdownHistory = [], chunkHistory = [];
function resetPages() {
    markdownHistory.length = chunkHistory.length = 0;
    markdownCursor = {offset:0,line:1};
    nextMarkdown = null;
}

function changePage(forward) {
    if (busy || !result) return;
    if (view === "markdown") {
        if (forward) {
            markdownHistory.push(markdownCursor);
            markdownCursor = nextMarkdown;
        } else markdownCursor = markdownHistory.pop();
        renderOutput();
        status();
    } else if (view === "chunks") {
        const page = result.chunks;
        busy = true;
        error = null;
        status();
        send({chunkStart: forward ? page.start+page.rows.length : chunkHistory.at(-1)});
    }
}
$("back-output").onclick = () => changePage(false);
$("next-output").onclick = () => changePage(true);

function renderOutput() {
    const target = $("result");
    target.replaceChildren();
    target.scrollTop = 0;
    for (const button of document.querySelectorAll("[data-view]"))
        button.setAttribute("aria-pressed", String(button.dataset.view === view));
    $("settings").hidden = view !== "chunks";
    $("block-tools").hidden = view !== "blocks" || !result;
    $("output-pages").hidden = true;
    if (!result) return;
    if (view === "markdown") {
        const {lines,first,last,next} = markdownPage(result.markdown,markdownCursor);
        nextMarkdown = next;
        target.style.setProperty("--gutter",Math.max(3,String(last).length)+"ch");
        if (next || markdownHistory.length) {
            $("output-pages").hidden = false;
            const progress = next ? Math.floor(100*next.offset/result.markdown.length) : 100;
            $("output-range").textContent = t("lines")+" "+first+"–"+last+" · "+progress+"%";
        }
        lines.forEach((line, i) => {
            const style = /^#{1,6}\s/.test(line) ? "heading" : line.startsWith("![") ? "link" : line.startsWith("*") ? "em" : "";
            const row = element("div", "", "line " + style);
            row.dataset.line = first + i;
            row.append(element("span", line));
            target.append(row);
        });
        return;
    }
    const data = view === "blocks" && found ? found : result[view];
    if (view === "blocks") {
        const start = data.start ?? 0, total = data.total ?? data.count, end = start+data.rows.length;
        $("earlier").disabled = searching || !start;
        $("later").disabled = searching || end >= total;
        $("found-count").textContent = searching ? "…" : total > data.rows.length ? (start+1)+"–"+end+" / "+total : total;
    }
    if (view === "chunks" && data && data.count > data.rows.length) {
        $("output-pages").hidden = false;
        $("output-range").textContent = t("chunks")+" "+(data.start+1)+"–"+(data.start+data.rows.length)+" / "+data.count;
    }
    if (!data?.rows.length) return target.append(element("p", t(data?.query ? "noResults" : "empty")));
    data.rows.forEach((row,position) => {
        const {text, kind, page, section, id, firstBlock, lastBlock, units} = row;
        const index = row.index ?? (data.start ?? 0) + position;
        const item = element("div", "", "item");
        const label = kind ? (/^h[1-6]$/.test(kind) ? t("heading") + " " + kind[1] : t(kind)) : t("chunk");
        const title = [String(index + 1).padStart(2, "0"), label, section, page && t("page") + " " + page];
        if (id) title.push(t("blocks") + " " + (firstBlock+1) + "–" + (lastBlock+1), units + " " +
            (data.mode === "o200k" ? "o200k_base" : data.mode === "cl100k" ? "cl100k_base" : data.mode === "bpe" ? "BPE" : t(data.mode === "bytes" ? "bytes" : "wordsMode")), id);
        const head = element("div", "", "item-head");
        head.append(element("span",title.filter(Boolean).join("  ·  ")));
        const first = kind ? index : firstBlock;
        if (kind) {
            item.dataset.block = index;
            const edit = element("button",t("editShort"),"edit");
            edit.setAttribute("aria-haspopup","dialog");
            edit.onclick = () => { if (!busy && !searching) editor.open(index,row,result.blocks.count); };
            head.append(edit);
        }
        if (pdf.active && page && first != null && (!kind || row.box)) {
            item.dataset.block = first;
            const button = element("button",t("locate"),"locate");
            button.setAttribute("aria-label",t("locate")+" · "+t("page")+" "+page+" · "+t("block")+" "+(first+1));
            button.onclick = () => {
                if ($("preview").hidden) layout("both");
                pdf.locate(page,first,lastBlock,row.hit);
                updateSelection();
                if (matchMedia("(max-width:860px)").matches) $("preview").scrollIntoView({block:"nearest"});
            };
            head.insertBefore(button,head.querySelector(".edit"));
        }
        const body = element("pre",text);
        if (data.query) {
            const end = row.match+data.query.length;
            body.replaceChildren(text.slice(0,row.match),element("mark",text.slice(row.match,end)),text.slice(end));
        }
        item.append(head,body);
        target.append(item);
    });
    updateSelection();
    if ((view === "blocks" && data.limited) || data.rows.some(row => row.truncated))
        target.append(element("p", t(view === "chunks" ? "clippedChunk" : "limited")));
}

function fail(key) {
    busy = false;
    error = key;
    status();
}

const unlock = $("unlock"), passwordField = $("pdf-password");
function askPassword(rejected) {
    protectedPdf = true;
    busy = false;
    error = null;
    status();
    $("locked-name").textContent = file.name;
    $("password-error").hidden = !rejected;
    passwordField.value = "";
    passwordField.setAttribute("aria-invalid",String(rejected));
    unlock.showModal();
    passwordField.focus();
}
function cancelPassword() {
    passwordField.value = "";
    unlock.close();
    $("retry-password").focus();
}
unlock.oncancel = event => { event.preventDefault(); cancelPassword(); };
$("cancel-unlock").onclick = cancelPassword;
$("retry-password").onclick = () => askPassword(false);
$("unlock-form").onsubmit = event => {
    event.preventDefault();
    const password = passwordField.value;
    passwordField.value = "";
    unlock.close();
    busy = true;
    status();
    pdf.close();
    pdf.open(file);
    send({file,password,...splitSettings});
};

function clearSession() {
    $("certificate-pin").value = "";
    $("certificate-check").open = false;
    $("archive").open = false;
    setChoices($("archive-name"),t("signature"),[]);
    $("archive-check").reset();
    resetArchive();
    fieldDialog.close();
    removeChoices($("field-list"));
    $("field-list").replaceChildren();
    pendingFields = undefined;
    appliedFields = Object.create(null);
    passwordField.value = "";
    unlock.close();
    protectedPdf = false;
    resetSearch();
    $("report").close();
    $("metrics").replaceChildren();
    $("phase-monitor").tBodies[0].replaceChildren();
    $("report-warnings").replaceChildren();
    $("comparison").close();
    $("editor").close();
    lastEdit = undefined;
    pdf.close();
    worker?.terminate();
    worker = undefined;
    scale(100);
    setChoices($("format"),t("format"),[]);
    for (const url of Object.values(result?.previews ?? {})) URL.revokeObjectURL(url);
    result = file = error = null;
    resetPages();
    selectedHeading = undefined;
    renderOutline();
    view = "markdown";
    $("paper").replaceChildren();
    $("paper").parentElement.scrollTop = 0;
    renderOutput();
}

function endSession(key) {
    clearSession();
    fail(key);
}

$("stop-load").onclick = () => endSession("stopped");

async function load(input, fonts = []) {
    clearSession();
    sample = !input;
    file = input;
    busy = true;
    status();
    if (input && !$("file").accept.split(",").some(ext => input.name.toLowerCase().endsWith(ext))) return fail("unsupported");
    if (input?.size > 64 * 1024 * 1024) return fail("large");
    try {
        worker = new Worker(trustedUrl(engineUrl), { type: "module" });
    } catch { return fail("startup"); }
    const current = worker;
    current.onerror = current.onmessageerror = () => { if (worker === current) endSession("startup"); };
    current.onmessage = ({ data }) => {
        if (current !== worker) return;
        if (data.archive) {
            if (data.id !== archiveId) return;
            $("archive-run").disabled = false;
            const [state,reason,stamps,proofs] = data.archive.split("|");
            const label = state === "evidence-verified" ? "archiveVerified" :
                state === "failed" ? "archiveFailed" : "indeterminateArchive";
            $("archive-result").textContent = t(label)+" · "+reason+
                (stamps ? " · "+t("archiveStamps")+" "+stamps+" · "+t("archiveProofs")+" "+proofs : "");
            return;
        }
        if (data.sample) return monitor(data.sample.elapsedMs,data.sample.managedBytes,data.sample.phase);
        if (data.preview) return pdf.previewResult(data);
        if (data.native) return pdf.nativeResult(data);
        if (data.pageText) return pdf.setWords(data.pageText,data.words);
        if (data.inspect != null) return editor.details(data.inspect,data.details);
        if (data.page) return pdf.setPageBoxes(data.page,data.boxes);
        if (data.inspectError) {
            if (data.request != null && data.request !== request) return;
            if (data.request === request) searching = false;
            error = "inspectError";
            if (view === "blocks") renderOutput();
            return status();
        }
        if (data.found) {
            if (data.found.request !== request) return;
            if (error === "inspectError") error = null;
            searching = false;
            found = data.found;
            pdf.search(found.query);
            if (view === "blocks") {
                renderOutput();
                if (found.reveal != null) updateSelection(true);
                else if (found.query && found.total === 1 && found.rows[0].box && pdf.active) {
                    const row = found.rows[0];
                    pdf.locate(row.page,row.index,row.index,row.hit);
                    updateSelection();
                } else if (pdf.selection != null && found.query) {
                    if (!found.rows.some(row => row.index === pdf.selection)) pdf.clearSelection();
                    else pdf.clearHit();
                }
            }
            return status();
        }
        busy = false;
        if (data.chunkPageError) return fail("inspectError");
        if (data.chunkPage) {
            const previous = result.chunks.start;
            if (data.chunkPage.start > previous) chunkHistory.push(previous);
            else chunkHistory.pop();
            Object.assign(result.chunks,data.chunkPage);
            if (view === "chunks") renderOutput();
            return status();
        }
        if (data.fieldError) {
            pendingFields = undefined;
            error = "fieldError";
            return status();
        }
        if (data.applied) {
            appliedFields = pendingFields;
            pendingFields = undefined;
            pdf.close();
            pdf.open(file);
        }
        if (data.error === "passwordRequired" || data.error === "wrongPassword") {
            pdf.close();
            return askPassword(data.error === "wrongPassword");
        }
        if (data.error === "ranksError") return fail(data.error);
        if (data.fieldSaveError) return fail("fieldSaveError");
        if (data.chunkExportLimit) return fail("chunkExportLimit");
        if (data.exportError) return fail("exportError");
        if (data.exported) {
            const { format, index, content } = data.exported;
            const suffix = format === "form" ? "-form.pdf" : format === "image" ? "-" + index + (/\.(png|jpe?g|gif|webp|jp2|j2c)$/i.exec(result.images[index])?.[0] ?? ".bin") :
                format === "page" ? "-page-" + index + ".png" : format === "docling" ? ".docling.md" : format === "embedded" ? ".md" : format === "extended" ? ".dnet.json" : format === "png" ? "-" + index + ".png" : "." + format;
            save(content, suffix);
            return status();
        }
        error = data.error;
        if (error && !data.blocks && !result) pdf.unavailable(error);
        if (data.blocks) {
            for (const url of Object.values(result?.previews ?? {})) URL.revokeObjectURL(url);
            if (data.edited != null) {
                selectedHeading = undefined;
                lastEdit = data.edited;
                pdf.clearSelection();
            }
            resetPages();
            result = data;
            setSignatures();
            for (const key of Object.keys(result.previews)) result.previews[key] = URL.createObjectURL(result.previews[key]);
            formats();
            renderOutline();
            renderPaper();
            pdf.setBlocks(result.blocks,result.pageCount);
        } else if (result) {
            chunkHistory.length = 0;
            result.chunks = data.chunks ?? null;
            formats();
        }
        renderOutput();
        status();
        if (data.edited != null) {
            if (data.edited >= result.blocks.rows.length) browse(data.edited,{reveal:data.edited});
            else updateSelection(true);
        }
    };
    if (!input) {
        try {
            const response = await fetch("teide.md");
            if (!response.ok) throw Error();
            input = new File([await response.blob()], "teide.md");
        } catch {
            if (worker === current) endSession("startup");
            return;
        }
    }
    if (worker !== current) return;
    file = input;
    if (file.name.toLowerCase().endsWith(".pdf")) pdf.open(file);
    $("settings").reset();
    setModes();
    $("ranks-field").hidden = true;
    status();
    splitSettings = { words: $("words").valueAsNumber, overlap: $("overlap").valueAsNumber, mode:"words" };
    current.postMessage({ file,fonts,...splitSettings });
}

$("mode").onchange = () => { $("ranks-field").hidden = !["bpe","cl100k","o200k"].includes($("mode").value); };
$("settings").onsubmit = event => {
    event.preventDefault();
    const words = $("words").valueAsNumber, overlap = $("overlap").valueAsNumber;
    if (overlap >= words) return fail("range");
    const ranks = $("ranks").files[0];
    if (["bpe","cl100k","o200k"].includes($("mode").value) && (!ranks || ranks.size > 12*1024*1024)) return fail("ranksError");
    busy = true;
    error = null;
    status();
    splitSettings = { words, overlap, mode: $("mode").value };
    worker.postMessage({...splitSettings,ranks:["bpe","cl100k","o200k"].includes(splitSettings.mode) ? ranks : undefined});
};
$("pick").onclick = () => $("file").click();
$("file").onchange = event => {
    choose([...event.target.files]);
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
    choose([...event.dataTransfer.files]);
};

for (const button of document.querySelectorAll("[data-view]")) {
    button.onclick = () => {
        view = button.dataset.view;
        renderOutput();
        status();
    };
}
function scale(value) {
    $("sheet").classList.remove("fit");
    $("fit").setAttribute("aria-pressed","false");
    zoom = value;
    pdf.zoom(value);
    $("scale").textContent = value + "%";
    $("paper").style.fontSize = (value * 1.06) + "%";
    $("sheet").style.width = value + "%";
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
    if (view === "blocks" && found?.query)
        return JSON.stringify(found.rows.map(({match,truncated,hit,...row}) => row), null, 2);
    return view === "markdown" ? result.markdown : JSON.stringify(result[view].rows, null, 2);
}
$("copy").onclick = async () => {
    try {
        await navigator.clipboard.writeText(output());
        $("state").textContent = t("copied");
    } catch { fail("clipboard"); }
};
function save(content, suffix, base) {
    const link = document.createElement("a");
    link.download = (base ?? file.name.replace(/\.[^.]+$/, "")) + suffix;
    const type = { ".report.json":"application/json", "-form.pdf":"application/pdf", ".md":"text/markdown", ".docling.md":"text/markdown", ".html":"text/html", ".csv":"text/csv", ".txt":"text/plain", ".json":"application/json" };
    link.href = URL.createObjectURL(new Blob([content], { type: type[suffix] ?? "application/octet-stream" }));
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 30000);
}
$("download").onclick = () => {
    if (view === "chunks" && result.chunks.limited) {
        busy = true;
        error = null;
        status();
        send({export:{format:"chunks.json"}});
    } else save(output(), view === "markdown" ? ".md" : "." + view + ".json");
};
$("compare").onclick = () => compareMarkdown(file, result, trustedUrl(referenceUrl), t, save);
// Guide shortcuts reuse the Lab controls. Never start exports, edits or batch jobs from the guide.
function docAction(id) {
    if (busy) return;
    if (["markdown","blocks","chunks","find-blocks"].includes(id)) {
        if (!result) return;
        const view = id === "find-blocks" ? "blocks" : id;
        return () => {
            if ($("output-pane").hidden) layout("both");
            const tab = document.querySelector('[data-view="'+view+'"]');
            tab.click();
            (id === "find-blocks" ? $(id) : tab).focus();
        };
    }
    const target = $(id);
    if (!target || target.hidden || target.disabled) return;
    if (id === "format") {
        const select = target.querySelector('[role="combobox"]');
        if (result && select) return () => select.focus();
        return;
    }
    if (["show-pdf","show-text","native","thumbs","continuous","original"].includes(id)) {
        if (!pdf.active || !result) return;
        return () => {
            if ($("preview").hidden) layout("both");
            if (id !== "show-text") $("show-pdf").click();
            target.focus();
            if (id !== "show-pdf") target.click();
        };
    }
    return () => { target.focus(); target.click(); };
}

$("doc").onclick = async () => {
    const dialog = $("docs"), notice = dialog.querySelector(".doc-notice");
    notice.textContent = t("busy");
    dialog.showModal();
    try {
        const {showDocs} = await import("./docs.mjs");
        if (dialog.open) await showDocs(dialog,language,docAction);
    } catch { notice.textContent = t("docError"); }
};

const runBatch = benchmark(trustedUrl(benchmarkUrl), t, save, () => protectedPdf || !result ? null : file, trustedUrl(engineUrl));
function choose(files) {
    const fonts = files.filter(f => /\.tt[fc]$/i.test(f.name));
    const documents = files.filter(f => !/\.tt[fc]$/i.test(f.name));
    if (fonts.length) {
        if (documents.length !== 1 || !/\.(pdf|docx|xlsx|pptx)$/i.test(documents[0].name)) return fail("unsupported");
        return load(documents[0],fonts);
    }
    if (files.length === 1) load(files[0]);
    if (files.length > 1) runBatch(files);
}
function formats() {
    const options = [["Docling JSON","json"],["Docling JSON + Dnet","extended"],["HTML","html"],["TXT","txt"],[t("embedded"),"embedded"],["Markdown · Docling","docling"]];
    if (result.chunks?.mode && result.chunks.mode !== "words") options.push(["JSONL · RAG","jsonl"]);
    if (result.images.length) options.push(["ZIP · "+t("zipImages"),"zip"]);
    for (const page of result.officePages ?? []) options.push([t("page") + " " + page + " · PNG","page:" + page]);
    result.tables.forEach((value,i) => options.push(["CSV · " + t("table") + " " + (i+1) + " · " + t("csvText"),"csv:" + value]));
    result.images.forEach((name,i) => {
        options.push([name,"image:" + i]);
        if (!/\.(?:jp2|j2c)$/i.test(name)) options.push(["Dnet.Image PNG · " + name,"png:" + i]);
        else if (result.previews?.[i]) options.push(["JPEG 2000 → PNG · " + name,"png:" + i]);
    });
    const selected = $("format").value;
    setChoices($("format"),t("format"),options.map(([label,value]) => [value,label]),
        options.some(([,value]) => value === selected) ? selected : undefined);
}
$("format").onchange = () => { $("compare-office").hidden = !$("format").value.startsWith("page:"); };
$("compare-office").onclick = () => pdf.comparePage(Number($("format").value.split(":")[1]));
$("export").onclick = () => {
    const [format,index] = $("format").value.split(":");
    busy = true;
    error = null;
    status();
    worker.postMessage({ export: { format, index: Number(index ?? 0) } });
};
translate();
load(null);
