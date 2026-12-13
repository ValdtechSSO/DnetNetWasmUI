import * as canvasHost from "./canvas.mjs";
const { canvasImports, canvases } = canvasHost;
const utf8 = new TextEncoder();

// Loading, reading back the pixels, and releasing the Rust handles are outside kernelMs.
// roundTripMs includes construction, one operation, and extraction of an owned JS pixel array.
export function measureImage(rust, engine, name, args, bytes, width, height) {
    let source, result, canvas;
    const consumes = name === "selective_greyscale";
    const rgb = name === "mix_with_colour" || name.startsWith("selective_");
    const cropCanvas = name === "crop_img_browser";
    const resizeCanvas = name === "resize_img_browser";
    try {
        const start = performance.now();
        if (cropCanvas) {
            const handle = canvasImports.create(width, height);
            canvasImports.put(handle, bytes, width, height);
        } else if (engine === rust) source = new rust.PhotonImage(bytes, width, height);
        else canvasHost.loadPixels(engine, bytes, width, height);
        const resident = performance.now();
        if (cropCanvas) canvas = engine === rust ? rust.crop_img_browser(canvases[0], ...args)
            : canvases[engine.crop_img_browser(0, ...args)];
        else if (resizeCanvas) canvas = engine === rust ? rust.resize_img_browser(source, ...args)
            : canvases[engine.resize_img_browser(...args)];
        else if (engine !== rust) engine[name](...args);
        else if (name === "color_horizontal_strips" || name === "color_vertical_strips")
            rust[name](source, args[0], new rust.Rgb(args[1], args[2], args[3]));
        else if (name === "duotone")
            rust.duotone(source, new rust.Rgb(args[0], args[1], args[2]), new rust.Rgb(args[3], args[4], args[5]));
        else if (name === "monochrome_tint" || name === "duotone_tint")
            rust[name](source, new rust.Rgb(...args));
        else if (rgb) {
            const reference = new rust.Rgb(args[0], args[1], args[2]);
            if (name === "selective_color_convert")
                rust[name](source, reference, new rust.Rgb(args[3], args[4], args[5]), args[6]);
            else if (consumes) {
                rust[name](source, reference);
                source = undefined;
            } else rust[name](source, reference, args[3]);
        } else if (name.startsWith("padding_")) result = rust[name](source, args[0], new rust.Rgba(...args.slice(1)));
        else if (name === "compress") result = rust.PhotonImage.new_from_byteslice(source.get_bytes_jpeg(args[0]));
        else result = rust[name](source, ...args);
        const processed = performance.now();
        if (consumes && engine === rust) return { kernelMs: processed - resident };
        const output = result ?? source;
        const pixels = canvas ? canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height).data
            : output ? output.get_raw_pixels() : canvasHost.readPixels(engine);
        const end = performance.now();
        return {
            pixels, kernelMs: processed - resident, roundTripMs: end - start,
            width: canvas?.width ?? output?.get_width() ?? engine.imageWidth(),
            height: canvas?.height ?? output?.get_height() ?? engine.imageHeight()
        };
    } finally {
        canvases.length = 0;
        result?.free();
        source?.free();
    }
}

