import { open } from "./browser/Dnet.NetWasm.DoclingLab.mjs";

let session;
function block(engine, i) {
    const box = engine.blockBox(i);
    const image = engine.imageIndex(i);
    return { kind: engine.blockKind(i), page: engine.blockPage(i) || null, text: engine.blockText(i),
        box: box.length ? Array.from(box) : undefined, image: image >= 0 ? image : undefined,
        alt: image >= 0 ? engine.imageAlt(i) : undefined };
}
function chunk(engine, i) {
    const row = { section: engine.chunkPath(i), page: engine.chunkPage(i) || null, text: engine.chunkText(i) };
    const id = engine.chunkId(i);
    if (id) {
        row.id = id;
        [row.firstBlock,row.lastBlock,row.units] = engine.chunkRange(i);
    }
    return row;
}

// Limit DOM work separately from the library's input and decompression limits.
function preview(engine, count, read) {
    const rows = [];
    let remaining = 120000;
    while (rows.length < Math.min(300, count) && remaining > 0) {
        const row = read(engine, rows.length);
        if (row.section) {
            const length = row.section.length;
            if (length > remaining) row.section = row.section.slice(0, remaining) + "…";
            remaining -= length;
        }
        const length = row.text.length;
        if (length > remaining) row.text = row.text.slice(0, Math.max(0, remaining)) + "…";
        remaining -= length;
        if (row.kind === "table" && remaining >= 0) {
            const index = rows.length;
            const count = engine.rowCount(index);
            row.cells = Array.from({ length: count }, (_, r) => engine.cells(index, r));
        }
        rows.push(row);
    }
    return { rows, count, limited: remaining < 0 || count > rows.length };
}

self.onmessage = async ({ data }) => {
    try {
        const engine = await (session ??= open());
        if (data.export) {
            const { format, index } = data.export;
            const content = format === "image" || format === "png" ? engine.imageData(index, format === "png")
                : engine.exportText(format,index);
            return postMessage({ exported: { format, index, content } });
        }
        const result = {};
        if (data.file) {
            const bytes = new Uint8Array(await data.file.arrayBuffer());
            const start = performance.now();
            const error = engine.convert(bytes, data.file.name);
            if (error) return postMessage({ error });
            result.markdown = engine.markdown();
            result.elapsed = performance.now() - start;
            result.memory = engine.managedBytes();
            result.tables = [];
            for (let i = 0; i < engine.blockCount(); i++)
                if (engine.blockKind(i) === "table") result.tables.push(i);
            result.images = Array.from({ length: engine.imageCount() }, (_,i) => engine.imageName(i));
            result.blocks = preview(engine, engine.blockCount(), block);
            result.previews = {};
            let budget = 8 * 1024 * 1024, count = 0;
            for (const { image } of result.blocks.rows) {
                if (image === undefined || result.previews[image] || count >= 20 || engine.imageLength(image) > budget) continue;
                budget -= engine.imageLength(image);
                count++;
                result.previews[image] = new Blob([engine.imageData(image,false)], {type:engine.imageType(image)});
            }
        }
        const count = engine.split(data.words, data.overlap, data.mode ?? "words");
        if (count < 0) return postMessage({ ...result, error: "limit" });
        result.chunks = preview(engine, count, chunk);
        postMessage(result);
    } catch {
        postMessage(data.export ? { exportError: true } : { error: "invalid" });
    }
};
