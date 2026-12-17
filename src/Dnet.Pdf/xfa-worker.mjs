// Optional browser host for PdfXfaScriptJob. Only use with individually trusted calculations.
// The page never evaluates source. Document strings never enter HTML.
function calculate(script) {
    "use strict";
    const send = self.postMessage.bind(self);
    self.onmessage = ({ data: { fields, target, activity } }) => {
        let required, result;
        try {
            const nodes = new Map(), root = Object.create(null);
            const parentOf = path => path.slice(0, path.lastIndexOf(".") + 1);
            const scope = parentOf(target);
            for (const [path, value] of Object.entries(fields)) {
                let parent = root, prefix = "";
                for (const step of path.split(".")) {
                    const [, name, index] = /^([^\[\]]+)\[(\d+)\]$/.exec(step);
                    prefix += (prefix ? "." : "") + step;
                    if (!nodes.has(prefix)) {
                        const node = Object.assign(Object.create(null), { name, index: Number(index), parent });
                        nodes.set(prefix, node);
                        if (!(name in parent)) parent[name] = node;
                    }
                    parent = nodes.get(prefix);
                }
                Object.defineProperty(parent, "rawValue", {
                    get() {
                        if (path === target && result !== undefined) return result;
                        if (value === null) {
                            required = path;
                            throw new Error("Unresolved field");
                        }
                        return value;
                    },
                    set(next) {
                        if (path !== target) throw new Error("Read-only input");
                        result = next;
                    }
                });
            }
            const current = nodes.get(target);
            function resolveNodes(expression) {
                const parts = expression.replace(/^(?:xfa\.form\.|\$form\.)/, "").split(".");
                const pattern = parts.map(p => p.includes("[") ? p : p + "[0]").join(".");
                let list = [];
                for (const prefix of [scope, ""]) {
                    const query = prefix + pattern;
                    if (!query.includes("[*]")) {
                        if (nodes.has(query)) list = [nodes.get(query)];
                    } else {
                        const steps = query.split(".");
                        for (const [path, node] of nodes) {
                            const actual = path.split(".");
                            if (steps.length === actual.length && steps.every((p, i) =>
                                p === actual[i] || p.endsWith("[*]") && p.slice(0,-3) === actual[i].split("[")[0]))
                                list.push(node);
                        }
                    }
                    if (list.length) break;
                }
                return Object.freeze(Object.assign(list, { item: i => list[i] ?? null }));
            }
            const form = Object.freeze({ resolveNodes, resolveNode: path => resolveNodes(path)[0] ?? null });
            const xfa = Object.freeze({ ...form, form, event: Object.freeze({ name: activity, target: current }) });
            for (const node of nodes.values()) Object.freeze(node);
            Object.freeze(root);
            for (const [name, node] of Object.entries(current.parent)) {
                if (/^[A-Za-z_$][\w$]*$/.test(name) && !(name in self) && name !== "xfa")
                    Object.defineProperty(self, name, { value: node });
            }
            const returned = script.call(current, xfa, current);
            if (required) throw new Error("Unresolved dependency");
            if (result === undefined) result = returned;
            if (typeof result === "boolean") result = Number(result);
            if (result === null) result = "";
            if ((!Number.isFinite(result) && typeof result !== "string") || String(result).length > 4096)
                throw new Error("Expected scalar");
            send({ value: String(result) });
        } catch {
            send(required ? { require: required } : { error: "Calculation failed" });
        }
    };
}

// Runs only in the opaque-origin frame. Each request gets a fresh worker and message port.
function bootstrap() {
    window.onmessage = event => {
        if (event.source !== parent || event.ports.length !== 1) return;
        window.onmessage = null;
        const port = event.ports[0];
        let worker, url, timer;
        const finish = message => {
            clearTimeout(timer);
            worker?.terminate();
            if (url) URL.revokeObjectURL(url);
            port.postMessage(message);
            port.close();
        };
        try {
            const { program, input, timeout } = event.data;
            url = URL.createObjectURL(new Blob([program], { type: "text/javascript" }));
            worker = new Worker(url);
            timer = setTimeout(() => finish({ error: "Timeout" }), timeout);
            port.onmessage = () => finish({ error: "Canceled" });
            worker.onerror = () => finish({ error: "Worker execution failed" });
            worker.onmessage = ({ data }) => finish(data);
            worker.postMessage(input);
        } catch {
            finish({ error: "Worker unavailable" });
        }
    };
}

const frameContent = '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; ' +
    'script-src \'unsafe-inline\'; worker-src blob:; connect-src \'none\'; base-uri \'none\'">' +
    '<script>(' + bootstrap.toString() + ')()</script>';

// authorize must synchronously approve the exact source and target. The request contains private data.
export async function evaluateXfa(request, { authorize, timeoutMs = 1500, signal } = {}) {
    signal?.throwIfAborted();
    if (typeof request !== "string" || request.length > 2097152 ||
        !Number.isInteger(timeoutMs) || timeoutMs < 10 || timeoutMs > 10000)
        throw new RangeError("Invalid XFA request or timeout");
    const { source, target, fields, activity = "calculate" } = JSON.parse(request);
    if (typeof source !== "string" || source.length > 16384 || typeof target !== "string" ||
        !Object.hasOwn(fields, target) || authorize?.(source, target, activity) !== true)
        throw new Error("XFA script not authorized");
    const program = '"use strict";(' + calculate.toString() + ')(function(xfa, $){\n' + source + '\n});';
    const frame = document.createElement("iframe");
    frame.hidden = true;
    frame.setAttribute("sandbox", "allow-scripts");
    frame.srcdoc = frameContent;
    const { port1, port2 } = new MessageChannel();
    let timer, cancel;
    try {
        return await new Promise((resolve, reject) => {
            cancel = () => reject(signal.reason);
            signal?.addEventListener("abort", cancel, { once: true });
            signal?.throwIfAborted();
            timer = setTimeout(() => reject(new Error("Timeout")), timeoutMs);
            port1.onmessage = ({ data }) => {
                if (typeof data?.value === "string" && data.value.length <= 4096) resolve({ value: data.value });
                else if (typeof data?.require === "string" && Object.hasOwn(fields, data.require) &&
                         fields[data.require] === null) resolve({ require: data.require });
                else reject(new Error(data?.error === "Timeout" ? "Timeout" : "XFA calculation failed"));
            };
            frame.onload = () => frame.contentWindow.postMessage(
                { program, input: { fields, target, activity }, timeout: timeoutMs }, "*", [port2]);
            document.body.append(frame);
        });
    } finally {
        clearTimeout(timer);
        signal?.removeEventListener("abort", cancel);
        port1.postMessage("stop");
        port1.close();
        port2.close();
        frame.remove();
    }
}
