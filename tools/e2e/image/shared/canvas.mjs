// Short-lived handles owned by one sample. Slot zero is the optional crop source.
export const canvases = [];
export const imageData = [];
const utf8 = new TextEncoder();
let base64Text;

export function decodeBase64(decode, text) {
    try {
        base64Text = text;
        return decode(text.length);
    } finally { base64Text = undefined; }
}

// Only a caller-released output from this host is eligible. A transfer detaches
// its old views before writing, so even a retained alias cannot modify the result.
const snapshots = new WeakSet();
export const canTransferImageData = typeof ArrayBuffer.prototype.transferToFixedLength === "function";

function copyImageData(view, width, height, released) {
    const length = width * height * 4;
    if (view.byteLength !== length) throw Error("ImageData size mismatch");
    const previous = imageData[released];
    const buffer = canTransferImageData && snapshots.has(previous) && previous.data.buffer.byteLength === length
        ? previous.data.buffer.transferToFixedLength()
        : new ArrayBuffer(length);
    const target = new Uint8Array(buffer);
    if (ArrayBuffer.isView(view)) target.set(view);
    else view.copyTo(target);
    const result = new ImageData(new Uint8ClampedArray(buffer), width, height);
    snapshots.add(result);
    return result;
}

// Borrow the JS view only during the synchronous copy into the resident
// RgbaImage. Every byte is uploaded, even when the dimensions are unchanged.
export function loadPixels(engine, bytes, width, height) {
    if (!engine.load_image_data) return engine.load(bytes, width, height);
    if (!Number.isInteger(width) || !Number.isInteger(height) || width < 0 || height < 0 ||
        width * height * 4 !== bytes.byteLength) throw RangeError("Invalid RGBA dimensions");
    const handle = imageData.push({ data: bytes, width, height }) - 1;
    try {
        engine.load_image_data(handle);
    } finally { imageData.pop(); }
}

// Export one owned JS array, without allocating a second RGBA buffer in WASM.
let snapshot;
export function readPixels(engine) {
    try {
        engine.read_pixels();
        return snapshot;
    } finally { snapshot = undefined; }
}

export const canvasImports = {
    snapshot(view) { snapshot = view.slice(); },
    encodeBase64Text(target) {
        if (ArrayBuffer.isView(target)) {
            const { read, written } = utf8.encodeInto(base64Text, target);
            if (read !== base64Text.length || written !== target.length) throw Error("Invalid Base64 text");
        } else target.set(utf8.encode(base64Text));
    },
    append(text) {
        const node = document.createElement("p");
        node.textContent = text;
        document.body.appendChild(node);
    },
    read(handle) {
        const canvas = canvases[handle];
        return imageData.push(canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height)) - 1;
    },
    data(pixels, width, height, released) {
        return imageData.push(copyImageData(pixels, width, height, released)) - 1;
    },
    copy(handle, target) {
        const { buffer, byteOffset, byteLength } = imageData[handle].data;
        if (target.byteLength !== byteLength) throw Error("ImageData size mismatch");
        target.set(new Uint8Array(buffer, byteOffset, byteLength));
    },
    width(handle) { return imageData[handle].width; },
    height(handle) { return imageData[handle].height; },
    create(width, height) {
        const canvas = document.createElement("canvas");
        canvas.width = width;
        canvas.height = height;
        return canvases.push(canvas) - 1;
    },
    crop(source, pixelWidth, pixelHeight, left, top, width, height) {
        const handle = canvasImports.create(pixelWidth, pixelHeight);
        const ctx = canvases[handle].getContext("2d");
        ctx.drawImage(canvases[source], left, top, width, height, 0, 0, width, height);
        return handle;
    },
    draw(target, source, left, top, width, height) {
        canvases[target].getContext("2d").drawImage(canvases[source], left, top, width, height, 0, 0, width, height);
    },
    put(target, pixels, width, height) {
        // putImageData consumes synchronously. A typed span can be borrowed for this call.
        const bytes = ArrayBuffer.isView(pixels) ? pixels : pixels.slice();
        const data = new ImageData(new Uint8ClampedArray(bytes.buffer, bytes.byteOffset, bytes.byteLength), width, height);
        canvases[target].getContext("2d").putImageData(data, 0, 0);
    }
};
