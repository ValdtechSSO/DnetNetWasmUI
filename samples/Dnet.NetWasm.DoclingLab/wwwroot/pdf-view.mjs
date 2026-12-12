// Render the original file independently of the converter. The overlay has its
// own canvas so inspecting block positions never repaints the source page.
export function pdfPreview(url, t) {
    const $ = id => document.getElementById(id);
    const dialog = $("pdf-view"), pane = $("preview"), sheet = $("sheet");
    const canvas = $("canvas"), overlay = $("overlay"), boxes = $("boxes");
    const status = $("pdf-status"), bed = $("canvas-bed");
    let session;

    function select(original) {
        $("paper").parentElement.hidden = original;
        $("pdf-panel").hidden = !original;
        $("show-pdf").setAttribute("aria-pressed", String(original));
        $("show-text").setAttribute("aria-pressed", String(!original));
    }
    $("show-pdf").onclick = () => select(true);
    $("show-text").onclick = () => select(false);

    function restore() {
        if (pane.parentElement !== dialog) return;
        $("workspace").prepend(pane);
        $("pdf-close").hidden = true;
        $("original").hidden = false;
    }
    dialog.onclose = () => {
        if (dialog.open) return;
        restore();
        if (session) $("original").focus();
    };
    $("original").onclick = () => {
        dialog.append(pane);
        $("pdf-close").hidden = false;
        $("original").hidden = true;
        dialog.showModal();
        $("pdf-close").querySelector("button").focus();
    };

    function close() {
        const old = session;
        session = undefined;
        old?.render?.cancel();
        old?.task?.destroy().catch(() => {});
        old?.worker?.terminate();
        if (dialog.open) dialog.close();
        restore();
        $("pdf-tabs").hidden = true;
        pane.querySelector("h2").hidden = false;
        select(false);
        sheet.hidden = true;
        boxes.checked = false;
        boxes.disabled = $("show-text").disabled = true;
        canvas.width = canvas.height = overlay.width = overlay.height = 0;
        $("page-num").textContent = status.textContent = "";
        $("next").disabled = $("prev").disabled = true;
    }

    function drawBoxes() {
        const page = session?.page;
        const rows = session?.blocks?.rows.filter(b => b.page === session.number && b.box) ?? [];
        boxes.disabled = !page || !rows.length;
        overlay.hidden = boxes.disabled || !boxes.checked;
        if (!page) return;
        status.textContent = boxes.checked && session.blocks?.limited ? t("limited") : "";
        if (overlay.hidden) return;
        overlay.width = canvas.width;
        overlay.height = canvas.height;
        const ctx = overlay.getContext("2d");
        ctx.strokeStyle = "#00796d"; ctx.fillStyle = "#0bc59b25"; ctx.lineWidth = 2;
        const [a,b,c,d,tx,ty] = session.viewport.transform;
        for (const {box:[left,top,right,bottom]} of rows) {
            const y1 = page.view[3]-top, y2 = page.view[3]-bottom;
            const x = a*left+c*y1+tx, y = b*left+d*y1+ty;
            const w = a*right+c*y2+tx-x, h = b*right+d*y2+ty-y;
            ctx.fillRect(x,y,w,h);
            ctx.strokeRect(x,y,w,h);
        }
    }

    async function render(number) {
        const current = session;
        if (!current?.doc || number < 1 || number > current.doc.numPages) return;
        const sequence = ++current.sequence;
        const stale = () => session !== current || sequence !== current.sequence;
        current.render?.cancel();
        current.page?.cleanup();
        current.page = undefined;
        current.number = number;
        $("page-num").textContent = number + " / " + current.doc.numPages;
        $("prev").disabled = number === 1;
        $("next").disabled = number === current.doc.numPages;
        sheet.hidden = true;
        boxes.disabled = true;
        status.textContent = t("busy");
        try {
            const page = await current.doc.getPage(number);
            if (stale()) return;
            const base = page.getViewport({ scale:1 });
            const scale = Math.min(3, 3000 / Math.max(base.width,base.height));
            const viewport = page.getViewport({scale});
            canvas.width = Math.ceil(viewport.width);
            canvas.height = Math.ceil(viewport.height);
            canvas.setAttribute("aria-label",t("page") + " " + number);
            current.render = page.render({ canvasContext:canvas.getContext("2d"), viewport });
            await current.render.promise;
            if (stale()) return;
            current.render = undefined;
            current.page = page;
            current.viewport = viewport;
            drawBoxes();
            sheet.hidden = false;
            bed.scrollTop = bed.scrollLeft = 0;
        } catch {
            if (!stale()) status.textContent = t("viewerError");
        }
    }
    $("prev").onclick = () => render(session.number-1);
    $("next").onclick = () => render(session.number+1);
    boxes.onchange = drawBoxes;

    async function open(file) {
        const current = session = {sequence:0};
        $("pdf-tabs").hidden = false;
        pane.querySelector("h2").hidden = true;
        select(true);
        status.textContent = t("busy");
        try {
            const pdf = await import("./viewer/pdf.min.mjs");
            const data = await file.arrayBuffer();
            if (session !== current) return;
            current.worker = new Worker(url,{type:"module"});
            pdf.GlobalWorkerOptions.workerPort = current.worker;
            current.task = pdf.getDocument({data, isEvalSupported:false, useWorkerFetch:false, useWasm:false,
                maxImageSize:16000000, disableAutoFetch:true, disableStream:true, disableRange:true});
            current.doc = await current.task.promise;
            if (session === current) await render(1);
        } catch {
            if (session === current) status.textContent = t("viewerError");
        }
    }

    function setBlocks(blocks) {
        if (!session) return;
        session.blocks = blocks;
        $("show-text").disabled = false;
        drawBoxes();
    }

    return {open,close,setBlocks};
}
