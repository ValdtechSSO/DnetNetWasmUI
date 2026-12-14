// The Spanish labels are also the source strings in index.html and operations.mjs.
// Technical identifiers, preset names and the WASM arguments stay language neutral.
const labels = {
    "Gráficos": "Graphics",
    "Documentación": "Documentation",
    "Licencias": "Licenses", "Descargar": "Download",
    "DnetImageLab · Rust y NetWasm": "DnetImageLab · Rust and NetWasm",
    "Metodología": "Methodology", "Cambiar tema": "Switch theme", "Tema oscuro": "Dark theme",
    "Cargando motores…": "Loading engines…", "Imagen de muestra": "Sample image",
    "Restaurar imagen de muestra": "Restore sample image", "Abrir imagen": "Open image",
    "Función": "Function", "Repeticiones": "Rounds", "Comparar": "Compare", "Comparación": "Comparison",
    "Filtro de redimensionado": "Resize filter", "Gaussiano": "Gaussian", "Vecino más cercano": "Nearest neighbour",
    "Vista de resultados": "Result view", "En paralelo": "Side by side", "Deslizar": "Slider", "Diferencias": "Differences",
    "Descargar resultado de Rust": "Download Rust output", "Descargar resultado de NetWasm": "Download NetWasm output",
    "Resultado de Photon en Rust": "Photon output in Rust", "Resultado de Dnet.Image en NetWasm": "Dnet.Image output in NetWasm",
    "Vista superpuesta": "Overlay", "Posición del separador entre Rust y NetWasm": "Divider position between Rust and NetWasm",
    "Preparando la comparación…": "Preparing comparison…", "Rendimiento": "Performance", "Qué tiempo comparar": "Timing metric",
    "Con transferencias": "With transfers", "Solo operación": "Operation only", "Historial": "History",
    "Exportar CSV": "Export CSV", "Borrar historial": "Clear history", "Imagen": "Image", "Operación": "Operation",
    "Salida": "Output", "Paridad": "Parity", "Resultado": "Outcome", "Cerrar": "Close",
    "Tus imágenes se procesan en este navegador. También puedes arrastrar aquí un archivo PNG, JPEG o WebP.":
        "Your images stay in this browser. You can also drop a PNG, JPEG or WebP file here.",
    "Transformaciones": "Transforms", "Canales": "Channels", "Convoluciones": "Convolutions", "Monocromo": "Monochrome",
    "Efectos": "Effects", "Filtros": "Filters", "Composición y texto": "Compositing and text", "Ruido": "Noise",
    "Navegador y datos": "Browser and data", "Exportación adicional": "Additional encoders",
    "Escala": "Scale", "Columnas": "Columns", "Ángulo": "Angle", "Margen": "Padding", "Ajuste": "Adjustment",
    "Umbral": "Threshold", "Tono": "Hue", "Intensidad": "Intensity", "Radio": "Radius", "Niveles": "Levels",
    "Canal RGBA": "RGBA channel", "Modo": "Mode", "Distancia": "Distance", "Franjas": "Strips", "Bloque": "Block",
    "Filtro": "Filter", "Fuente": "Font size", "Memoria C#": "C# memory", "Formato": "Format", "Calidad": "Quality",
    "Sin ajuste": "No setting", "Parámetro": "Parameter", "Nueva": "New", "Reutilizar": "Reuse",
    "Redimensionar": "Resize", "Remuestrear": "Resample", "Recorte central": "Centre crop", "Recortar en Canvas": "Canvas crop",
    "Redimensionar en Canvas": "Canvas resize", "Reducir por costuras": "Seam carving", "Rotar": "Rotate",
    "Voltear horizontal": "Flip horizontally", "Voltear vertical": "Flip vertically",
    "Inclinación horizontal": "Horizontal shear", "Inclinación vertical": "Vertical shear",
    "Margen uniforme": "Uniform padding", "Margen superior": "Top padding", "Margen inferior": "Bottom padding",
    "Margen izquierdo": "Left padding", "Margen derecho": "Right padding",
    "Modificar canal verde": "Adjust green channel", "Modificar rojo y azul": "Adjust red and blue", "Modificar RGB": "Adjust RGB",
    "Quitar canal azul": "Remove blue channel", "Modificar rojo": "Adjust red", "Quitar rojo": "Remove red",
    "Modificar verde": "Adjust green", "Quitar verde": "Remove green", "Modificar azul": "Adjust blue", "Quitar azul": "Remove blue",
    "Intercambiar rojo y azul": "Swap red and blue", "Invertir colores": "Invert colours", "Tono selectivo": "Selective hue",
    "Reemplazar color": "Replace colour", "Aclarar selección": "Lighten selection", "Saturar selección": "Saturate selection",
    "Desaturar selección": "Desaturate selection", "Gris selectivo": "Selective greyscale",
    "Desenfoque gaussiano": "Gaussian blur", "Desenfoque de caja": "Box blur", "Enfoque": "Sharpen",
    "Reducción de ruido": "Noise reduction", "Detección de bordes": "Edge detection", "Relieve": "Emboss",
    "Identidad": "Identity", "Bordes": "Edges", "Sobel horizontal": "Horizontal Sobel", "Sobel vertical": "Vertical Sobel",
    "Prewitt horizontal": "Horizontal Prewitt", "Líneas horizontales": "Horizontal lines", "Líneas verticales": "Vertical lines",
    "Líneas de 45°": "45° lines", "Líneas de 135°": "135° lines", "Escala de grises": "Greyscale",
    "Gris perceptual": "Perceptual greyscale", "Desaturar": "Desaturate", "Mínimo RGB": "RGB minimum",
    "Máximo RGB": "RGB maximum", "Niveles de gris": "Grey levels", "Gris": "Greyscale", "Rojo": "Red", "Verde": "Green",
    "Azul": "Blue", "Gris por canal": "Channel greyscale", "Corrección gamma": "Gamma correction", "Mezclar con azul": "Mix with blue",
    "Saturar": "Saturate", "Aclarar": "Lighten", "Oscurecer": "Darken", "Desplazar canal verde": "Offset green channel",
    "Desplazar rojo": "Offset red", "Desplazar verde": "Offset green", "Desplazar azul": "Offset blue",
    "Desplazar dos canales": "Offset two channels", "Colores primarios": "Primary colours", "Colorear": "Colourise",
    "Solarizar copia": "Solarise copy", "Contraste": "Contrast", "Brillo": "Brightness", "Aumentar brillo": "Increase brightness",
    "Reducir brillo": "Decrease brightness", "Tinte": "Tint", "Franjas horizontales": "Horizontal strips",
    "Franjas verticales": "Vertical strips", "Franjas horizontales de color": "Coloured horizontal strips",
    "Franjas verticales de color": "Coloured vertical strips", "Óleo": "Oil", "Cristal esmerilado": "Frosted glass",
    "Pixelar": "Pixelate", "Tramado": "Dither", "Semitono": "Halftone", "Solarizar": "Solarise", "Normalizar": "Normalise",
    "Duotono": "Duotone", "Preajuste": "Preset", "Tinte monocromo": "Monochrome tint", "Tinte duotono": "Duotone tint",
    "Lila": "Lilac", "Horizonte": "Horizon", "Violeta": "Violet", "Ocre": "Ochre",
    "Fusión con reflejo": "Blend with reflection", "Marca de agua": "Watermark", "Crear degradado": "Create gradient",
    "Aplicar degradado": "Apply gradient", "Texto": "Text", "Texto con borde": "Outlined text", "Ruido aleatorio": "Random noise",
    "Ruido rosa": "Pink noise", "Mensaje de inicio": "Startup message", "Leer Canvas": "Read Canvas",
    "Escribir Canvas": "Write Canvas", "Abrir Canvas": "Open Canvas", "Extraer RGBA": "Extract RGBA",
    "Crear ImageData": "Create ImageData", "Decodificar Base64": "Decode Base64", "Extraer archivo Base64": "Extract Base64 file",
    "Codificar": "Encode"
};

export let language = "es";
export const t = (es, en) => language === "en" ? en : es;
export const translate = (text, lang = language) => lang === "en" && typeof text === "string"
    ? labels[text] ?? text.split(" · ").map(s => labels[s] ?? s).join(" · ") : text;

// Collect the static text before rendering any file names or benchmark results.
const bindings = [];
const walker = document.createTreeWalker(document.documentElement, NodeFilter.SHOW_TEXT);
while (walker.nextNode()) {
    const node = walker.currentNode, es = node.data.trim();
    if (labels[es]) bindings.push(() => { node.data = translate(es); });
}
for (const attr of ["title", "aria-label"]) {
    for (const node of document.querySelectorAll("[" + attr + "]")) {
        const es = node.getAttribute(attr);
        if (labels[es]) bindings.push(() => node.setAttribute(attr, translate(es)));
    }
}
export function localize(lang) {
    language = lang === "en" ? "en" : "es";
    document.documentElement.lang = language;
    for (const apply of bindings) apply();
    document.querySelector("#language").value = language;
    document.querySelector("#language").setAttribute("aria-label", t("Idioma", "Language"));
}
