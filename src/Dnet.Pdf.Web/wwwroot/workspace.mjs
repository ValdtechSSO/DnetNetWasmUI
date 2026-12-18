import { open } from "./browser/DnetPdfWeb.mjs";

const ports = new Set(), log = [];
let pdf, pages;

// Only the owner has access to this channel. Participants receive a dedicated
// port whose identity and permissions cannot be changed through its messages.
self.onmessage = async ({ data, ports: [port] }) => {
    try {
        if (data.type === "load") {
            pdf = await open();
            pages = data.readOnly ? pdf.loadView(data.bytes) : pdf.load(data.bytes);
            if (!pages) throw Error("Empty PDF");
            self.postMessage({ pages });
        } else if (data.type === "connect") {
            const { author, role } = data;
            const id = pdf.connect(author, role);
            ports.add(port);
            port.onmessage = ({ data: request }) => {
                try {
                    const value = dispatch(port, id, author, role, request);
                    if (value !== undefined) port.postMessage({ seq: request.seq, value },
                        value instanceof Uint8Array ? [value.buffer] : []);
                } catch (error) {
                    port.postMessage({ seq: request?.seq, error: error.message });
                }
            };
        }
    } catch (error) {
        (port ?? self).postMessage({ fatal: error.message });
    }
};

// Transfer only independently owned arrays. A borrowed view could expose
// the rest of the buffer or detach memory still owned by the runtime.
function transferable(bytes) {
    return bytes.byteOffset === 0 && bytes.byteLength === bytes.buffer?.byteLength &&
        bytes.buffer instanceof ArrayBuffer ? bytes : new Uint8Array(bytes);
}

function dispatch(port, id, author, role, request) {
    const { type, page, scale, expected, key, change } = request;
    switch (type) {
        case "close":
            pdf.disconnect(id);
            ports.delete(port);
            port.close();
            return;
        case "read":
            return { pages, log, role, revision: log.length };
        case "find": {
            const { query, count } = request;
            if (!Number.isInteger(page) || page < 0 || !Number.isInteger(count) || count < 1 ||
                count > 8 || page + count > pages || typeof query !== "string" ||
                query.length > 256 || !query.trim() || query.trim().split(/\s+/).length > 64)
                throw Error("Invalid search");
            const [index, ...boxes] = JSON.parse(pdf.find(page, count, query));
            return { page: index ?? null, boxes, revision: log.length };
        }
        case "save":
            return transferable(pdf.save());
        case "render":
            if (!Number.isInteger(page) || page < 0 || page >= pages ||
                !Number.isFinite(scale) || scale < 0.25 || scale > 3) throw Error("Invalid page or zoom");
            return transferable(pdf.render(page, scale));
        case "commit": {
            const { action, page, text = "", thread = 0, before = "" } = change;
            if (![page, expected, thread].every(v => Number.isInteger(v) && v >= 0 && v <= 2147483647) ||
                typeof key !== "string" || key.length > 128 || !key.trim() ||
                ![action, text, before].every(v => typeof v === "string" && v.length <= 4096))
                throw Error("Invalid change");
            const number = pdf.commit(id, expected, key, action, page, text, thread, before);
            if (number === -1) throw Error("Permission denied");
            if (number === -2) throw Error("Revision conflict. Review the latest changes and retry.");
            if (number < 1) throw Error("Change rejected. Check the text, thread and request key.");
            if (number > log.length) {
                log.push({ number, author, action, page, text, thread, before });
                for (const other of ports) other.postMessage({ changed: number });
            }
            return number;
        }
        default: throw Error("Unknown request");
    }
}
