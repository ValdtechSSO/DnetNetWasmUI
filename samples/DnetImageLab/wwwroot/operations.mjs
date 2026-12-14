// Exactly one entry per named Photon 0.3.3 function. Presets and sampling filters are parameters.
export const samplingFilters = ["Vecino más cercano", "Triangular", "Catmull-Rom", "Gaussiano", "Lanczos3"];
const scale = ["Escala", [25, 50, 75, 90], 50, " %"];
const intensity = ["Intensidad", [10, 25, 50, 75, 100], 25, " %"];
const angle = ["Tono", [30, 45, 90, 180, 270], 90, "°"];
const amount = ["Ajuste", [-60, -30, -10, 10, 30, 60], 30];
const level = ["Umbral", [32, 64, 96, 128, 160, 192, 224], 128];
const offset = ["Distancia", [1, 2, 4, 8, 12], 4, " px"];
const border = ["Margen", [1, 4, 8, 16, 32, 64], 16, " px"];
const strips = ["Franjas", [1, 2, 3, 5, 8], 3];
const colour = [41, 52, 140];
const reference = [124, 124, 124];
const presets = "oceanic islands marine seagreen flagblue diamante liquid radio twenties rosetint mauve bluechrome vintage perfume serenity golden pastel_pink cali dramatic firenze obsidian lofi".split(" ");
const blends = "overlay over atop xor plus multiply burn difference soft_light screen hard_light dodge exclusion lighten darken".split(" ");
const resize = (v, w, h) => [w, h].map(n => Math.max(1, Math.round(n * v / 100)));
const crop = (v, w, h) => {
    const [x, y] = resize(v, w, h);
    return [x, y, Math.floor((w - x) / 2), Math.floor((h - y) / 2)];
};

function group(group, rows) {
    return rows.map(([id, label, param, args]) => ({ id, label, group, param, args }));
}

