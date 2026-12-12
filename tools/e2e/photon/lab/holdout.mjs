// Correctness only. These extra images do not affect the timed Lab sessions.
import { chromium, webkit } from "../../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { crc32, deflateSync } from "node:zlib";

function uint(n) {
    const bytes = Buffer.alloc(4);
    bytes.writeUInt32BE(n);
    return bytes;
}

function chunk(tag, body) {
    const bytes = Buffer.concat([Buffer.from(tag), body]);
    return Buffer.concat([uint(body.length), bytes, uint(crc32(bytes))]);
}

// Encode Sub and Up independently. Exercise the first row, SIMD tails and
// the 128 KiB boundary between inflate batches with a nonzero previous row.
function png(width) {
    const height = width === 257 ? 145 : 9;
    const stride = 4 * width;
    const pixels = Buffer.alloc(stride * height);
    const rows = Buffer.alloc((stride + 1) * height);
    let offset = 0;
    for (let y = 0; y < height; y++) {
        const up = y % 3 !== 1;
        rows[offset++] = up ? 2 : 1;
        for (let x = 0; x < stride; x++) {
            const i = y * stride + x;
            pixels[i] = (x * 223 + y * 157 + x * y * 5) & 255;
            const prior = up ? pixels[i - stride] ?? 0 : x < 4 ? 0 : pixels[i - 4];
            rows[offset++] = (pixels[i] - prior) & 255;
        }
    }
    const file = Buffer.concat([
        Buffer.from("89504e470d0a1a0a", "hex"),
        chunk("IHDR", Buffer.concat([uint(width), uint(height), Buffer.from([8, 6, 0, 0, 0])])),
        chunk("IDAT", deflateSync(rows)),
        chunk("IEND", Buffer.alloc(0))
    ]);
    return { width, height, file: file.toString("base64"), expected: pixels.toString("base64") };
}

async function verify(files) {
    const { compare } = await import("./compare.mjs");
    const { operations } = await import("./operations.mjs");
    const { open } = await import("./browser/Dnet.NetWasm.PhotonLab.mjs");
    const { canvasImports, decodeBase64, readPixels } = await import("./canvas.mjs");
    const rust = await import("./reference/photon_rs.js");
    await rust.default();
    const engine = await open({ modules: { canvas: canvasImports } });
    for (const { width, height, file, expected } of files) {
        const reference = rust.base64_to_image(file);
        try {
            decodeBase64(engine.base64_to_image, file);
            const bytes = atob(expected);
            for (const pixels of [reference.get_raw_pixels(), readPixels(engine)]) {
                if (pixels.length !== bytes.length || pixels.some((b, i) => b !== bytes.charCodeAt(i)))
                    throw Error("PNG Sub/Up failed at " + width + "x" + height);
            }
        } finally { reference.free(); }
    }

    const report = { png: files.length, images: [] };
    let seed = 0xd7e487a3;
    const next = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) >>> 24;
    for (const [name, width, height] of [["random", 317, 203], ["palette", 253, 191]]) {
        const pixels = new Uint8Array(4 * width * height);
        for (let i = 0; i < pixels.length; i += 4) {
            const c = (i >> 2) % 31;
            pixels[i] = name === "random" ? next() : c * 71;
            pixels[i + 1] = name === "random" ? next() : c * 19;
            pixels[i + 2] = name === "random" ? next() : c * 29;
            pixels[i + 3] = next();
        }
        const counts = {};
        for (const { id, param } of operations) {
            const data = { id, width, height, pixels, filter: 5, runs: 2, value: param?.[2] ?? null };
            const { status, failure } = await compare(data, () => {});
            const valid = id === "oil" ? ["exact", "ties"] :
                id === "selective_greyscale" ? ["reference"] :
                ["add_noise_rand", "pink_noise"].includes(id) ? ["trap", "random"] : ["exact"];
            if (!valid.includes(status)) throw Error(JSON.stringify({ name, id, status, failure }));
            counts[status] = (counts[status] ?? 0) + 1;
        }
        report.images.push({ name, width, height, counts });
    }
    return report;
}

const files = [1, 3, 4, 5, 6, 7, 8, 11, 17, 257].map(png);
for (const type of [webkit, chromium]) {
    const browser = await type.launch();
    try {
        const page = await browser.newPage();
        await page.goto(process.env.URL_LAB || "http://127.0.0.1:8768/");
        await page.waitForSelector("#workspace[aria-busy=false]");
        const results = await page.evaluate(verify, files);
        console.log(JSON.stringify({ browser: type.name(), version: browser.version(), ...results }));
    } finally { await browser.close(); }
}
