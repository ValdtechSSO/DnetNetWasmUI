// The worker renders the initial C# layout. Keep selection and search above
// the canvas so changing a highlight never requires another page raster.
import { visualCompare } from "./visual-compare.mjs";
import { pageGallery } from "./pages.mjs";
export function pdfPreview(t, send, pickBlock, updateSelection, save) {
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
        reveal.setAttribute("aria-valuetext",$("reveal-label").textContent+" "+percent+"%, PNG "+(100-percent)+"%");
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
    const visual = visualCompare(t,save,superimpose);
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
    let png, objectUrl, compareNumber, renderRequest = 0;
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
        visual.pending();
        $("native-status").textContent = t("busy");
        saveNative.disabled = true;
        lockAxes(true);
        hd.disabled = true;
        activeSettings = settings;
        send({native:compareNumber,request:++renderRequest,settings,quality:hd.checked ? 2 : 1});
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
    $("thumbs").onclick = () => gallery.open(session.count,session.number,false,draw);
    $("continuous").onclick = () => gallery.open(session.count,session.number,true,draw);
    $("native").onclick = () => comparePage(session.number);
    function comparePage(number) {
        compareNumber = number;
        $("native-title").textContent = t("comparePage")+" · "+number;
        hd.checked = false;
        reveal.value = 50;
        visual.close();
        showAxes([]);
        $("native-page").hidden = true;
        comparison.showModal();
        redraw();
    }
    comparison.onclose = () => {
        if (comparison.open) return;
        renderRequest++;
        showAxes([]);
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        objectUrl = png = undefined;
        $("native-page").removeAttribute("src");
        visual.close();
    };
    $("save-native").onclick = () => save(png,"-"+compareNumber+".png");
    async function nativeResult(data) {
        if (!comparison.open || data.native !== compareNumber || data.request !== renderRequest) return;
        if (!data.error) {
            if (objectUrl) URL.revokeObjectURL(objectUrl);
            png = data.png;
            objectUrl = URL.createObjectURL(new Blob([png],{type:"image/png"}));
            $("native-page").src = objectUrl;
            try { await $("native-page").decode(); }
            catch { data.error = "renderError"; }
            if (!comparison.open || data.request !== renderRequest) return;
        }
        if (data.axes) showAxes(data.axes);
        lockAxes(false);
        hd.disabled = false;
        $("native-status").textContent = t(data.error ?? "nativeNote");
        if (data.error) return;
        if (data.positioned) {
            $("native-status").textContent += " " + t("embeddedWords") + " · " + data.outlined + "/" + data.positioned;
            if (data.outlined < data.positioned) $("native-status").textContent += ". " + t("fallbackFont");
        }
        $("native-page").hidden = false;
        visual.ready(data);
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
        const {page,words} = current;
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
            const [x,y] = page.point(left,top), [u,v] = page.point(right,bottom);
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
            if (!/^\d+$/.test(jump.value) || number < 1 || number > session.count) {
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
        if (old) {
            URL.revokeObjectURL(old.url);
            $("open-source").removeAttribute("href");
            old.job?.resolve();
        }
        if (dialog.open) dialog.close();
        restore();
        $("pdf-tabs").hidden = true;
        $("pdf-controls").hidden = false;
        $("pdf-tools").classList.remove("source-only");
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
        const nodes = document.createDocumentFragment();
        let omitted = false;
        for (const {index,box} of rows) {
            const active = index >= current.first && index <= current.last;
            if (nodes.childElementCount >= 500 && !(active && index === current.first)) {
                omitted = true;
                continue;
            }
            const [left,top,right,bottom] = active && current.hit ? current.hit : box;
            const [px,py] = page.point(left,top), [qx,qy] = page.point(right,bottom);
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
            if (session.count) render(page);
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
        if (!session || (session.count && entry.page > session.count)) return;
        select(true);
        clearSelection();
        session.destination = entry;
        if (!session.count) session.pending = entry.page;
        else if (session.page && session.number === entry.page) scrollToDestination(session);
        else if (session.number !== entry.page || !session.loading) render(entry.page);
    }

    function scrollToDestination(current) {
        const target = current.destination;
        current.destination = undefined;
        bed.scrollTop = bed.scrollLeft = 0;
        if (!target || target.page !== current.number || (target.left == null && target.top == null)) return;
        const [x,y] = current.page.point(target.left ?? 0,target.top ?? 0);
        if (current.page.swap ? target.top != null : target.left != null)
            bed.scrollLeft = x * canvas.clientWidth / canvas.width - 12;
        if (current.page.swap ? target.left != null : target.top != null)
            bed.scrollTop = y * canvas.clientHeight / canvas.height - 12;
    }

    // Only one large RGBA buffer can be in flight. Drop superseded jumps and
    // gallery cells which have scrolled off screen before requesting another.
    let previewId = 0;
    function previewResult(data) {
        if (session?.job?.id === data.preview) session.job.resolve(data);
    }
    async function draw(number,limit,target,stale) {
        const current = session;
        while (current.job) {
            await current.job.done;
            if (stale()) return;
        }
        let resolve;
        const done = new Promise(finish => { resolve = finish; });
        const id = ++previewId;
        current.job = {id,done,resolve};
        let result;
        try {
            send({preview:id,number,limit});
            result = await done;
        } finally {
            current.job = undefined;
        }
        if (stale()) return;
        if (!result || result.error) throw Error("Page unavailable");
        const [w,h,s,angle] = result.info;
        const swap = angle === 90 || angle === 270;
        target.width = swap ? h : w;
        target.height = swap ? w : h;
        const rgba = new Uint8ClampedArray(result.pixels.buffer,result.pixels.byteOffset,result.pixels.byteLength);
        target.getContext("2d").putImageData(new ImageData(rgba,target.width,target.height),0,0);
        // Model coordinates are relative to the top left of the unrotated crop.
        // Match the exact pixel dimensions and clockwise turn of the C# raster.
        return {swap,point(x,y) {
            switch (angle) {
                case 90: return [h-y*s,x*s];
                case 180: return [w-x*s,h-y*s];
                case 270: return [y*s,w-x*s];
                default: return [x*s,y*s];
            }
        }};
    }

    async function render(number) {
        const current = session;
        if (!current?.count || number < 1 || number > current.count) return;
        const sequence = ++current.sequence;
        const stale = () => session !== current || sequence !== current.sequence;
        current.loading = true;
        $("thumbs").disabled = $("continuous").disabled = true;
        current.page = undefined;
        current.words = undefined;
        $("native").disabled = true;
        current.number = number;
        current.rows = [];
        loadBoxes();
        pageNumber.disabled = false;
        pageNumber.textContent = number + " / " + current.count;
        pageNumber.setAttribute("aria-label",t("goPage")+" · "+pageNumber.textContent);
        $("prev").disabled = number === 1;
        $("next").disabled = number === current.count;
        sheet.hidden = true;
        boxes.disabled = true;
        status.textContent = t("busy");
        try {
            // Show a quick first pass. Only publish selection geometry for the final raster.
            if (sequence === 1 && !current.destination && !current.reveal) {
                await draw(number,720,canvas,stale);
                if (stale()) return;
                sheet.style.setProperty("--aspect",canvas.width/canvas.height);
                sheet.hidden = false;
            }
            const page = await draw(number,current.limit ?? 3000,canvas,stale);
            if (stale()) return;
            canvas.setAttribute("aria-label",t("page") + " " + number);
            current.page = page;
            $("thumbs").disabled = $("continuous").disabled = false;
            $("native").disabled = !current.blocks;
            sheet.style.setProperty("--aspect",canvas.width/canvas.height);
            sheet.hidden = false;
            scrollToDestination(current);
            showWords();
            drawBoxes();
        } catch {
            if (!stale()) status.textContent = t("viewerError");
        } finally {
            if (!stale()) current.loading = false;
        }
    }
    $("prev").onclick = () => { clearSelection(); render(session.number-1); };
    $("next").onclick = () => { clearSelection(); render(session.number+1); };
    boxes.onchange = () => boxes.checked ? drawBoxes() : clearSelection();

    function open(file) {
        const url = URL.createObjectURL(file.slice(0,file.size,"application/pdf"));
        session = {sequence:0,url};
        $("open-source").href = url;
        $("pdf-tabs").hidden = false;
        pane.querySelector("h2").hidden = true;
        select(true);
        status.textContent = t("busy");
    }

    function unavailable(error) {
        if (!session) return;
        $("pdf-controls").hidden = true;
        $("pdf-tools").classList.add("source-only");
        status.textContent = error === "restrictedPdf" ? t("viewOnly") : t("viewerError");
    }

    function setBlocks(blocks,count) {
        if (!session) return;
        const first = !session.count;
        session.count = count;
        session.blocks = blocks;
        session.words = undefined;
        $("native").disabled = !session.page;
        $("select-text").disabled = false;
        showWords();
        $("show-text").disabled = false;
        if (first) render(session.pending ?? 1);
        else loadBoxes();
    }

    function zoom(value) {
        const current = session;
        if (!current) return;
        const limit = value > 100 ? Math.min(4000,Math.round(3000*value/100)) : 3000;
        if (limit === (current.limit ?? 3000)) return;
        current.limit = limit;
        const sequence = current.sequence;
        clearTimeout(current.refine);
        const stale = () => current !== session || current.sequence !== sequence || current.limit !== limit;
        current.refine = setTimeout(async () => {
            if (stale() || !current.page) return;
            try {
                const page = await draw(current.number,limit,canvas,stale);
                if (stale()) return;
                current.page = page;
                sheet.style.setProperty("--aspect",canvas.width/canvas.height);
                showWords();
                drawBoxes();
            } catch { /* Keep the previous resolution if the work budget was exceeded. */ }
        },150);
    }

    return {zoom,open,close,unavailable,previewResult,setBlocks,setPageBoxes,locate,goToBookmark,clearSelection,clearHit,search,setWords,nativeResult,comparePage,
        get active() { return !!session; },
        get selection() { return session?.first; }
    };
}
