// Render the original file independently of the converter. Interactive areas
// sit above the canvas so inspecting blocks never repaints the source page.
export function pdfPreview(url, t, requestBoxes, pickBlock, updateSelection) {
    const $ = id => document.getElementById(id);
    const dialog = $("pdf-view"), pane = $("preview"), sheet = $("sheet");
    const canvas = $("canvas"), overlay = $("overlay"), boxes = $("boxes");
    const status = $("pdf-status"), bed = $("canvas-bed");
    let session;
    const fit = $("fit");
    const pageNumber = $("page-num"), jump = $("page-jump");

    function endJump() {
        jump.hidden = true;
        jump.removeAttribute("aria-invalid");
        pageNumber.hidden = false;
    }

    pageNumber.onclick = () => {
        jump.value = String(session.number);
        jump.hidden = false;
        pageNumber.hidden = true;
        jump.focus();
        jump.select();
    };
    jump.onblur = endJump;
    jump.oninput = () => jump.removeAttribute("aria-invalid");
    jump.onkeydown = event => {
        if (event.key !== "Enter" && event.key !== "Escape") return;
        event.preventDefault();
        if (event.key === "Enter") {
            const number = Number(jump.value);
            if (!/^\d+$/.test(jump.value) || number < 1 || number > session.doc.numPages) {
                jump.setAttribute("aria-invalid","true");
                jump.select();
                return;
            }
            if (number !== session.number) {
                clearSelection();
                render(number);
            }
        }
        endJump();
        pageNumber.focus();
    };

    function select(original) {
        $("paper").parentElement.hidden = original;
        $("pdf-panel").hidden = !original;
        $("show-pdf").setAttribute("aria-pressed", String(original));
        $("show-text").setAttribute("aria-pressed", String(!original));
        showScale();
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
        if (session && !dialog.returnValue) $("original").focus();
    };
    $("original").onclick = () => {
        dialog.returnValue = "";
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
        canvas.width = canvas.height = 0;
        overlay.replaceChildren();
        overlay.hidden = true;
        fit.setAttribute("aria-pressed","false");
        sheet.classList.remove("fit");
        endJump();
        pageNumber.disabled = true;
        pageNumber.textContent = status.textContent = "";
        $("next").disabled = $("prev").disabled = true;
    }

    function showScale() {
        $("scale").textContent = !$("pdf-panel").hidden && sheet.classList.contains("fit")
            ? "Auto" : sheet.style.width || "100%";
    }

    fit.onclick = () => {
        fit.setAttribute("aria-pressed",String(sheet.classList.toggle("fit")));
        showScale();
        bed.scrollTop = bed.scrollLeft = 0;
    };

    function drawBoxes() {
        const current = session;
        const page = current?.page;
        const rows = current?.rows ?? [];
        boxes.disabled = !page || !rows.length;
        overlay.hidden = boxes.disabled || !boxes.checked;
        overlay.replaceChildren();
        if (!page) return;
        status.textContent = "";
        if (overlay.hidden) return;
        const [a,b,c,d,tx,ty] = current.viewport.transform;
        const nodes = document.createDocumentFragment();
        let omitted = false;
        for (const {index,box} of rows) {
            const active = index >= current.first && index <= current.last;
            if (nodes.childElementCount >= 500 && !(active && index === current.first)) {
                omitted = true;
                continue;
            }
            // Dnet coordinates start at the top left of the unrotated crop.
            // Apply the PDF.js viewport, including rotation, before scaling to CSS.
            const [left,top,right,bottom] = active && current.hit ? current.hit : box;
            const x1 = page.view[0]+left, x2 = page.view[0]+right;
            const y1 = page.view[3]-top, y2 = page.view[3]-bottom;
            const px = a*x1+c*y1+tx, py = b*x1+d*y1+ty;
            const qx = a*x2+c*y2+tx, qy = b*x2+d*y2+ty;
            const x = Math.max(0,Math.min(px,qx)), y = Math.max(0,Math.min(py,qy));
            const w = Math.min(canvas.width,Math.max(px,qx))-x, h = Math.min(canvas.height,Math.max(py,qy))-y;
            if (!(w > 0 && h > 0)) continue;
            const button = document.createElement("button");
            button.type = "button";
            button.dataset.index = index;
            button.title = t("block") + " " + (index+1);
            button.setAttribute("aria-label",button.title);
            button.setAttribute("aria-pressed",String(active));
            button.style.left = x/canvas.width*100+"%";
            button.style.top = y/canvas.height*100+"%";
            button.style.width = w/canvas.width*100+"%";
            button.style.height = h/canvas.height*100+"%";
            button.tabIndex = -1;
            nodes.append(button);
        }
        overlay.append(nodes);
        if (omitted) status.textContent = t("limitedAreas");
        const selected = overlay.querySelector('[aria-pressed="true"]');
        const tabStop = selected ?? overlay.firstElementChild;
        if (tabStop) tabStop.tabIndex = 0;
        if (current.reveal && selected) {
            current.reveal = false;
            const rect = selected.getBoundingClientRect(), frame = bed.getBoundingClientRect();
            bed.scrollTop += rect.top - frame.top - Math.max(8,(frame.height-rect.height)/2);
            bed.scrollLeft += rect.left - frame.left - Math.max(8,(frame.width-rect.width)/2);
        }
    }

    overlay.onkeydown = event => {
        const button = event.target;
        const next = { ArrowRight:button.nextElementSibling, ArrowDown:button.nextElementSibling,
            ArrowLeft:button.previousElementSibling, ArrowUp:button.previousElementSibling,
            Home:overlay.firstElementChild, End:overlay.lastElementChild }[event.key];
        if (!next?.focus) return;
        event.preventDefault();
        button.tabIndex = -1;
        next.tabIndex = 0;
        next.focus();
    };
    overlay.onclick = event => {
        const index = Number(event.target.dataset.index);
        if (!Number.isInteger(index)) return;
        if (session.first !== index) session.hit = undefined;
        session.first = session.last = index;
        session.reveal = false;
        drawBoxes();
        if (dialog.open) { dialog.close("block"); restore(); }
        pickBlock(index);
    };

    function loadBoxes() {
        const current = session;
        if (!current?.blocks || !current.number) return;
        if (current.blocks.limited) {
            requestBoxes(current.number);
            return;
        }
        current.rows = [];
        current.blocks.rows.forEach((row,index) => {
            if (row.page === current.number && row.box) current.rows.push({index,box:row.box});
        });
        drawBoxes();
    }

    function setPageBoxes(number, values) {
        if (session?.number !== number) return;
        session.rows = [];
        for (let i=0; i<values.length; i+=5)
            session.rows.push({index:values[i],box:values.slice(i+1,i+5)});
        drawBoxes();
    }

    function locate(page, first, last = first, hit) {
        if (!session) return;
        select(true);
        session.destination = undefined;
        session.first = first;
        session.last = last;
        session.hit = hit;
        session.reveal = true;
        boxes.checked = true;
        if (session.number !== page) {
            if (session.doc) render(page);
            else session.pending = page;
        } else drawBoxes();
    }

    function clearHit() {
        if (!session?.hit) return;
        session.hit = undefined;
        drawBoxes();
    }

    function clearSelection() {
        if (!session) return;
        session.first = session.last = undefined;
        session.destination = undefined;
        session.hit = undefined;
        session.pending = undefined;
        session.reveal = false;
        updateSelection();
        drawBoxes();
    }

    function goToBookmark(entry) {
        if (!session || (session.doc && entry.page > session.doc.numPages)) return;
        select(true);
        clearSelection();
        session.destination = entry;
        if (!session.doc) session.pending = entry.page;
        else if (session.page && session.number === entry.page) scrollToDestination(session);
        else if (session.number !== entry.page || !session.render) render(entry.page);
    }

    function scrollToDestination(current) {
        const target = current.destination;
        current.destination = undefined;
        bed.scrollTop = bed.scrollLeft = 0;
        if (!target || target.page !== current.number || (target.left == null && target.top == null)) return;
        const [a,b,c,d,tx,ty] = current.viewport.transform;
        const x = current.page.view[0] + (target.left ?? 0);
        const y = current.page.view[3] - (target.top ?? 0);
        // Use the display transform so rotated and cropped pages agree with the overlay.
        if (a ? target.left != null : target.top != null)
            bed.scrollLeft = (a*x + c*y + tx) * canvas.clientWidth / canvas.width - 12;
        if (b ? target.left != null : target.top != null)
            bed.scrollTop = (b*x + d*y + ty) * canvas.clientHeight / canvas.height - 12;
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
        current.rows = [];
        loadBoxes();
        pageNumber.disabled = false;
        pageNumber.textContent = number + " / " + current.doc.numPages;
        pageNumber.setAttribute("aria-label",t("goPage")+" · "+pageNumber.textContent);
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
            sheet.style.setProperty("--aspect",canvas.width/canvas.height);
            sheet.hidden = false;
            scrollToDestination(current);
            drawBoxes();
        } catch {
            if (!stale()) status.textContent = t("viewerError");
        }
    }
    $("prev").onclick = () => { clearSelection(); render(session.number-1); };
    $("next").onclick = () => { clearSelection(); render(session.number+1); };
    boxes.onchange = () => boxes.checked ? drawBoxes() : clearSelection();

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
            if (session === current) await render(current.pending ?? 1);
        } catch {
            if (session === current) status.textContent = t("viewerError");
        }
    }

    function setBlocks(blocks) {
        if (!session) return;
        session.blocks = blocks;
        $("show-text").disabled = false;
        loadBoxes();
    }

    return {open,close,setBlocks,setPageBoxes,locate,goToBookmark,clearSelection,clearHit,
        get active() { return !!session; },
        get selection() { return session?.first; }
    };
}