export const operations = [
    ...group("Transformaciones", [
        ["resize", "Redimensionar", scale, (v, w, h, filter) => [...resize(v, w, h), filter]],
        ["resample", "Remuestrear", scale, resize],
        ["crop", "Recorte central", scale, (v, w, h) => {
            const [x, y, left, top] = crop(v, w, h);
            return [left, top, left + x, top + y];
        }],
        ["crop_img_browser", "Recortar en Canvas", scale, crop],
        ["resize_img_browser", "Redimensionar en Canvas", scale, (v, w, h, filter) => [...resize(v, w, h), filter]],
        ["seam_carve", "Reducir por costuras", ["Columnas", [1, 2, 4, 8], 1], (v, w, h) => [Math.max(1, w - v), h]],
        ["rotate", "Rotar", ["Ángulo", [90, 180, 270], 90, "°"]],
        ["fliph", "Voltear horizontal"], ["flipv", "Voltear vertical"],
        ...[["x", "horizontal"], ["y", "vertical"]].map(([axis, label]) =>
            ["shear" + axis, "Inclinación " + label, ["Factor", [-.5, -.25, .25, .5], .25]]),
        ...[["uniform", "uniforme"], ["top", "superior"], ["bottom", "inferior"], ["left", "izquierdo"], ["right", "derecho"]]
            .map(([side, label]) => ["padding_" + side, "Margen " + label, border, v => [v, ...colour, 255]])
    ]),
    ...group("Canales", [
        ["alter_channel", "Modificar canal verde", amount, v => [1, v]],
        ["alter_two_channels", "Modificar rojo y azul", amount, v => [0, v, 2, -v]],
        ["alter_channels", "Modificar RGB", amount, v => [v, -v, v]],
        ["remove_channel", "Quitar canal azul", level, v => [2, v]],
        ...[["red", "rojo"], ["green", "verde"], ["blue", "azul"]].flatMap(([name, label]) => [
            ["alter_" + name + "_channel", "Modificar " + label, amount],
            ["remove_" + name + "_channel", "Quitar " + label, level]
        ]),
        ["swap_channels", "Intercambiar rojo y azul", null, () => [0, 2]], ["invert", "Invertir colores"],
        ["selective_hue_rotate", "Tono selectivo", angle, v => [...reference, v]],
        ["selective_color_convert", "Reemplazar color", intensity, v => [...reference, 10, 90, 240, v / 100]],
        ["selective_lighten", "Aclarar selección", intensity, v => [...reference, v / 100]],
        ["selective_saturate", "Saturar selección", intensity, v => [...reference, v / 100]],
        ["selective_desaturate", "Desaturar selección", intensity, v => [...reference, v / 100]],
        ["selective_greyscale", "Gris selectivo", null, () => reference]
    ]),
    ...group("Convoluciones", [
        ["gaussian_blur", "Desenfoque gaussiano", ["Radio", [1, 2, 3, 5, 8, 12], 3, " px"]],
        ["box_blur", "Desenfoque de caja"], ["sharpen", "Enfoque"], ["noise_reduction", "Reducción de ruido"],
        ["edge_detection", "Detección de bordes"], ["sobel_global", "Sobel"], ["emboss", "Relieve"], ["laplace", "Laplace"],
        ["identity", "Identidad"], ["edge_one", "Bordes · 1"], ["sobel_horizontal", "Sobel horizontal"],
        ["sobel_vertical", "Sobel vertical"], ["prewitt_horizontal", "Prewitt horizontal"],
        ["detect_horizontal_lines", "Líneas horizontales"], ["detect_vertical_lines", "Líneas verticales"],
        ["detect_45_deg_lines", "Líneas de 45°"], ["detect_135_deg_lines", "Líneas de 135°"]
    ]),
    ...group("Monocromo", [
        ["monochrome", "Monocromo", null, () => colour], ["grayscale", "Escala de grises"], ["sepia", "Sepia"],
        ["grayscale_human_corrected", "Gris perceptual"], ["desaturate", "Desaturar"],
        ["decompose_min", "Mínimo RGB"], ["decompose_max", "Máximo RGB"],
        ["grayscale_shades", "Niveles de gris", ["Niveles", [2, 4, 8, 16, 32, 64], 8]],
        ["r_grayscale", "Gris · Rojo"], ["g_grayscale", "Gris · Verde"], ["b_grayscale", "Gris · Azul"],
        ["single_channel_grayscale", "Gris por canal", ["Canal RGBA", [0, 1, 2, 3], 1]], ["threshold", "Umbral", level]
    ]),
    ...group("Color", [
        ["gamma_correction", "Corrección gamma", ["Gamma", [.5, .8, 1.25, 1.5, 2.2], 1.25], v => [v, v, v]],
        ["mix_with_colour", "Mezclar con azul", intensity, v => [...colour, v / 100]],
        ...["hsl", "hsv", "lch", "hsluv"].flatMap(space => [
            [space, space.toUpperCase(), ["Modo", ["shift_hue", "saturate", "desaturate", "lighten", "darken"], "shift_hue"], v => [v, .25]],
            ["hue_rotate_" + space, "Tono · " + space.toUpperCase(), angle, v => [v / 360]],
            ...[["saturate", "Saturar"], ["desaturate", "Desaturar"], ["lighten", "Aclarar"], ["darken", "Oscurecer"]]
                .map(([mode, label]) => [mode + "_" + space, label + " · " + space.toUpperCase(), intensity, v => [v / 100]])
        ])
    ]),
    ...group("Efectos", [
        ["offset", "Desplazar canal verde", offset, v => [1, v]],
        ["offset_red", "Desplazar rojo", offset], ["offset_green", "Desplazar verde", offset], ["offset_blue", "Desplazar azul", offset],
        ["multiple_offsets", "Desplazar dos canales", offset, v => [v, 0, 2]],
        ["primary", "Colores primarios"], ["colorize", "Colorear"], ["solarize_retimg", "Solarizar copia"],
        ["adjust_contrast", "Contraste", amount], ["adjust_brightness", "Brillo", amount],
        ["inc_brightness", "Aumentar brillo", level], ["dec_brightness", "Reducir brillo", level],
        ["tint", "Tinte", null, () => colour],
        ["horizontal_strips", "Franjas horizontales", strips], ["vertical_strips", "Franjas verticales", strips],
        ["color_horizontal_strips", "Franjas horizontales de color", strips, v => [v, ...colour]],
        ["color_vertical_strips", "Franjas verticales de color", strips, v => [v, ...colour]],
        ["oil", "Óleo", ["Radio", [1, 2, 3, 4], 2], v => [v, 55]],
        ["frosted_glass", "Cristal esmerilado"], ["pixelize", "Pixelar", ["Bloque", [3, 5, 8, 12, 16, 24, 32], 12, " px"]],
        ["dither", "Tramado", ["Bits", [1, 2, 3, 4, 5, 6], 3]],
        ["halftone", "Semitono"], ["solarize", "Solarizar"], ["normalize", "Normalizar"],
        ["duotone", "Duotono", null, () => [...colour, 233, 168, 19]]
    ]),
    ...group("Filtros", [
        ["filter", "Preajuste", ["Filtro", presets, "oceanic"]],
        ...["neue", "lix", "ryo", "lofi", "pastel_pink", "golden", "cali", "dramatic", "firenze", "obsidian"]
            .map(name => [name, name[0].toUpperCase() + name.slice(1).replace("_", " ")]),
        ["monochrome_tint", "Tinte monocromo", null, () => colour],
        ["duotone_tint", "Tinte duotono", null, () => colour],
        ["duotone_lilac", "Duotono · Lila"], ["duotone_horizon", "Duotono · Horizonte"],
        ["duotone_violette", "Duotono · Violeta"], ["duotone_ochre", "Duotono · Ocre"]
    ]),
    ...group("Composición y texto", [
        ["blend", "Fusión con reflejo", ["Modo", blends, "soft_light"]],
        ["watermark", "Marca de agua", null, (v, w, h) => [Math.floor(w * .7), Math.floor(h * .7)]],
        ["create_gradient", "Crear degradado"], ["apply_gradient", "Aplicar degradado"],
        ...[["draw_text", "Texto"], ["draw_text_with_border", "Texto con borde"]].map(([id, label]) =>
            [id, label, ["Fuente", [16, 24, 36, 48, 72], 36, " px"], size => ["DnetImageLab", 5, 16, size]])
    ]),
    ...group("Ruido", [["add_noise_rand", "Ruido aleatorio"], ["pink_noise", "Ruido rosa"]]),
    ...group("Navegador y datos", [
        ["run", "Mensaje de inicio"], ["get_image_data", "Leer Canvas"], ["putImageData", "Escribir Canvas"],
        ["open_image", "Abrir Canvas"], ["to_raw_pixels", "Extraer RGBA"],
        ["to_image_data", "Crear ImageData", ["Memoria C#", ["Reutilizar", "Nueva"], "Reutilizar"], () => []],
        ["base64_to_image", "Decodificar Base64", ["Formato", ["png", "jpeg", "webp"], "png"], () => []],
        ["base64_to_vec", "Extraer archivo Base64", ["Formato", ["png", "jpeg", "webp"], "png"], () => []]
    ])
];

export const codecs = ["png", "jpeg", "webp"].map(id => ({
    id, label: "Codificar · " + (id === "webp" ? "WebP" : id.toUpperCase()), group: "Exportación adicional",
    mime: "image/" + id, param: id === "jpeg" ? ["Calidad", [20, 40, 60, 75, 85, 90, 95, 100], 95] : null
}));
export const catalog = [...operations, ...codecs];
export const browserOps = new Set(["run", "get_image_data", "putImageData", "open_image", "to_image_data",
    "to_raw_pixels", "crop_img_browser", "resize_img_browser"]);
