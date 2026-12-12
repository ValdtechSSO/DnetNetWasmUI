import { open } from "./browser/Dnet.NetWasm.DoclingLab.mjs";
import init, { convert } from "./reference/docling_wasm.js";

function normalized(text) { return text.replace(/\r\n?/g, "\n").replace(/\n$/, ""); }

async function run(file, count) {
    if (file.size > 64 * 1024 * 1024) return { error: "large" };
    const bytes = new Uint8Array(await file.arrayBuffer());
    const engine = await open();
    const managed = [], reference = [];
    let heap = 0, match = true;
    try {
        for (let i = -1; i < count; i++) {
            let left, right;
            const execute = () => {
                const start = performance.now();
                const error = engine.convert(bytes, file.name);
                if (error) throw Error(error);
                left = engine.markdown();
                if (i >= 0) managed.push(performance.now() - start);
                heap = Math.max(heap, engine.managedBytes());
            };
            const compare = () => {
                const start = performance.now();
                right = convert(bytes, file.name, "md");
                if (i >= 0) reference.push(performance.now() - start);
            };
            try {
                if (i === -1 || i % 2 === 0) { execute(); compare(); }
                else { compare(); execute(); }
            } catch (error) {
                if (error?.message === "passwordRequired" || error?.message === "legacyPasswordRequired")
                    return {error:"passwordRequired"};
                return { error: left === undefined && (i === -1 || i % 2 === 0 || right !== undefined) ? "invalid" : "refError" };
            }
            if (normalized(left) !== normalized(right)) match = false;
        }
        return { managed, reference, heap, match };
    } finally { await engine.close(); }
}

self.onmessage = async ({ data: { files, count } }) => {
    try {
        await init();
        for (const [i,file] of files.entries()) {
            let row;
            try { row = await run(file,count); } catch { row = { error: "invalid" }; }
            postMessage({ name: file.name, size: file.size, index: i+1, count, ...row });
        }
        postMessage({ done: true });
    } catch { postMessage({ failed: true }); }
};
