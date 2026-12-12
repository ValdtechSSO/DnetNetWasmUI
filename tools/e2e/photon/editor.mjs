import { check, fixture, median } from "./bench.mjs";

const formats = ["image/png", "image/jpeg", "image/webp"];
const views = new Map();
export const editorImports = {
    node: (id, name) => views.get(id)[name]
};

async function decode(bytes, mime, width, height) {
    const decoder = new ImageDecoder({ data: bytes, type: mime, colorSpaceConversion: "none" });
    try {
        const { image } = await decoder.decode();
        try {
            if (image.displayWidth !== width || image.displayHeight !== height) throw Error(mime + " dimensions differ");
            const pixels = new Uint8Array(width * height * 4);
            if (image.format === "BGRA" || image.format === "RGBA") {
                await image.copyTo(pixels);
                if (image.format === "BGRA") {
                    for (let i = 0; i < pixels.length; i += 4)
                        [pixels[i], pixels[i + 2]] = [pixels[i + 2], pixels[i]];
                }
            } else await image.copyTo(pixels, { format: "RGBA" });
            return pixels;
        } finally {
            image.close();
        }
    } finally {
        decoder.close();
    }
}

async function checkCodecs(managed, rust) {
    let count = 0;
    for (const [width, height] of [[1, 1], [1, 17], [9, 7], [16, 16], [137, 121], [4099, 2]]) {
        const noise = fixture(width, height);
        const flat = new Uint8Array(noise.length);
        for (let i = 0; i < flat.length; i += 4) flat.set([23, 71, 134, 127], i);
        for (const pixels of [noise, flat]) {
            const original = new rust.PhotonImage(pixels, width, height);
            try {
                managed.load(pixels, width, height);
                for (const [format, quality] of [[0, 0], [1, 1], [1, 50], [1, 95], [1, 100], [2, 0]]) {
                    const mime = formats[format];
                    const label = mime + " " + width + "x" + height + " q" + quality;
                    const expected = [() => original.get_bytes(), () => original.get_bytes_jpeg(quality),
                        () => original.get_bytes_webp()][format]();
                    const actual = managed.encode(format, quality);
                    check(actual, expected, label);
                    const decoded = await decode(actual, mime, width, height);
                    if (format !== 1) check(decoded, pixels, label + " decoded");
                    count++;
                }
            } finally {
                original.free();
            }
        }
    }
    return count;
}

function mount(id) {
    const viewport = document.createElement("div");
    viewport.style.cssText = "position:absolute;left:0;top:0;width:1500px;height:900px";
    const canvas = document.createElement("canvas");
    const preview = document.createElement("canvas");
    const box = document.createElement("div");
    box.style.cssText = "position:absolute;left:var(--_crop-left);top:var(--_crop-top);width:var(--_crop-width);height:var(--_crop-height)";
    const label = document.createElement("span");
    viewport.append(canvas, preview, box, label);
    document.body.append(viewport);
    views.set(id, { viewport, canvas, preview, box, label });
}

function unmount(host, id) {
    host.closeEdit(id);
    views.get(id)?.viewport.remove();
    views.delete(id);
}

async function exportCase(host, input, mime, width, height, cap, fixtureName) {
    const samples = { rust: [], netwasm: [] };
    const medians = {};
    let fileSize;
    try {
        for (const id of Object.keys(samples)) {
            mount(id);
            await host.beginEdit(id, input, mime.slice(6), cap, 95);
            host.editSelection(id, width, height, false);
        }
        for (let i = 0; i < 12; i++) {
            const files = {};
            for (const id of i % 2 ? ["netwasm", "rust"] : ["rust", "netwasm"]) {
                const start = performance.now();
                const size = await host.exportSelection(id);
                const elapsed = performance.now() - start;
                if (i >= 2) samples[id].push(elapsed);
                files[id] = host.readExport();
                if (files[id].length !== size) throw Error("Export length differs");
            }
            check(files.netwasm, files.rust, mime + " editor export " + width);
            fileSize = files.rust.length;
            if (i === 0) await decode(files.netwasm, mime, cap, Math.round(height * cap / width));
        }
        for (const id of Object.keys(samples)) medians[id] = median(samples[id]);
        return { fixtureName, mime, width, height, cap, quality: 95, fileSize, samples, medians };
    } finally {
        for (const id of Object.keys(samples)) unmount(host, id);
    }
}

