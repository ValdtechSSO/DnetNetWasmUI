import { open } from "./browser/ImageBench.mjs";
import { canvasImports } from "./canvas.mjs";
import { editorImports } from "./editor.mjs";
import { check, fixture } from "./bench.mjs";

// Independent big-endian TIFF fixtures. Each strip expands to three grey samples.
function checkCompressedInputs(host) {
    const expected = new Uint8Array([65,65,65,255, 65,65,65,255, 65,65,65,255]);
    for (const [compression, strip] of [
        [5, [0x80,0x10,0x60,0x50,0x10]],
        [8, [120,156,115,116,116,4,0,1,137,0,196]],
        [32773, [254,65]]
    ]) {
        const fields = [[256,3], [257,1], [258,8], [259,compression], [262,1],
            [273,110], [278,1], [279,strip.length]];
        const file = new Uint8Array(110 + strip.length);
        const view = new DataView(file.buffer);
        file.set([77,77,0,42,0,0,0,8]);
        view.setUint16(8, fields.length);
        for (const [i, [tag, value]] of fields.entries()) {
            const pos = 10 + i * 12;
            view.setUint16(pos, tag);
            view.setUint16(pos + 2, 4);
            view.setUint32(pos + 4, 1);
            view.setUint32(pos + 8, value);
        }
        file.set(strip, 110);
        check(host.documentRead(file, 1, false, 0), expected, "TIFF compression " + compression);
    }
    const psd = new Uint8Array([
        56,66,80,83,0,1, 0,0,0,0,0,0, 0,3, 0,0,0,1, 0,0,0,2, 0,8, 0,3,
        0,0,0,0, 0,0,0,0, 0,0,0,0, 0,1, 0,3,0,2,0,3, 1,10,20, 255,30, 1,40,50
    ]);
    check(host.documentRead(psd, 1, false, 0), new Uint8Array([10,30,40,255,20,30,50,255]), "PSD RLE");
}

// Exercise the expanded document API separately from the 148 original exports.
export async function verifyDocuments() {
    const host = await open({ modules: { editor: editorImports, canvas: canvasImports } });
    const formats = ["png", "apng", "jpeg", "webp", "gif", "bmp", "qoi", "ppm", "tga", "tiff", "psd"];
    const w = 17, h = 9, pixels = new Uint8Array(w * h * 4);
    for (let p = 0; p < pixels.length; p += 4) pixels.set([p & 255, (p * 7) & 255, 40, 255], p);
    const flipped = new Uint8Array(pixels.length);
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
        const i = 4 * (y * w + x);
        flipped.set(pixels.subarray(i, i + 4), 4 * (y * w + w - x - 1));
    }
    try {
        checkCompressedInputs(host);
        for (const [format, name] of formats.entries()) {
            const animated = ["apng", "gif", "webp"].includes(name);
            const multiple = animated || name === "tiff";
            const tags = format <= 3 || name === "tiff" || name === "psd";
            const data = host.documentEncode(pixels, w, h, format, multiple, tags);
            const decoded = host.documentRead(data, multiple ? 2 : 1, tags, 0);
            if (name === "jpeg") {
                if (decoded.length !== pixels.length) throw Error("JPEG dimensions");
            } else check(decoded, pixels, name);
            if (multiple) check(host.documentRead(data, 2, tags, 1), flipped, name + " frame 2");

            // Check the emitted file in an independent browser decoder, without synthetic metadata.
            if (["png", "apng", "webp", "gif", "bmp"].includes(name)) {
                const file = host.documentEncode(pixels, w, h, format, animated, false);
                const mime = name === "apng" ? "image/png" : "image/" + name;
                const bitmap = await createImageBitmap(new Blob([file], { type: mime })).catch(error => {
                    throw Error(name + " failed in " + navigator.userAgent + " " + error);
                });
                const canvas = document.createElement("canvas");
                canvas.width = w;
                canvas.height = h;
                const ctx = canvas.getContext("2d");
                ctx.drawImage(bitmap, 0, 0);
                bitmap.close();
                check(ctx.getImageData(0, 0, w, h).data, pixels, name + " browser");
                if (animated && typeof ImageDecoder !== "undefined") {
                    const decoder = new ImageDecoder({ data: file, type: mime });
                    try {
                        await decoder.tracks.ready;
                        if (decoder.tracks.selectedTrack.frameCount !== 2) throw Error(name + " browser frame count");
                        const { image } = await decoder.decode({ frameIndex: 1 });
                        ctx.drawImage(image, 0, 0);
                        image.close();
                        check(ctx.getImageData(0, 0, w, h).data, flipped, name + " browser frame 2");
                    } finally { decoder.close(); }
                }
            }
        }
        const photo = fixture(83, 59);
        const gif = host.quantizeGif(photo, 83, 59);
        const reduced = host.documentRead(gif, 1, false, 0);
        if (reduced.length !== photo.length) throw Error("Indexed dimensions");
        for (let i = 3; i < photo.length; i += 4)
            if (reduced[i] !== (photo[i] < 128 ? 0 : 255)) throw Error("Indexed transparency");
        return formats.length;
    } finally { await host.close(); }
}
