// Run after the extension browser suite. FFmpeg reads the files written by NetWasm, without Dnet.Image.
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";

const root = new URL("../../../artifacts/image/raster16/", import.meta.url);
const read = name => readFileSync(new URL(name, root));
function decode(input, codec, frames) {
    const format = codec === "tiff" ? ["-f", "image2pipe", "-c:v", "tiff", "-frame_size", String(input.length)] : ["-f", codec];
    return execFileSync("ffmpeg", ["-v", "error", ...format, "-i", "pipe:0",
        "-frames:v", String(frames), "-fps_mode", "passthrough", "-pix_fmt", "rgba64le",
        "-f", "rawvideo", "pipe:1"], { input, maxBuffer: 8 * 1024 * 1024 });
}

function pages(file) {
    // FFmpeg opens the first TIFF IFD. Point a private header at each page in turn.
    assert.equal(file.toString("ascii", 0, 2), "II");
    const result = [];
    let offset = file.readUInt32LE(4);
    while (offset) {
        assert.ok(result.length < 2);
        const page = Buffer.from(file);
        page.writeUInt32LE(offset, 4);
        const next = offset + 2 + page.readUInt16LE(offset) * 12;
        offset = page.readUInt32LE(next);
        page.writeUInt32LE(0, next);
        result.push(decode(page, "tiff", 1));
    }
    assert.equal(result.length, 2);
    return Buffer.concat(result);
}

for (const browser of ["chromium", "webkit"]) {
    for (const name of ["png", "apng", "tiff"]) {
        const input = read(browser + "." + name);
        const reference = read(name + ".rgba64le");
        const output = name === "tiff" ? pages(input)
            : name === "apng" ? decode(input, "apng", 2) : decode(input, "png_pipe", 1);
        assert.equal(output.length, reference.length);
        const mismatch = output.findIndex((value, i) => value !== reference[i]);
        assert.equal(mismatch, -1, `${browser} ${name} differs at byte ${mismatch}`);
        console.log(`${browser} ${name}: ${output.length} identical RGBA16LE bytes`);
    }
}
