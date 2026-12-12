import { open } from "./browser/Dnet.NetWasm.DoclingLab.mjs";

let session;
function block(engine, i) {
    return { kind: engine.blockKind(i), page: engine.blockPage(i) || null, text: engine.blockText(i) };
}
function chunk(engine, i) {
    return { section: engine.chunkPath(i), page: engine.chunkPage(i) || null, text: engine.chunkText(i) };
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
        const result = {};
        if (data.file) {
            const bytes = new Uint8Array(await data.file.arrayBuffer());
            const start = performance.now();
            const error = engine.convert(bytes, data.file.name);
            if (error) return postMessage({ error });
            result.markdown = engine.markdown();
            result.elapsed = performance.now() - start;
            result.blocks = preview(engine, engine.blockCount(), block);
        }
        const count = engine.split(data.words, data.overlap);
        if (count < 0) return postMessage({ ...result, error: "limit" });
        result.chunks = preview(engine, count, chunk);
        postMessage(result);
    } catch {
        postMessage({ error: "invalid" });
    }
};
