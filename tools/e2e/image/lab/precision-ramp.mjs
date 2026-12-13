// Match PrecisionScene.Ramp at 5x resolution. Hash the raw RGBA16LE input.
import { crc32, deflateSync } from "node:zlib";

export const width = 1920, height = 1080;

function chunk(name, data) {
    const bytes = Buffer.alloc(data.length + 12);
    bytes.writeUInt32BE(data.length);
    bytes.write(name, 4);
    data.copy(bytes, 8);
    bytes.writeUInt32BE(crc32(bytes.subarray(4, bytes.length - 4)), bytes.length - 4);
    return bytes;
}

export function ramp() {
    const header = Buffer.alloc(13);
    header.writeUInt32BE(width);
    header.writeUInt32BE(height, 4);
    header[8] = 16;
    header[9] = 6;
    const pixels = Buffer.alloc(height * (width * 8 + 1));
    let offset = 0, hash = 2166136261;
    function put(value) {
        pixels.writeUInt16BE(value, offset);
        offset += 2;
        hash = Math.imul(hash ^ (value & 255), 16777619);
        hash = Math.imul(hash ^ (value >>> 8), 16777619);
    }
    for (let y = 0; y < height; y++) {
        offset++;
        const v = Math.floor(y * 65535 / (height - 1));
        for (let x = 0; x < width; x++) {
            const u = Math.floor(x * 65535 / (width - 1));
            const gray = y >= 780 && y < 960;
            put(u);
            put(gray ? u : Math.floor((v + 65535 - u) / 2));
            put(gray ? u : 65535 - v);
            put(y < 960 ? 65535 : u);
        }
    }
    const buffer = Buffer.concat([Buffer.from("89504e470d0a1a0a", "hex"), chunk("IHDR", header),
        chunk("IDAT", deflateSync(pixels)), chunk("IEND", Buffer.alloc(0))]);
    return { buffer, digest: (hash >>> 0).toString(16).padStart(8, "0") };
}
