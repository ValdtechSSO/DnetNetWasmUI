export { greyscaleReference } from "./verification.mjs";
// Colour fixtures and the one source-level reference needed for a consuming WASM export.
const spaces = ["hsl", "hsv", "lch", "hsluv"];
const adjustments = ["hue_rotate", "saturate", "desaturate", "lighten", "darken"];
const reference = [124, 124, 124];

function selective(rgb) {
    return [
        ["selective_hue_rotate", ...rgb, 45],
        ["selective_color_convert", ...rgb, 10, 90, 240, 0.6],
        ["selective_lighten", ...rgb, 0.25],
        ["selective_saturate", ...rgb, 0.25],
        ["selective_desaturate", ...rgb, 0.25]
    ];
}

export const colourOperations = [
    ["gamma_correction", 0.8, 1.25, 2.2],
    ["mix_with_colour", 19, 170, 212, 0.4],
    ...spaces.flatMap(space => [
        [space, "shift_hue", -0.125],
        ...adjustments.map(action => [action + "_" + space, 0.25])
    ]),
    ...selective(reference)
];

export function verifyColours(fixture, compare) {
    const ramp = new Uint8Array(256 * 4);
    for (let i = 0; i < 256; i++) ramp.set([i, i, i, 255 - i], i * 4);
    const swatches = new Uint8Array([
        0, 0, 0, 0, 255, 255, 255, 255, 255, 0, 0, 0, 0, 255, 0, 1, 0, 0, 255, 128,
        255, 255, 0, 254, 0, 255, 255, 123, 255, 0, 255, 45, 125, 124, 123, 64, 50, 100, 150, 90
    ]);
    const cases = [
        ...colourOperations,
        ...spaces.flatMap(space => [
            [space, "shift_hue", 1.25], [space, "saturate", -0.35], [space, "desaturate", 1],
            [space, "lighten", 0], [space, "darken", 0.9], [space, "unknown", 0.2]
        ]),
        ...selective([255, 0, 0]),
        ["gamma_correction", 1, 1, 1], ["gamma_correction", 0, -1, 0.5],
        ["mix_with_colour", 255, 3, 0, 1.5], ["mix_with_colour", 2, 4, 6, 0],
        ["selective_color_convert", 0, 0, 0, 255, 239, 5, 1.25]
    ];
    let colourParityCases = 0, greyscaleReferenceCases = 0;
    for (const [w, h, bytes] of [
        [1, 1, fixture(1, 1)], [10, 1, swatches], [1, 256, ramp],
        [17, 13, fixture(17, 13)], [127, 79, fixture(127, 79)]
    ]) {
        for (const operation of cases) {
            compare(operation, bytes, w, h);
            colourParityCases++;
        }
        for (const rgb of [reference, [255, 0, 0], [0, 0, 0]]) {
            compare(["selective_greyscale", ...rgb], bytes, w, h);
            greyscaleReferenceCases++;
        }
    }
    return { colourParityCases, greyscaleReferenceCases };
}

export const greyscaleOperation = ["selective_greyscale", ...reference];