export async function compareExports(host, rust) {
    const codecCases = await checkCodecs(host, rust);
    const exports = [];
    const logo = await createImageBitmap(await (await fetch("./logo.png")).blob());
    try {
        for (const [width, height, name] of [[512, 512, "noise"], [1280, 720, "noise"], [1280, 720, "logo"]]) {
            const input = await makeImage(logo, name, width, height);
            for (const mime of formats) exports.push(await exportCase(host, input, mime, width, height, width / 2, name));
        }
    } finally {
        logo.close();
    }
    return { codecCases, exports };
}

async function makeImage(logo, name, width, height, inputMime = "image/png") {
    const source = document.createElement("canvas");
    source.width = width + 16;
    source.height = height + 16;
    const context = source.getContext("2d");
    if (name === "logo") {
        const gradient = context.createLinearGradient(0, 0, width, height);
        gradient.addColorStop(0, "#102070ff");
        gradient.addColorStop(1, "#49b8dd40");
        context.fillStyle = gradient;
        context.fillRect(0, 0, source.width, source.height);
        context.drawImage(logo, 392, 112, 512, 512);
    } else {
        const pixels = fixture(source.width, source.height);
        context.putImageData(new ImageData(new Uint8ClampedArray(pixels.buffer), source.width, source.height), 0, 0);
    }
    const blob = await new Promise(resolve => source.toBlob(resolve, inputMime, .95));
    return new Uint8Array(await blob.arrayBuffer());
}

function readCanvas(canvas) {
    return canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height).data;
}

async function edit(host, id, bytes, mime, width, height, cap) {
    mount(id);
    try {
        const start = performance.now();
        const opened = await host.beginEdit(id, bytes, mime.slice(6), cap, 95);
        const loaded = performance.now();
        if (opened !== width + 16) throw Error("Source dimensions differ");
        host.editSelection(id, width, height, true);
        const edited = performance.now();
        const length = await host.exportSelection(id);
        const end = performance.now();
        const file = host.readExport();
        if (file.length !== length) throw Error("Export length differs");
        const { canvas, preview } = views.get(id);
        if (canvas.width !== height || canvas.height !== width) throw Error("Rotation or crop dimensions differ");
        return {
            file, pixels: readCanvas(canvas), preview: readCanvas(preview),
            times: { openMs: loaded - start, editMs: edited - loaded, exportMs: end - edited, totalMs: end - start }
        };
    } finally {
        unmount(host, id);
    }
}

async function workflowCase(host, input, name, width, height, cap, mime, inputMime = "image/png") {
    const samples = { rust: [], netwasm: [] };
    const medians = {};
    let fileSize;
    for (let i = 0; i < 12; i++) {
        const outputs = {};
        for (const id of i % 2 ? ["netwasm", "rust"] : ["rust", "netwasm"]) {
            outputs[id] = await edit(host, id, input, mime, width, height, cap);
            if (i >= 2) samples[id].push(outputs[id].times);
        }
        for (const key of ["pixels", "preview", "file"])
            check(outputs.netwasm[key], outputs.rust[key], name + " " + mime + " " + key);
        fileSize = outputs.rust.file.length;
        if (i === 0) await decode(outputs.rust.file, mime, cap ? Math.round(height * cap / width) : height, cap || width);
    }
    for (const [id, values] of Object.entries(samples)) {
        medians[id] = {};
        for (const key of Object.keys(values[0])) medians[id][key] = median(values.map(value => value[key]));
    }
    return { name, width, height, cap, inputMime, mime, quality: 95, fileSize, samples, medians };
}

export async function compareWorkflow() {
    const { open } = await import("./browser/PhotonBench.mjs");
    const { canvasImports } = await import("./canvas.mjs");
    const host = await open({ modules: { editor: editorImports, canvas: canvasImports } });
    const rows = [];
    try {
        const logo = await createImageBitmap(await (await fetch("./logo.png")).blob());
        try {
            for (const [width, height, name, cap] of [
                [512, 512, "noise", 256], [1280, 720, "noise", 640], [1280, 720, "logo", 640],
                [512, 512, "noise", 0]
            ]) {
                const input = await makeImage(logo, name, width, height);
                for (const mime of formats) rows.push(await workflowCase(host, input, name, width, height, cap, mime));
            }
            for (const mime of ["image/jpeg", "image/webp"]) {
                const input = await makeImage(logo, "logo", 1920, 1080, mime);
                rows.push(await workflowCase(host, input, "logo", 1920, 1080, 960, mime, mime));
            }
        } finally {
            logo.close();
        }
        return rows;
    } finally {
        await host.close();
    }
}
