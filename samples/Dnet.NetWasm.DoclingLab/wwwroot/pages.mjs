// Keep raster memory proportional to the visible area, independent of page count.
export function pageGallery(t, navigate) {
    const dialog = document.getElementById("gallery"), list = document.getElementById("gallery-pages");
    let dispose;
    function close() {
        dispose?.();
        dispose = undefined;
        list.replaceChildren();
        dialog.close();
    }
    dialog.onclose = () => { if (!dialog.open) close(); };

    function open(doc, number, continuous) {
        close();
        document.getElementById("gallery-title").textContent = t(continuous ? "continuous" : "thumbs");
        list.classList.toggle("continuous",continuous);
        const jobs = new Map(), pending = new Set();
        let working = false, disposed = false;
        async function render() {
            if (working) return;
            working = true;
            while (pending.size && !disposed) {
                const button = pending.values().next().value;
                pending.delete(button);
                const job = {};
                jobs.set(button,job);
                try {
                    const page = await doc.getPage(Number(button.value));
                    if (jobs.get(button) !== job) continue;
                    const size = page.getViewport({scale:1});
                    const scale = Math.min(3,(continuous ? 1500 : 300) / Math.max(size.width,size.height));
                    const viewport = page.getViewport({scale});
                    const canvas = document.createElement("canvas");
                    canvas.width = Math.ceil(viewport.width);
                    canvas.height = Math.ceil(viewport.height);
                    job.render = page.render({canvasContext:canvas.getContext("2d"),viewport});
                    await job.render.promise;
                    if (jobs.get(button) === job) button.prepend(canvas);
                } catch {
                    if (jobs.get(button) === job) button.title = t("viewerError");
                }
            }
            working = false;
        }
        function release(button) {
            pending.delete(button);
            jobs.get(button)?.render?.cancel();
            jobs.delete(button);
            const canvas = button.querySelector("canvas");
            if (canvas) { canvas.width = canvas.height = 0; canvas.remove(); }
        }
        const observer = new IntersectionObserver(entries => {
            if (disposed) return;
            for (const {target,isIntersecting} of entries) {
                if (!isIntersecting) release(target);
                else if (!jobs.has(target)) pending.add(target);
            }
            render();
        },{root:list,rootMargin:"300px 0px"});
        dispose = () => {
            disposed = true;
            observer.disconnect();
            for (const button of jobs.keys()) release(button);
            pending.clear();
        };
        for (let n=1;n<=doc.numPages;n++) {
            const button = document.createElement("button");
            button.type = "button";
            button.value = n;
            button.textContent = t("page")+" "+n;
            if (n === number) button.setAttribute("aria-current","page");
            button.onclick = () => { close(); navigate(n); };
            list.append(button);
            observer.observe(button);
        }
        dialog.showModal();
        list.children[number-1].scrollIntoView({block:"start"});
    }
    return {open,close};
}
