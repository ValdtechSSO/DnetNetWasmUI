export async function showPdf(file, blocks, url, t) {
    const $ = id => document.getElementById(id);
    const dialog = $("pdf-view"), canvas = $("canvas"), status = $("pdf-status");
    dialog.showModal();
    let worker, task, pageNumber = 1, renderTask, sequence = 0;
    status.textContent = t("busy");
    canvas.hidden = true;
    $("boxes").checked = true;
    $("page-num").textContent = "";
    $("next").disabled = $("prev").disabled = true;
    dialog.onclose = () => {
        sequence++;
        renderTask?.cancel();
        task?.destroy().catch(() => {});
        worker?.terminate();
        canvas.width = canvas.height = 0;
        $("next").onclick = $("prev").onclick = $("boxes").onchange = null;
    };
    try {
        const pdf = await import("./viewer/pdf.min.mjs");
        const data = await file.arrayBuffer();
        if (!dialog.open) return;
        worker = new Worker(url,{ type:"module" });
        pdf.GlobalWorkerOptions.workerPort = worker;
        task = pdf.getDocument({ data, isEvalSupported:false, useWorkerFetch:false, useWasm:false,
            maxImageSize:16000000, disableAutoFetch:true, disableStream:true, disableRange:true });
        const doc = await task.promise;
        if (!dialog.open) return;
        async function render() {
            const current = ++sequence;
            renderTask?.cancel();
            $("page-num").textContent = pageNumber + " / " + doc.numPages;
            $("prev").disabled = pageNumber <= 1;
            $("next").disabled = pageNumber >= doc.numPages;
            try {
                const page = await doc.getPage(pageNumber);
                if (current !== sequence) return;
                const base = page.getViewport({ scale:1 });
                const scale = Math.min(2, 2300 / Math.max(base.width,base.height));
                const viewport = page.getViewport({scale});
                canvas.width = viewport.width;
                canvas.height = viewport.height;
                const ctx = canvas.getContext("2d");
                renderTask = page.render({ canvasContext:ctx, viewport });
                await renderTask.promise;
                if (current !== sequence) return;
                if ($("boxes").checked) {
                    ctx.strokeStyle = "#00796d"; ctx.fillStyle = "#0bc59b25"; ctx.lineWidth = 2;
                    for (const block of blocks.rows) {
                        if (block.page !== pageNumber || !block.box) continue;
                        const [l,top,r,b] = block.box;
                        const [a,c,d,e,tx,ty] = viewport.transform;
                        const y1 = page.view[3]-top, y2 = page.view[3]-b;
                        const x = a*l+d*y1+tx, y = c*l+e*y1+ty;
                        const right = a*r+d*y2+tx, bottom = c*r+e*y2+ty;
                        ctx.fillRect(x,y,right-x,bottom-y);
                        ctx.strokeRect(x,y,right-x,bottom-y);
                    }
                }
                canvas.hidden = false;
                status.textContent = blocks.limited ? t("limited") : "";
                page.cleanup();
            } catch { if (sequence === current) status.textContent = t("viewerError"); }
        }
        $("prev").onclick = () => { pageNumber--; render(); };
        $("next").onclick = () => { pageNumber++; render(); };
        $("boxes").onchange = render;
        await render();
    } catch { status.textContent = t("viewerError"); }
}
