// Bind navigation inside a single viewer. Hosts supply their own accessible
// buttons and own the document, so switching viewers never retains PDF bytes.
export function bindPdfToolbar(nav, navigate) {
    const get = name => nav.querySelector('[data-pdf="'+name+'"]');
    const events = new AbortController();
    let page = 0, count = 0, scale = 1;
    const actions = {
        previous: () => navigate(page-1,scale),
        next: () => navigate(page+1,scale),
        smaller: () => navigate(page,scale-.25),
        larger: () => navigate(page,scale+.25),
        reset: () => navigate(page,1)
    };
    for (const [name,handler] of Object.entries(actions)) {
        get(name).addEventListener("click",handler,{signal:events.signal});
    }
    return {
        update(index,total,zoom,busy) {
            page = index;
            count = total;
            scale = zoom;
            const blocked = busy || !count;
            get("previous").disabled = blocked || page <= 0;
            get("next").disabled = blocked || page >= count-1;
            get("smaller").disabled = blocked || scale <= .5;
            get("larger").disabled = blocked || scale >= 2.5;
            get("reset").disabled = blocked;
            get("reset").textContent = Math.round(scale*100)+"%";
            get("counter").textContent = count ? (page+1)+" / "+count : "";
        },
        dispose() { events.abort(); }
    };
}
