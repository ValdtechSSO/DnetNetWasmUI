export { mountViewer, mountEditor } from "./panel.mjs";

/** Create an editable workspace or an isolated read-only viewer. The original bytes remain usable. */
export async function createWorkspace(bytes, { readOnly = false } = {}) {
    if (typeof readOnly !== "boolean") throw Error("Invalid workspace mode");
    if (!(bytes instanceof Uint8Array) || bytes.length > 64*1024*1024 ||
        !new TextDecoder().decode(bytes.subarray(0, 1024)).includes("%PDF-"))
        throw Error("Expected a PDF up to 64 MiB");
    const worker = new Worker(new URL("./workspace.mjs", import.meta.url), { type: "module" });
    let closed = false;
    const close = () => { closed = true; worker.terminate(); };
    let timer;
    try {
        await new Promise((resolve, reject) => {
            timer = setTimeout(() => reject(Error("PDF load timed out")), 30000);
            worker.onerror = event => reject(Error(event.message));
            worker.onmessage = ({ data }) => data.fatal ? reject(Error(data.fatal)) : resolve();
            const copy = new Uint8Array(bytes);
            worker.postMessage({ type: "load", bytes: copy, readOnly }, [copy.buffer]);
        });
    } catch (error) {
        close();
        throw error;
    } finally { clearTimeout(timer); }
    return {
        connect(author, role = "viewer") {
            if (closed) throw Error("Workspace closed");
            if (readOnly && role !== "viewer") throw Error("Read-only workspace");
            if (typeof author !== "string" || !author.trim() || author.length > 128 ||
                /[\x00-\x1f\x7f-\x9f]/.test(author) || !["viewer", "reviewer", "editor"].includes(role))
                throw Error("Invalid participant");
            const { port1, port2 } = new MessageChannel();
            worker.postMessage({ type: "connect", author, role }, [port1]);
            return port2;
        },
        close
    };
}

export { connectClient } from "./client.mjs";
