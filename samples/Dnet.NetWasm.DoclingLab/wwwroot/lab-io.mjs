import { open as openModule } from "./browser/Dnet.NetWasm.DoclingLab.mjs";

// A synchronous WASM call owns the window or output list for its duration.
// Never retain a view into managed memory after the import returns.
let archive, reader, parts, preview;
const doclingIO = {
    read(offset, target) {
        const chunk = archive.slice(offset, offset + target.byteLength);
        const bytes = new Uint8Array(reader.readAsArrayBuffer(chunk));
        if (bytes.length !== target.byteLength) throw Error("Incomplete archive read");
        target.set(bytes);
    },
    // Only the independent JS copy may escape this synchronous import.
    copyPreview(view) {
        preview = view.slice();
    },
    append(view) {
        parts.push(new Blob([view.slice()]));
    }
};

export function open() {
    return openModule({modules: {doclingIO}});
}

export function canSeek(file) {
    return typeof FileReaderSync === "function" && /\.(docx|xlsx|pptx|odt|ods|odp|epub|pdf|txt|text|csv|tsv)$/i.test(file.name);
}

export function readArchive(engine, file) {
    reader ??= new FileReaderSync();
    archive = file;
    try { return engine.convertPackage(file.size,file.name); }
    finally { archive = undefined; }
}

export function previewPage(engine, number, limit, exportQuality = 0) {
    try {
        if (exportQuality) engine.referencePage(number, exportQuality);
        else engine.previewPage(number, limit);
        if (!preview) throw Error("Missing preview pixels");
        return preview;
    } finally { preview = undefined; }
}

export function beginBatch(engine) {
    parts = [];
    engine.beginBatch();
}

export function endBatch(engine) {
    try {
        engine.endBatch();
        return new Blob(parts,{type:"application/zip"});
    } finally { parts = undefined; }
}

export function jsonBlob(engine, extended) {
    parts = [];
    try {
        engine.writeJson(extended);
        return new Blob(parts,{type:"application/json"});
    } finally { parts = undefined; }
}
