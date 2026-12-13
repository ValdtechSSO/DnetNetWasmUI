// Restrict the decoder to a single bounded PNG. The browser validates the actual image data.
async function decodeReference(file) {
    if (file.size > 16*1024*1024) throw RangeError();
    const header = new DataView(await file.arrayBuffer());
    if (header.getUint32(0) !== 0x89504e47 || header.getUint32(4) !== 0x0d0a1a0a ||
        header.getUint32(8) !== 13 || header.getUint32(12) !== 0x49484452) throw Error();
    const w = header.getUint32(16), h = header.getUint32(20);
    if (!w || !h || w > 8192 || h > 8192 || w*h > 16000000) throw RangeError();
    for (let offset=33; offset+12<=header.byteLength; offset+=header.getUint32(offset)+12) {
        const type = header.getUint32(offset+4);
        if (type === 0x6163544c || type === 0x49484452) throw Error(); // acTL or another IHDR
        if (type === 0x49454e44) return createImageBitmap(file);
    }
    throw Error();
}

export function visualCompare(t, save, superimpose) {
    const $ = id => document.getElementById(id);
    const original = $("source-page"), external = $("reference-page"), image = $("native-page");
    const map = $("pixel-map"), threshold = $("pixel-threshold"), output = $("pixel-summary");
    const pair = $("page-images"), side = $("side-by-side"), diff = $("pixel-diff");
    const picker = $("reference-file"), reset = $("reset-reference"), download = $("save-map");
    let bitmap, mode, page, generation = 0, frame, deltas, maximum;

    function clearMap() {
        cancelAnimationFrame(frame);
        deltas = undefined;
        map.width = map.height = 0;
        download.disabled = true;
        output.textContent = "";
        delete output.dataset.changed;
    }
    function pending() {
        generation++;
        clearMap();
        $("load-reference").disabled = reset.disabled = diff.disabled = $("wipe").disabled = true;
        image.hidden = true;
        $("reference-status").textContent = "";
    }
    function close() {
        pending();
        bitmap?.close();
        bitmap = undefined;
        original.width = original.height = external.width = external.height = 0;
        reset.hidden = true;
        threshold.value = 0;
        map.classList.remove("full");
        $("pixel-zoom").setAttribute("aria-pressed","false");
        choose("side");
    }
    function present() {
        clearMap();
        const {width:w,height:h} = original;
        const label = t(bitmap ? "externalPage" : "initialPage");
        original.hidden = !!bitmap;
        external.hidden = reset.hidden = !bitmap;
        const size = w+" × "+h+" px";
        $("reference-label").textContent = label+" · "+(bitmap ? bitmap.width+" × "+bitmap.height+" px" : size);
        $("reveal-label").textContent = label;
        $("render-label").textContent = t("renderedPage")+" · "+size;
        $("reference-status").textContent = "";
        if (bitmap) {
            external.width = w;
            external.height = h;
            const ctx = external.getContext("2d",{willReadFrequently:true});
            ctx.fillStyle = "white";
            ctx.fillRect(0,0,w,h);
            ctx.drawImage(bitmap,0,0,w,h);
            if (bitmap.width !== w || bitmap.height !== h)
                $("reference-status").textContent = t("resized")+" "+size;
        } else external.width = external.height = 0;
        $("load-reference").disabled = reset.disabled = diff.disabled = $("wipe").disabled = false;
        choose(mode);
    }
    function ready(data) {
        page = data.native;
        original.width = data.width;
        original.height = data.height;
        const rgba = new Uint8ClampedArray(data.original.buffer,data.original.byteOffset,data.original.byteLength);
        // Rotated rasters can have transparent edges. Match the white backing
        // used when decoding the rendered PNG and any external reference.
        const ctx = original.getContext("2d",{willReadFrequently:true});
        ctx.putImageData(new ImageData(rgba,data.width,data.height),0,0);
        ctx.globalCompositeOperation = "destination-over";
        ctx.fillStyle = "white";
        ctx.fillRect(0,0,data.width,data.height);
        ctx.globalCompositeOperation = "source-over";
        present();
    }
    $("load-reference").onclick = () => picker.click();
    picker.onchange = async () => {
        const [file] = picker.files;
        picker.value = "";
        if (!file) return;
        const id = ++generation;
        try {
            const next = await decodeReference(file);
            if (generation !== id) return next.close();
            bitmap?.close();
            bitmap = next;
            present();
        } catch {
            if (generation === id) $("reference-status").textContent = t("referenceError");
        }
    };
    reset.onclick = () => {
        generation++;
        bitmap?.close();
        bitmap = undefined;
        present();
    };

    // Keep one byte per pixel between threshold changes. Limit readbacks to small strips.
    function drawMap() {
        cancelAnimationFrame(frame);
        const limit = threshold.valueAsNumber;
        threshold.nextElementSibling.value = limit;
        if (mode !== "diff" || diff.disabled) return;
        output.textContent = t("busy");
        delete output.dataset.changed;
        download.disabled = true;
        frame = requestAnimationFrame(() => compute(limit));
    }
    function compute(limit) {
        const w = original.width, h = original.height;
        const read = !deltas;
        const values = deltas ?? new Uint8Array(w*h);
        const ctx = map.getContext("2d",{willReadFrequently:true});
        const source = (bitmap ? external : original).getContext("2d");
        if (read) {
            map.width = w;
            map.height = h;
            ctx.fillStyle = "white";
            ctx.fillRect(0,0,w,h);
            ctx.drawImage(image,0,0);
            maximum = 0;
        }
        let count = 0, y = 0;
        function paint() {
            const started = performance.now();
            while (y<h) {
                const rows = Math.min(64,h-y);
                const strip = read ? ctx.getImageData(0,y,w,rows) : ctx.createImageData(w,rows);
                const a = read ? source.getImageData(0,y,w,rows).data : null, b = strip.data;
                for (let i=0,j=y*w; i<b.length; i+=4,j++) {
                    if (read) {
                        values[j] = Math.max(Math.abs(a[i]-b[i]),Math.abs(a[i+1]-b[i+1]),Math.abs(a[i+2]-b[i+2]));
                        maximum = Math.max(maximum,values[j]);
                    }
                    const changed = values[j]>limit;
                    if (changed) count++;
                    b[i] = changed ? 255 : 25;
                    b[i+1] = changed ? 231-values[j]*.8 : 33;
                    b[i+2] = changed ? 44 : 45;
                    b[i+3] = 255;
                }
                ctx.putImageData(strip,0,y);
                y += rows;
                if (y<h && performance.now()-started>10) {
                    frame = requestAnimationFrame(paint);
                    return;
                }
            }
            deltas = values;
            const locale = document.documentElement.lang;
            const percent = (count/values.length).toLocaleString(locale,{style:"percent",maximumSignificantDigits:4});
            output.textContent = t("changed")+" · "+count.toLocaleString(locale)+" / "+values.length.toLocaleString(locale)
                +" ("+percent+") · Δmax "+maximum;
            output.dataset.changed = count;
            download.disabled = false;
        }
        paint();
    }
    function choose(next) {
        mode = next;
        cancelAnimationFrame(frame);
        side.setAttribute("aria-pressed",String(next === "side"));
        diff.setAttribute("aria-pressed",String(next === "diff"));
        pair.hidden = next === "diff";
        map.hidden = $("pixel-controls").hidden = !pair.hidden;
        superimpose(next === "wipe");
        if (next === "diff") drawMap();
    }
    side.onclick = () => choose("side");
    $("wipe").onclick = () => choose(mode === "wipe" ? "side" : "wipe");
    diff.onclick = () => choose("diff");
    threshold.oninput = drawMap;
    $("pixel-zoom").onclick = () => {
        $("pixel-zoom").setAttribute("aria-pressed",String(map.classList.toggle("full")));
    };
    download.onclick = () => {
        const id = generation;
        map.toBlob(blob => {
            if (blob && generation === id) save(blob,"-"+page+"-diff.png");
        });
    };
    close();
    return {ready,pending,close};
}
