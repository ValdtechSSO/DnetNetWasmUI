// Render the original file independently of the converter. Interactive areas
// sit above the canvas so inspecting blocks never repaints the source page.
import { pageGallery } from "./pages.mjs";
export function pdfPreview(url, t, send, pickBlock, updateSelection, save) {
    const $ = id => document.getElementById(id);
    const dialog = $("pdf-view"), pane = $("preview"), sheet = $("sheet");
    const canvas = $("canvas"), overlay = $("overlay"), boxes = $("boxes");
    const status = $("pdf-status"), bed = $("canvas-bed");
    let session;
    const fit = $("fit");
    const pageNumber = $("page-num"), jump = $("page-jump");
    const gallery = pageGallery(t,number => {
        clearSelection();
        if (number !== session.number) render(number);
    });
    const layer = $("text-layer");
    const comparison = $("rebuild");
    const pair = $("page-images"), wipe = $("wipe"), reveal = $("reveal");
    function showReveal() {
        const percent = reveal.valueAsNumber;
        pair.style.setProperty("--reveal", percent + "%");
        pair.classList.toggle("edge", percent === 0 || percent === 100);
        reveal.setAttribute("aria-valuetext",t("original")+" "+percent+"%, C# "+(100-percent)+"%");
    }
    function superimpose(enabled) {
        wipe.setAttribute("aria-pressed", String(enabled));
        $("reveal-controls").hidden = !enabled;
        pair.classList.toggle("wipe",enabled);
        pair.parentElement.scrollTop = 0;
        if (enabled) {
            showReveal();
            reveal.focus({preventScroll:true});
        }
    }
    wipe.onclick = () => superimpose(!pair.classList.contains("wipe"));
    reveal.oninput = showReveal;
    function slide(event) {
        const rect = pair.getBoundingClientRect();
        reveal.value = Math.round((event.clientX - rect.left) * 100 / rect.width);
        showReveal();
    }
    pair.onpointerdown = event => {
        if (!pair.classList.contains("wipe") || event.button !== 0 || !event.isPrimary) return;
        pair.setPointerCapture(event.pointerId);
        slide(event);
    };
    pair.onpointermove = event => {
        if (pair.hasPointerCapture(event.pointerId)) slide(event);
    };
    let png, objectUrl, renderRequest = 0;
    const axes = $("font-axes"), axisList = $("axis-list"), saveNative = $("save-native");
    const hd = $("native-hd");
    let activeSettings;
    hd.onchange = () => redraw(activeSettings);
    const axisNames = new Map([["wght","axisWeight"],["wdth","axisWidth"],["opsz","axisSize"],
        ["ital","axisItalic"],["slnt","axisSlant"]]);
    function showAxes(items) {
        axisList.replaceChildren();
        axes.hidden = !items.length;
        let currentFont, group;
        for (const {font,tag,min,normal,max} of items) {
            if (font !== currentFont) {
                currentFont = font;
                group = document.createElement("fieldset");
                const legend = document.createElement("legend");
                legend.textContent = font || "CFF2";
                group.append(legend);
                axisList.append(group);
            }
            const label = document.createElement("label"), title = document.createElement("span");
            title.textContent = axisNames.has(tag) ? t(axisNames.get(tag)) : tag;
            title.title = tag;
            const slider = document.createElement("input"), value = document.createElement("span");
            value.setAttribute("aria-hidden","true");
            slider.type = "range";
            slider.min = min;
            slider.max = max;
            slider.step = max-min >= 10 && [min,normal,max].every(Number.isInteger) ? "1" : "any";
            slider.defaultValue = normal;
            slider.value = normal;
            slider.setAttribute("aria-label",title.textContent + (axisNames.has(tag) ? " · "+tag : ""));
            slider.oninput = () => { value.textContent = String(+slider.valueAsNumber.toFixed(3)); };
            slider.oninput();
            label.append(title,slider,value);
            group.append(label);
        }
    }
    function lockAxes(disabled) {
        for (const control of axes.querySelectorAll("button,input")) control.disabled = disabled;
    }
    function redraw(settings) {
        $("native-status").textContent = t("busy");
        saveNative.disabled = true;
        lockAxes(true);
        hd.disabled = true;
        activeSettings = settings;
        send({native:session.number,request:++renderRequest,settings,quality:hd.checked ? 2 : 1});
    }
    axes.onsubmit = event => {
        event.preventDefault();
        redraw(Array.from(axisList.querySelectorAll("input"),slider => slider.valueAsNumber));
    };
    $("reset-axes").onclick = () => {
        axes.reset();
        for (const slider of axisList.querySelectorAll("input")) slider.oninput();
        axes.requestSubmit();
    };
    $("thumbs").onclick = () => gallery.open(session.doc,session.number,false);
    $("continuous").onclick = () => gallery.open(session.doc,session.number,true);
    $("native").onclick = () => {
        hd.checked = false;
        wipe.disabled = true;
        reveal.value = 50;
        superimpose(false);
        const source = $("source-page");
        source.width = canvas.width;
        source.height = canvas.height;
        source.getContext("2d").drawImage(canvas,0,0);
        showAxes([]);
        $("native-page").hidden = true;
        comparison.showModal();
        redraw();
    };
    comparison.onclose = () => {
        renderRequest++;
        showAxes([]);
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = png = undefined;
        $("native-page").removeAttribute("src");
        $("source-page").width = $("source-page").height = 0;
    };
    $("save-native").onclick = () => save(png,"-"+session.number+".png");
    function nativeResult(data) {
        if (!comparison.open || data.native !== session?.number || data.request !== renderRequest) return;
        if (data.axes) showAxes(data.axes);
        lockAxes(false);
        hd.disabled = false;
        $("native-status").textContent = t(data.error ?? "nativeNote");
        if (data.error) return;
        if (data.positioned) {
            $("native-status").textContent += " " + t("embeddedWords") + " · " + data.outlined + "/" + data.positioned;
            if (data.outlined < data.positioned) $("native-status").textContent += ". " + t("fallbackFont");
        }
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        png = data.png;
        objectUrl = URL.createObjectURL(new Blob([png],{type:"image/png"}));
        $("native-page").src = objectUrl;
        $("native-page").hidden = false;
        wipe.disabled = false;
        $("save-native").disabled = false;
    }

    function search(query) {
        if (!session) return;
        session.query = query;
        showWords();
    }
    function setWords(number,words) {
        if (session?.number !== number) return;
        session.words = words;
        showWords();
    }
    $("select-text").onclick = () => {
        session.selectable = !session.selectable;
        $("select-text").setAttribute("aria-pressed",String(session.selectable));
        showWords();
    };
    function showWords() {
        const current = session;
        layer.replaceChildren();
        layer.hidden = true;
        if (!current?.page || !current.blocks || !(current.selectable || current.query)) return;
        if (!current.words) { send({pageText:current.number}); return; }
        layer.hidden = false;
        layer.classList.toggle("selectable",!!current.selectable);
        const {page,viewport,words} = current;
        const [a,b,c,d,tx,ty] = viewport.transform;
        const text = words.map(row=>row[0]).join(" ").toLowerCase();
        const query = current.query?.toLowerCase();
        let hit = query ? text.indexOf(query) : -1, offset = 0;
        const nodes = document.createDocumentFragment();
        for (const [value,left,top,right,bottom] of words) {
            const end = offset+value.length;
            while (hit >= 0 && hit+query.length <= offset) hit = text.indexOf(query,hit+query.length);
            const match = hit >= 0 && hit < end;
            offset = end+1;
            if (!current.selectable && !match) continue;
            const x1 = page.view[0]+left, y1 = page.view[3]-top, x2 = page.view[0]+right, y2 = page.view[3]-bottom;
            const x = a*x1+c*y1+tx, y = b*x1+d*y1+ty, u = a*x2+c*y2+tx, v = b*x2+d*y2+ty;
            const span = document.createElement("span");
            span.textContent = value+" ";
            if (match) span.className = "match";
            span.style.left = Math.min(x,u)/canvas.width*100+"%";
            span.style.top = Math.min(y,v)/canvas.height*100+"%";
            span.style.width = Math.abs(u-x)/canvas.width*100+"%";
            span.style.height = Math.abs(v-y)/canvas.height*100+"%";
            nodes.append(span);
        }
        layer.append(nodes);
    }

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
        gallery.close();
        comparison.close();
        layer.replaceChildren();
        layer.hidden = true;
        $("select-text").setAttribute("aria-pressed","false");
        $("select-text").disabled = $("thumbs").disabled = $("continuous").disabled = $("native").disabled = true;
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
            send({page:current.number});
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
        current.words = undefined;
        $("native").disabled = true;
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
            $("thumbs").disabled = $("continuous").disabled = false;
            $("native").disabled = !current.blocks;
            sheet.style.setProperty("--aspect",canvas.width/canvas.height);
            sheet.hidden = false;
            scrollToDestination(current);
            showWords();
            drawBoxes();
        } catch {
            if (!stale()) status.textContent = t("viewerError");
        }
    }
    $("prev").onclick = () => { clearSelection(); render(session.number-1); };
    $("next").onclick = () => { clearSelection(); render(session.number+1); };
    boxes.onchange = () => boxes.checked ? drawBoxes() : clearSelection();

    // PDF.js reads legacy passwords as a binary string. Keep the original
    // Unicode input for the C# worker and for the UTF-8 handlers in PDF.js.
    function legacyPassword(text) {
        const accents = "˘ˇˆ˙˝˛˚˜";
        const punctuation = "•†‡…—–ƒ⁄‹›−‰„“”‘’‚™ﬁﬂŁŒŠŸŽıłœšž";
        let result = "";
        for (const c of text.slice(0,32)) {
            if (c === "€") result += "\xa0";
            else if (accents.includes(c)) result += String.fromCharCode(24+accents.indexOf(c));
            else if (punctuation.includes(c)) result += String.fromCharCode(128+punctuation.indexOf(c));
            else if (c.codePointAt(0) > 255) throw Error("Unsupported PDFDocEncoding character");
            else result += c;
        }
        return result;
    }

    async function open(file,password,legacy = false) {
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
            current.task = pdf.getDocument({data,password:legacy ? legacyPassword(password) : password,
                isEvalSupported:false, useWorkerFetch:false, useWasm:false,
                maxImageSize:16000000, disableAutoFetch:true, disableStream:true, disableRange:true});
            password = undefined;
            current.doc = await current.task.promise;
            if (session === current) await render(current.pending ?? 1);
        } catch {
            if (session === current) status.textContent = t("viewerError");
        }
    }

    function setBlocks(blocks) {
        if (!session) return;
        session.blocks = blocks;
        session.words = undefined;
        $("native").disabled = !session.page;
        $("select-text").disabled = false;
        showWords();
        $("show-text").disabled = false;
        loadBoxes();
    }

    return {open,close,setBlocks,setPageBoxes,locate,goToBookmark,clearSelection,clearHit,search,setWords,nativeResult,
        get active() { return !!session; },
        get selection() { return session?.first; }
    };
}
