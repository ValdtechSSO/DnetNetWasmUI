import { visualEditor } from "./visual.mjs";
import { bindPdfToolbar } from "./pdf-toolbar.mjs";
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

const visual=visualEditor((action,change)=>request(action,page,zoom,action==="proof" ? current : undefined,undefined,change),message);
const navigation = bindPdfToolbar(document.querySelector("nav"),(index,scale)=>request("view",index,scale));
function download(bytes,name,type="application/pdf") {
    const link = document.createElement("a");
    link.href = URL.createObjectURL(new Blob([bytes],{type}));
    link.download = name;
    link.click();
    setTimeout(()=>URL.revokeObjectURL(link.href),30000);
}
function controls() {
    navigation.update(page,count,zoom,!!pending);
    for (const button of document.querySelectorAll("aside button,header button")) {
        const key = button.dataset.edit ?? button.id;
        if (key === "stop" || key === "docs") continue;
        button.disabled = !!pending || !current && !["open","sample"].includes(key)
            || key === "left" && page === 0
            || key === "right" && page === count-1
            || key === "delete" && count === 1 || key === "undo" && !undo.length || key === "redo" && !redo.length;
    }
    visual.busy(!!pending);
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
function request(action,index=page,scale=zoom,bytes,name,change) {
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
    worker.postMessage({action,index,zoom:scale,bytes,change,text:$("text").value,before:$("before").value});
}
function receive({data}) {
    if (this !== worker || !pending) return;
    if (data.progress) return message(data.progress);
    if (data.error) {
        if (pending.action === "thumbnails") $("overview").close();
        reset("No se pudo completar la operación. Se conserva la copia anterior. "+data.error,true);
        return;
    }
    const {action,name,start} = pending;
    pending = null;
    if (data.office) {
        const mime={docx:"wordprocessingml.document",xlsx:"spreadsheetml.sheet",pptx:"presentationml.presentation"};
        download(data.office,"documento."+data.format,"application/vnd.openxmlformats-officedocument."+mime[data.format]);
        message("Exportación lista. Revisa la estructura antes de compartir.");
    } else if (data.items) visual.show(data.items);
    else if (data.proof) visual.preview(data.proof);
    else if (data.previews) {
        showPreviews(data.index,data.previews);
        message("Selecciona una página.");
    } else if (data.extracted) {
        download(data.extracted,"pagina-"+(page+1)+".pdf");
        message("Página extraída.");
    } else {
        const editing=!$("objects").hidden;
        visual.close();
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
        document.querySelector("[data-edit=ocr]").hidden = !data.hasOcr;
        $("geometry").textContent = data.info;
        $("timing").textContent = Math.round(performance.now()-start)+" ms";
        if (imageUrl) URL.revokeObjectURL(imageUrl);
        imageUrl = URL.createObjectURL(new Blob([data.png],{type:"image/png"}));
        $("page").src = imageUrl;
        $("page").hidden = false;
        if (action!=="visual") $("canvas").scrollTo(0,0);
        if (editing && action==="visual") request("items");
        const size = n => (n/1024).toFixed(1)+" KiB";
        message(data.words ? "OCR · "+data.words+" palabras reconocidas" : data.missing ? "No se encontró la palabra." : action === "compact" ? size(before)+" → "+size(current.length) : size(current.length)+" · Copia local");
    }
    controls();
}
let firstPreview=0;
const previewUrls=[];
function clearPreviews() {
    for (const url of previewUrls) URL.revokeObjectURL(url);
    previewUrls.length=0;
    $("previews").replaceChildren();
}
function loadPreviews(start) {
    if (pending) return;
    clearPreviews();
    $("earlier").disabled=$("later").disabled=true;
    $("interval").textContent="Generando…";
    $("previews").setAttribute("aria-busy","true");
    request("thumbnails",start);
}
function showPreviews(start,images) {
    firstPreview=start;
    $("previews").setAttribute("aria-busy","false");
    $("interval").textContent=(start+1)+"–"+(start+images.length)+" de "+count;
    $("earlier").disabled=start===0;
    $("later").disabled=start+images.length>=count;
    images.forEach((bytes,i)=>{
        const index=start+i;
        const button=document.createElement("button");
        const img=document.createElement("img");
        img.alt="";
        img.src=URL.createObjectURL(new Blob([bytes],{type:"image/png"}));
        previewUrls.push(img.src);
        button.append(img,"Página "+(index+1));
        if (index===page) button.setAttribute("aria-current","page");
        button.onclick=()=>{
            $("overview").close();
            request("view",index);
        };
        $("previews").append(button);
    });
    ($("previews").querySelector("[aria-current]") ?? $("previews").firstChild)?.focus();
}
$("thumbnails").onclick=()=>{
    $("overview").showModal();
    loadPreviews(page-page%6);
};
$("earlier").onclick=()=>loadPreviews(firstPreview-6);
$("later").onclick=()=>loadPreviews(firstPreview+6);
$("dismiss").onclick=()=>$("overview").close();
$("overview").onclose=()=>{
    clearPreviews();
    if (pending?.action==="thumbnails") reset("Miniaturas canceladas.");
    else if (!pending && !$("status").classList.contains("error")) message("Copia local");
};
$("png").onclick=()=>{
    const link=document.createElement("a");
    link.href=imageUrl;
    link.download="pagina-"+(page+1)+".png";
    link.click();
};
$("page").onload = resize;
function resize() {
    if (!$("page").naturalWidth) return;
    const available = $("canvas").clientWidth - (innerWidth<=850 ? 24 : 56);
    $("page").width = Math.round(Math.min(available,740)*zoom);
}
new ResizeObserver(resize).observe($("canvas"));
for (const button of document.querySelectorAll("[data-edit]")) button.onclick = () => {
    if (["note","stamp","replace","watermark"].includes(button.dataset.edit) && !$("text").value.trim()) return $("text").focus();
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
for (const button of document.querySelectorAll("[data-office]"))
    button.onclick=()=>request("office",page,zoom,undefined,undefined,button.dataset.office);
$("save").onclick = () => download(current,"documento.pdf");
for (const [action,stack] of [["undo",undo],["redo",redo]]) {
    $(action).onclick = () => {
        const target = stack.at(-1);
        if (target) request(action,target.page,zoom,target.bytes);
    };
}
$("find").onclick = () => $("before").value.trim() ? request("find") : $("before").focus();
document.addEventListener("keydown",event => {
    if (!(event.metaKey || event.ctrlKey) || event.altKey || event.key.toLowerCase() !== "z"
        || event.target.closest("input,textarea,[contenteditable]") || $("help").open || $("overview").open) return;
    event.preventDefault();
    $(event.shiftKey ? "redo" : "undo").click();
});
$("stop").onclick = () => reset("Operación cancelada.");
$("docs").onclick = () => $("help").showModal();
$("close").onclick = () => $("help").close();
$("sample").onclick = () => request("sample",0,1,undefined,"Ejemplo.pdf");
$("sample").click();
