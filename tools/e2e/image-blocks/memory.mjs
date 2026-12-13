const instrument = `
const memories = [];
for (const name of ["instantiate", "instantiateStreaming"]) {
    const original = WebAssembly[name];
    WebAssembly[name] = async (...args) => {
        const r = await original(...args);
        const memory = (r.instance ?? r).exports.memory;
        if (memory && !memories.includes(memory)) memories.push(memory);
        return r;
    };
}
const capacity = () => memories.at(-1)?.buffer.byteLength;
`;
export const workerHook = instrument + `
const send = self.postMessage.bind(self);
self.postMessage = (data, ...args) => send({ ...data, capacity: capacity() }, ...args);
`;

export async function trackMemory(page) {
    await page.addInitScript({ content: instrument + `
        window.capacity = capacity;
        window.memories = memories;
        window.workers = [];
        window.Worker = class extends Worker {
            constructor(...args) {
                super(...args);
                workers.push(this);
                this.jobs = this.bytesSent = this.lastTransfer = 0;
                this.addEventListener("message", e => this.capacity = e.data.capacity);
            }
            postMessage(data, ...args) {
                if (data.bytes) {
                    this.jobs++;
                    this.lastTransfer = data.sharedOutput ? 0 : data.bytes.byteLength;
                    this.bytesSent += this.lastTransfer;
                }
                super.postMessage(data, ...args);
            }
        };
    ` });
}
