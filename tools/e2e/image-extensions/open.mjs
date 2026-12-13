import { open as openModule } from "./browser/ImageExtensions.mjs";

// A canvas preview can lose low bits and hidden RGB. Keep full-range samples in an independent backing store.
export function open() {
    const surfaces = [];
    const rgba16 = {
        create(width, height) {
            return surfaces.push({ width, height, pixels: new Uint16Array(width * height * 4) }) - 1;
        },
        read(id) {
            const { width, height, pixels } = surfaces[id];
            return surfaces.push({ width, height, pixels: pixels.slice() }) - 1;
        },
        width(id) { return surfaces[id].width; },
        height(id) { return surfaces[id].height; },
        copy(id, target) {
            const bytes = new Uint8Array(surfaces[id].pixels.buffer);
            if (target.byteLength !== bytes.length) throw Error("Unexpected RGBA16 destination length");
            target.set(bytes);
        },
        put(id, view, width, height) {
            const target = surfaces[id];
            const bytes = new Uint8Array(target.pixels.buffer);
            if (view.byteLength !== width * height * 8) throw Error("Unexpected RGBA16 source length");
            if (width === target.width && height <= target.height) {
                if (ArrayBuffer.isView(view)) bytes.set(view);
                else view.copyTo(bytes.subarray(0, view.byteLength));
                return;
            }
            const input = view.slice();
            const row = Math.min(target.width, width) * 8;
            for (let y = 0; y < Math.min(height, target.height); y++)
                bytes.set(input.subarray(y * width * 8, y * width * 8 + row), y * target.width * 8);
        }
    };
    return openModule({ modules: { rgba16 } });
}
