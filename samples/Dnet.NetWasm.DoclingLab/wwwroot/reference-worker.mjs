// The reference has its own lifetime. Closing the comparison cancels compilation
// or parsing without affecting the document held by the C# worker.
import init, { convert, version } from "./reference/docling_wasm.js";

self.onmessage = async ({ data: file }) => {
    try {
        await init();
        const bytes = new Uint8Array(await file.arrayBuffer());
        const start = performance.now();
        const markdown = convert(bytes, file.name, "md");
        const elapsed = performance.now() - start;
        postMessage({ markdown, elapsed, version: version() });
    } catch (error) {
        postMessage({ error: String(error).includes("no embedded text layer") ? "refText" : "refError" });
    }
};
