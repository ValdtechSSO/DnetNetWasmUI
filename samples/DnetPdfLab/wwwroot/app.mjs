const $ = id => document.getElementById(id);
const undo = [], redo = [];
function remember(stack) {
    stack.push({bytes:current,page});
    const total = () => [...undo,...redo].reduce((n,item)=>n+item.bytes.byteLength,0);
    while (undo.length+redo.length>12 || total()>32*1024*1024) {
        const far = stack === undo ? redo : undo;
        (far.length ? far : stack).shift();
    }
}
let worker, current, imageUrl, mode = "open", pending, page = 0, count = 0, zoom = 1;

function download(bytes,name) {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([bytes],{type:"application/pdf"}));
    link.download = name;
    link.click();
    setTimeout(()=>URL.revokeObjectURL(link.href),30000);
}
function controls() {
    for (const button of document.querySelectorAll("main button,header button")) {
        const key = button.dataset.edit ?? button.id;
        if (key === "stop" || key === "docs") continue;
        button.disabled = !!pending || !current && !["open","sample"].includes(key)
            || ["prev","left"].includes(key) && page === 0
            || ["next","right"].includes(key) && page === count-1
            || key === "delete" && count === 1 || key === "undo" && !undo.length || key === "redo" && !redo.length
            || key === "more" && zoom >= 2.5 || key === "less" && zoom <= .5;
    }
    $("stop").hidden = !pending;
    $("canvas").setAttribute("aria-busy",String(!!pending));
}
function message(text,error = false) {
    $("status").classList.toggle("error",error);
    $("status").textContent = text;
}
function reset(reason,error) {
    worker?.terminate();
    worker = undefined;
    pending = null;
    message(reason,error);
    controls();
}
function request(action,index=page,scale=zoom,bytes,name) {
    if (pending) return;
    if (!worker) {
        worker = new Worker(new URL("./worker.mjs",import.meta.url),{type:"module"});
        worker.onerror = () => reset("Error del motor. Vuelve a abrir el documento.",true);
        worker.onmessage = receive;
        if (current && !["open","sample","undo","redo"].includes(action)) {
            worker.postMessage({action:"restore",bytes:current,index:page,zoom,quiet:true});
        }
    }
    pending = {action,name,start:performance.now()};
    controls();
    message("Procesando…");
    worker.postMessage({action,index,zoom:scale,bytes,text:$("text").value,before:$("before").value});
}
function receive({data}) {
    if (this !== worker || !pending) return;
    if (data.error) {
        reset("No se pudo completar la operación. Se conserva la copia anterior. "+data.error,true);
        return;
    }
    const {action,name,start} = pending;
    pending = null;
    if (data.extracted) {
        download(data.extracted,"pagina-"+(page+1)+".pdf");
        message("Página extraída.");
    } else {
        const before = current?.length;
        if (data.bytes) {
            if (action === "open" || action === "sample") undo.length = redo.length = 0;
            else if (action === "undo") { undo.pop(); remember(redo); }
            else if (action === "redo") { redo.pop(); remember(undo); }
            else { redo.length = 0; remember(undo); }
            current = data.bytes;
        }
        if (name) $("name").textContent = name;
        page = data.index;
        count = data.count;
        zoom = data.zoom;
        $("counter").textContent = (page+1)+" / "+count;
        $("geometry").textContent = data.info;
        $("zoom").textContent = Math.round(zoom*100)+"%";
        $("timing").textContent = Math.round(performance.now()-start)+" ms";
        if (imageUrl) URL.revokeObjectURL(imageUrl);
        imageUrl = URL.createObjectURL(new Blob([data.png],{type:"image/png"}));
        $("page").src = imageUrl;
        $("page").hidden = false;
        $("canvas").scrollTo(0,0);
        const size = n => (n/1024).toFixed(1)+" KiB";
        message(data.missing ? "No se encontró la palabra." : action === "compact" ? size(before)+" → "+size(current.length) : size(current.length)+" · Copia local");
    }
    controls();
}
$("page").onload = resize;
function resize() {
    if (!$("page").naturalWidth) return;
    const available = $("canvas").clientWidth - (innerWidth<=850 ? 24 : 56);
    $("page").width = Math.round(Math.min(available,740)*zoom);
}
new ResizeObserver(resize).observe($("canvas"));
for (const button of document.querySelectorAll("[data-edit]")) button.onclick = () => {
    if (["note","stamp","replace"].includes(button.dataset.edit) && !$("text").value.trim()) return $("text").focus();
    if (button.dataset.edit === "replace" && !$("before").value) return $("before").focus();
    request(button.dataset.edit);
};
for (const id of ["open","merge"]) $(id).onclick = () => { mode = id; $("file").click(); };
$("file").onchange = async () => {
    const file = $("file").files[0];
    $("file").value = "";
    if (!file) return;
    if (file.size>32*1024*1024) return message("El límite es de 32 MiB.",true);
    try {
        const bytes = new Uint8Array(await file.arrayBuffer());
        if (String.fromCharCode(...bytes.subarray(0,5)) !== "%PDF-")
            return message("Falta la cabecera PDF. Se conserva la copia anterior.",true);
        if (mode === "merge") request(mode,page,zoom,bytes);
        else request(mode,0,1,bytes,file.name);
    } catch { message("No se pudo leer el archivo.",true); }
};
$("save").onclick = () => download(current,"documento.pdf");
$("prev").onclick = () => request("view",page-1);
$("next").onclick = () => request("view",page+1);
$("less").onclick = () => request("view",page,zoom-.25);
$("more").onclick = () => request("view",page,zoom+.25);
$("zoom").onclick = () => request("view",page,1);
for (const [action,stack] of [["undo",undo],["redo",redo]]) {
    $(action).onclick = () => {
        const target = stack.at(-1);
        if (target) request(action,target.page,zoom,target.bytes);
    };
}
$("find").onclick = () => $("before").value.trim() ? request("find") : $("before").focus();
document.addEventListener("keydown",event => {
    if (!(event.metaKey || event.ctrlKey) || event.altKey || event.key.toLowerCase() !== "z"
        || event.target.closest("input,textarea,[contenteditable]") || $("help").open) return;
    event.preventDefault();
    $(event.shiftKey ? "redo" : "undo").click();
});
$("stop").onclick = () => reset("Operación cancelada.");
$("docs").onclick = () => $("help").showModal();
$("close").onclick = () => $("help").close();
$("sample").onclick = () => request("sample",0,1,undefined,"Ejemplo.pdf");
$("sample").click();
