// Loaded only for the first overlay. Each dialog owns an independent SceneLayers instance.
import { open } from "./Dnet.Image.EditorLayers.mjs";

export async function createLayers(state, onChange, onMove, staged = null) {
    const { board } = state;
    let canvas = staged ?? state.canvas;
    let backdrop = false, items = [], geometry = [];
    const { width, height } = canvas;
    let ctx = canvas.getContext("2d");
    const photo = document.createElement("canvas");
    const tile = document.createElement("canvas");
    const paint = (x, y, w, h, rgba) => {
        if (tile.width !== w) tile.width = w;
        if (tile.height !== h) tile.height = h;
        const copy = rgba.slice();
        const bytes = new Uint8ClampedArray(copy.buffer, copy.byteOffset, copy.byteLength);
        tile.getContext("2d").putImageData(new ImageData(bytes, w, h), 0, 0);
        ctx.clearRect(x, y, w, h);
        if (!backdrop) ctx.drawImage(photo, x, y, w, h, x, y, w, h);
        ctx.drawImage(tile, x, y);
        if (w * h > 1048576) tile.width = 0;
    };
    const host = await open({modules: {overlay: {paint}}});
    try {
        host.startLayers(width, height);
        photo.width = width;
        photo.height = height;
        photo.getContext("2d").drawImage(canvas, 0, 0);
    } catch (error) {
        await host.close();
        throw error;
    }

    function background(enabled) {
        const pixels = enabled ? new Uint8Array(photo.getContext("2d").getImageData(0,0,width,height).data.buffer)
            : new Uint8Array();
        host.background(pixels);
        backdrop = enabled;
    }
    let gesture;
    const position = event => {
        const rect = canvas.getBoundingClientRect();
        return [Math.round((event.clientX - rect.left) * width / rect.width),
            Math.round((event.clientY - rect.top) * height / rect.height)];
    };
    function start(event) {
        if (!state.layerEditing || gesture || event.button !== 0 || !event.isPrimary) return;
        const [px, py] = position(event);
        const [index, x, y] = host.hit(px, py, state.selectedLayer);
        if (index === undefined) return;
        event.preventDefault();
        event.stopPropagation();
        board.setPointerCapture(event.pointerId);
        gesture = {id:event.pointerId, px, py, index, x, y, left:x, top:y, frame:0};
    }
    function render(g) {
        g.frame = 0;
        // Keep the full-resolution drag local. The thumbnail refreshes on commit.
        host.move(g.index, g.left, g.top);
    }
    function move(event) {
        const g = gesture;
        if (!g || g.id !== event.pointerId) return;
        const [px, py] = position(event);
        g.left = Math.max(0, Math.min(width - 1, g.x + px - g.px));
        g.top = Math.max(0, Math.min(height - 1, g.y + py - g.py));
        if (!g.frame) g.frame = requestAnimationFrame(() => render(g));
    }
    function finish(event) {
        const g = gesture;
        if (!g || (event && g.id !== event.pointerId)) return;
        const commit = event?.type === "pointerup";
        if (commit) move(event);
        if (g.frame) cancelAnimationFrame(g.frame);
        gesture = null;
        if (board.hasPointerCapture(g.id)) board.releasePointerCapture(g.id);
        if (!commit) { g.left = g.x; g.top = g.y; }
        render(g);
        if (commit) onMove(g.index, g.left, g.top);
    }

    const events = {pointerdown:start, pointermove:move, pointerup:finish, pointercancel:finish, lostpointercapture:finish};
    for (const [name, handler] of Object.entries(events)) board.addEventListener(name, handler, true);
    return {
        photo,
        cancel() { finish(); },
        save() { finish(); saveFile(photo, items, geometry, state.unadjusted); },
        refresh() {
            if (backdrop) background(true);
            host.redraw();
        },
        activate() {
            canvas = state.canvas;
            canvas.width = width;
            canvas.height = height;
            ctx = canvas.getContext("2d");
            ctx.drawImage(staged, 0, 0);
            staged.width = 0;
            staged = null;
        },
        update(sources, values) {
            finish();
            host.begin();
            let blend = false;
            for (let i=0; i<sources.length; i++) {
                const k = 8*i;
                host.add(sources[i], !!values[k], values[k+1], values[k+2], values[k+3], !!values[k+4],
                    values[k+5], values[k+6], !!values[k+7]);
                blend ||= !!values[k+4] && !!values[k+6];
            }
            if (blend !== backdrop) background(blend);
            host.commit();
            items = [...sources];
            geometry = Array.from(values);
            if (!staged) onChange();
        },
        close() {
            if (gesture?.frame) cancelAnimationFrame(gesture.frame);
            if (gesture && board.hasPointerCapture(gesture.id)) board.releasePointerCapture(gesture.id);
            gesture = null;
            for (const [name, handler] of Object.entries(events)) board.removeEventListener(name, handler, true);
            photo.width = tile.width = 0;
            void host.close();
        }
    };
}

