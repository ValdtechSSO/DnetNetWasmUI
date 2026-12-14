import { open } from "./graphics/browser/ImageGraphics.mjs";

let host, fontId = 0, axes = [];
async function render(job) {
    host ??= await open();
    const { demo, args } = job;
    if (job.photo) host.source(job.photo, 960, 540);
    if (demo === "typography" && job.fontId !== fontId) {
        const bytes = job.font ? new Uint8Array(await job.font.arrayBuffer()) : new Uint8Array();
        const count = host.loadFont(bytes);
        axes = Array.from({ length: count }, (_, i) => ({
            tag: host.axisTag(i), min: host.axisValue(i, 0), value: host.axisValue(i, 1), max: host.axisValue(i, 2)
        }));
        fontId = job.fontId;
    }
    const start = performance.now();
    const result = {};
    switch (demo) {
        case "vector":
            result.svg = host.landscape(...args);
            result.pixels = host.raster(result.svg);
            break;
        case "animation":
            result.pixels = host.frame(...args);
            break;
        case "typography":
            job.values.forEach((value, i) => host.setAxis(i, value));
            result.axes = axes;
            result.pixels = host.poster(...args);
            break;
        case "gpu":
            result.pixels = await host.filter(...args);
            result.gpu = host.usedGpu();
            break;
    }
    result.ms = performance.now() - start;
    postMessage(result, [result.pixels.buffer]);
}

self.onmessage = ({ data }) => render(data).catch(error => {
    console.error(error);
    postMessage({ failed: true });
});
