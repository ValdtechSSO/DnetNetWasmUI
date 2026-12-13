import { compare } from "./compare.mjs";

self.onmessage = async ({ data }) => {
    try {
        const result = await compare(data, update => postMessage(update));
        postMessage(result, result.results.filter(Boolean).map(r => r.pixels.buffer));
    } catch (error) {
        postMessage({ error: error.message || String(error) });
    }
};
