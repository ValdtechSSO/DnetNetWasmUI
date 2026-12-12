export { checkOil } from "./verification.mjs";
const color = [41, 52, 63];

export const effects = [
    ["offset", 1, 5], ["offset_red", 2], ["offset_green", 5], ["offset_blue", 8],
    ["multiple_offsets", 4, 0, 2], ["halftone"], ["primary"], ["colorize"], ["solarize"], ["solarize_retimg"],
    ["adjust_brightness", -40], ["inc_brightness", 32], ["dec_brightness", 32], ["adjust_contrast", 37.5],
    ["tint", 11, 64, 128], ["horizontal_strips", 4], ["color_horizontal_strips", 3, ...color],
    ["vertical_strips", 4], ["color_vertical_strips", 3, ...color], ["frosted_glass"], ["pixelize", 7],
    ["normalize"], ["dither", 3], ["duotone", 4, 30, 80, 233, 168, 19]
];

export const filters = [
    ["neue"], ["lix"], ["ryo"], ["filter", "oceanic"], ["lofi"], ["pastel_pink"], ["golden"], ["cali"],
    ["dramatic"], ["monochrome_tint", ...color], ["duotone_violette"], ["duotone_horizon"],
    ["duotone_tint", ...color], ["duotone_lilac"], ["duotone_ochre"], ["firenze"], ["obsidian"]
];

export const oil = ["oil", 4, 55];

const presets = [
    "islands", "marine", "seagreen", "flagblue", "diamante", "liquid", "radio", "twenties",
    "rosetint", "mauve", "bluechrome", "vintage", "perfume", "serenity", "golden",
    "pastel_pink", "cali", "dramatic", "firenze", "obsidian", "lofi", "UNKNOWN"
];

export function verifyEffects(fixture, compare) {
    const cases = [
        ...effects, ...filters, ...presets.map(name => ["filter", name]),
        ["offset", 0, 0], ["offset", 2, 17], ["multiple_offsets", 2, 2, 2],
        ["adjust_brightness", -32768], ["adjust_brightness", 300], ["adjust_brightness", -257],
        ["inc_brightness", 255], ["dec_brightness", 255], ["adjust_contrast", -400], ["adjust_contrast", 400],
        ["tint", 0, 256, 511], ["horizontal_strips", 1], ["vertical_strips", 1],
        ["pixelize", -3], ["pixelize", 1], ["pixelize", 150], ["dither", 0], ["dither", 8], ["dither", 10],
        ["oil", 1, 0], ["oil", 3, 5.5], oil
    ];
    let exact = 0, oilCases = 0, unique = 0, tied = 0, different = 0;
    for (const [width, height] of [[10, 10], [11, 12], [17, 13], [64, 37]]) {
        const noise = fixture(width, height);
        const bands = new Uint8Array(noise.length);
        for (let i = 0; i < bands.length; i += 4) {
            const v = [0, 95, 128, 129, 199, 200, 201, 255][(i >> 2) % 8];
            bands.set([v, 255 - v, (i & 4) ? 128 : 255, v], i);
        }
        for (const bytes of [noise, bands]) {
            for (const operation of cases) {
                const stats = compare(operation, bytes, width, height);
                if (stats) {
                    oilCases++;
                    unique += stats.unique;
                    tied += stats.tied;
                    different += stats.different;
                } else exact++;
            }
        }
    }

    // Only call exports defined on these small inputs. Include a constant blue
    // channel to exercise Photon's unusual green normalization condition.
    for (const [width, height] of [[1, 1], [1, 17], [9, 3]]) {
        const bytes = fixture(width, height);
        for (let i = 0; i < bytes.length; i += 4) {
            bytes[i] = 30 + (bytes[i] >> 2);
            bytes[i + 2] = 75;
        }
        for (const operation of [...filters, ["normalize"], ["frosted_glass"], ["pixelize", 3],
            ["primary"], ["adjust_brightness", 25], ["solarize_retimg"], ["dither", 1]]) {
            compare(operation, bytes, width, height);
            exact++;
        }
    }
    return { exact, oilCases, unique, tied, different };
}