// Both engines start with JS inputs. Only the operation and required interop are inside kernelMs.
export function measureHelper(engine, original, [name, ...args], { w, h, bytes, other, otherWidth = w + 1, otherHeight = h + 1, png }, host = canvasHost, released) {
    const { canvasImports, canvases, imageData } = host;
    let source, second, result, data, pixels, ctx, canvas, node, handle;
    try {
        const start = performance.now();
        if (["get_image_data", "open_image", "putImageData"].includes(name)) {
            handle = canvasImports.create(w, h);
            canvas = canvases[handle];
            ctx = canvas.getContext("2d");
            // Use identical fixture setup for old and new hosts, even if their adapters differ.
            if (name !== "putImageData") ctx.putImageData(new ImageData(new Uint8ClampedArray(bytes), w, h), 0, 0);
        }
        if (name === "to_raw_pixels") {
            data = new ImageData(new Uint8ClampedArray(bytes), w, h);
            imageData.push(data);
        }
        if (name === "blend" || name === "watermark") {
            if (original) second = new engine.PhotonImage(other, otherWidth, otherHeight);
            else engine.loadOther(other, otherWidth, otherHeight);
        }
        if (!["get_image_data", "open_image", "to_raw_pixels", "create_gradient", "run",
            "base64_to_image", "base64_to_vec"].includes(name)) {
            if (original) source = new engine.PhotonImage(bytes, w, h);
            else if (name === "putImageData" && host.loadPixels) host.loadPixels(engine, bytes, w, h);
            else if ((name === "putImageData" || name === "to_image_data") && engine.load_image_data) {
                // Both paths start with fresh JS pixels. Upload every byte, reusing only the destination allocation.
                const input = new ImageData(new Uint8ClampedArray(bytes.buffer, bytes.byteOffset, bytes.byteLength), w, h);
                engine.load_image_data(imageData.push(input) - 1);
            } else engine.load(bytes, w, h);
        }
        const resident = performance.now();
        switch (name) {
            case "base64_to_vec":
            case "base64_to_image": {
                // Both timers start with the JS string. Older hosts take UTF-16 strings directly.
                const input = args[0] ?? png;
                const output = original ? engine[name](input) : host.decodeBase64
                    ? host.decodeBase64(engine[name], input)
                    : engine[name](host.utf8Base64 ? utf8.encode(input) : input);
                if (name === "base64_to_vec") pixels = output;
                else result = output;
                break;
            }
            case "run": engine.run(); break;
            case "get_image_data": data = original ? engine[name](canvas, ctx) : imageData[engine[name](handle)]; break;
            case "open_image": result = original ? engine[name](canvas, ctx) : engine[name](handle); break;
            case "to_raw_pixels": pixels = engine[name](original ? data : 0); break;
            case "to_image_data":
                if (original) data = engine[name](source);
                else if (host.canTransferImageData && released)
                    data = imageData[engine[name](imageData.push(released))];
                else data = imageData[engine[name]()];
                source = undefined;
                break;
            case "putImageData":
                if (original) engine[name](canvas, ctx, source);
                else engine[name](handle);
                source = undefined;
                break;
            case "create_gradient": result = engine[name](w, h); break;
            case "blend":
                if (original) engine.blend(source, second, ...args);
                else engine.blend(...args);
                break;
            case "watermark":
                if (original) engine.watermark(source, second, BigInt(args[0]), BigInt(args[1]));
                else engine.watermark(...args);
                break;
            default:
                if (original) engine[name](source, ...args);
                else engine[name](...args);
        }
        const processed = performance.now();
        if (name === "run") {
            node = document.body.lastElementChild;
            if (node?.tagName !== "P") throw Error("Missing startup paragraph");
            pixels = new TextEncoder().encode(node.textContent);
        } else if (name === "putImageData") data = ctx.getImageData(0, 0, w, h);
        const output = result ?? source;
        pixels ??= data?.data ?? (original ? output.get_raw_pixels()
            : host.readPixels ? host.readPixels(engine) : engine.pixels());
        const end = performance.now();
        if (name !== "run" && name !== "base64_to_vec") {
            const width = data?.width ?? output?.get_width() ?? engine.imageWidth();
            const height = data?.height ?? output?.get_height() ?? engine.imageHeight();
            if (width !== w || height !== h) throw Error(name + " returned unexpected dimensions");
        }
        return { pixels, kernelMs: processed - resident, roundTripMs: end - start,
            snapshot: !original && name === "to_image_data" ? data : undefined };
    } finally {
        source?.free();
        result?.free();
        node?.remove();
        second?.free();
        imageData.length = canvases.length = 0;
    }
}