// A small, bounded UTF-8 header followed by the working RGBA frame and optional base photo.
// No HTML, URLs, external fonts or executable SVG are accepted from a project.
const maxHeader = 4 * 1024 * 1024;
export function saveFile(canvas, sources, geometry, unadjusted) {
    const {width,height} = canvas;
    const header = new TextEncoder().encode(JSON.stringify({version:1,width,height,sources,geometry,adjusted:!!unadjusted}));
    if (header.length > maxHeader) throw Error("Project metadata exceeds 4 MiB.");
    const prefix = new DataView(new ArrayBuffer(8));
    prefix.setUint32(0,0x444e494d);
    prefix.setUint32(4,header.length,true);
    const pixels = canvas.getContext("2d").getImageData(0,0,width,height).data;
    const parts = [prefix, header, pixels];
    if (unadjusted) parts.push(unadjusted.getContext("2d").getImageData(0,0,width,height).data);
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob(parts, {type:"application/octet-stream"}));
    link.download = "DnetImage.dnetimage";
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 5000);
}

export async function readFile(file, stamps) {
    const invalid = () => { throw Error("Unsupported or damaged project."); };
    if (file.size < 8 || file.size > 8 + maxHeader + 134217728) invalid();
    const prefix = new DataView(await file.slice(0,8).arrayBuffer());
    const length = prefix.getUint32(4,true);
    if (prefix.getUint32(0) !== 0x444e494d || length > maxHeader) invalid();
    const {version,width,height,sources,geometry,adjusted} = JSON.parse(await file.slice(8,8+length).text());
    if (version !== 1 || !Number.isInteger(width) || !Number.isInteger(height) || width < 1 || height < 1 ||
        width > 16384 || height > 16384 || width*height > 16777216 || typeof adjusted !== "boolean" ||
        file.size !== 8 + length + width*height*(adjusted ? 8 : 4) ||
        !Array.isArray(sources) || sources.length > 16 || !Array.isArray(geometry) ||
        geometry.length !== sources.length * 8 || !geometry.every(Number.isSafeInteger)) invalid();
    const result = [sources.length];
    for (let i=0;i<sources.length;i++) {
        const [text,x,y,w,visible,opacity,mode,mask] = geometry.slice(i*8,i*8+8);
        const source = sources[i];
        if (typeof source !== "string" || !source.length || source.length > (text ? 120 : 65536) ||
            ![text,visible,mask].every(v => v === 0 || v === 1) || x < 0 || y < 0 || x >= width || y >= height ||
            w < 1 || w > Math.min(8192,width) || opacity < 0 || opacity > 100 || mode < 0 || mode > 3) invalid();
        const preset = text ? -1 : stamps.indexOf(source);
        if (!text && preset < 0) invalid();
        result.push(source,preset,x,y,w,visible,opacity,mode,mask);
    }
    async function frame(offset) {
        const canvas = document.createElement("canvas");
        canvas.width = width;
        canvas.height = height;
        const pixels = new Uint8ClampedArray(await file.slice(offset,offset+width*height*4).arrayBuffer());
        canvas.getContext("2d").putImageData(new ImageData(pixels,width,height),0,0);
        return canvas;
    }
    const base = await frame(8+length);
    const unadjusted = adjusted ? await frame(8+length+width*height*4) : null;
    result.push(adjusted ? 1 : 0);
    return {base,sources,geometry,result,unadjusted};
}
