import { deflateSync, crc32 } from "node:zlib";
import { mkdirSync, writeFileSync } from "node:fs";

// Odd dimensions exercise remainders. Half the pixels have varying alpha.
const width = 641, height = 479;
function uint(x) {
    const bytes = Buffer.alloc(4);
    bytes.writeUInt32BE(x);
    return bytes;
}
function chunk(tag, body) {
    const data = Buffer.concat([Buffer.from(tag), body]);
    return Buffer.concat([uint(body.length), data, uint(crc32(data))]);
}

const data = Buffer.alloc((width * 4 + 1) * height);
let offset = 0, seed = 0x291174;
for (let y = 0; y < height; y++) {
    data[offset++] = 0; // PNG row filter
    for (let x = 0; x < width; x++) {
        seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
        const checker = ((x >> 4) ^ (y >> 4)) & 1;
        data[offset++] = Math.floor(x * 255 / (width - 1));
        data[offset++] = Math.floor(y * 255 / (height - 1));
        data[offset++] = x < width / 2 ? (checker ? 213 : 42) : seed >>> 24;
        data[offset++] = y < height / 2 ? 255 : (x + 3 * y) & 255;
    }
}

const out = process.env.IMAGE_REPORT ?? "artifacts/image/review";
mkdirSync(out, { recursive: true });
writeFileSync(out + "/rgba.png", Buffer.concat([
    Buffer.from("89504e470d0a1a0a", "hex"),
    chunk("IHDR", Buffer.concat([uint(width), uint(height), Buffer.from([8, 6, 0, 0, 0])])),
    chunk("IDAT", deflateSync(data)),
    chunk("IEND", Buffer.alloc(0))
]));
