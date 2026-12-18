/** Consume a participant port once, either here or in a receiving frame. */
export function connectClient(port) {
    const pending = new Map(), listeners = new Set();
    let seq = 0, closed = false;
    function close(message = "Disconnected") {
        if (closed) return;
        closed = true;
        port.postMessage({ type: "close" });
        port.close();
        for (const task of pending.values()) task.reject(Error(message));
        pending.clear();
        listeners.clear();
    }
    port.onmessage = ({ data }) => {
        if (data.fatal) return close(data.fatal);
        if (data.changed) {
            for (const notify of listeners) notify(data.changed);
            return;
        }
        const task = pending.get(data.seq);
        if (!task) return;
        pending.delete(data.seq);
        if (data.error) task.reject(Error(data.error));
        else task.resolve(data.value);
    };
    function request(type, params = {}) {
        if (closed) return Promise.reject(Error("Disconnected"));
        return new Promise((resolve, reject) => {
            const id = ++seq;
            const timer = setTimeout(() => {
                pending.delete(id);
                reject(Error("Workspace unavailable"));
            }, 30000);
            pending.set(id, {
                resolve(value) { clearTimeout(timer); resolve(value); },
                reject(error) { clearTimeout(timer); reject(error); }
            });
            try { port.postMessage({ type, seq: id, ...params }); }
            catch (error) { clearTimeout(timer); pending.delete(id); reject(error); }
        });
    }
    return {
        read: () => request("read"),
        render: (page, scale = 1) => request("render", { page, scale }),
        find: (query, page, count = 1) => request("find", { query, page, count }),
        save: () => request("save"),
        commit: (expected, key, change) => request("commit", { expected, key, change }),
        subscribe(fn) { listeners.add(fn); return () => listeners.delete(fn); },
        close
    };
}
