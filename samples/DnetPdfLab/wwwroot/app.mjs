import { formEditor } from "./form.mjs";
import { showHistory, showComparison } from "./revisions.mjs";
import { visualEditor } from "./visual.mjs";
import { bindPdfToolbar } from "./pdf-toolbar.mjs";
const $ = id => document.getElementById(id);
const undo = [], redo = [];
let label="Original",earlyUrl;
function timeline() { return [...undo,{bytes:current,page,label},...redo.slice().reverse()]; }
function trimHistory(stack) {
    const total = () => [...undo,...redo].reduce((n,item)=>n+item.bytes.byteLength,0);
    while (undo.length+redo.length>12 || total()>32*1024*1024) {
        const far = stack === undo ? redo : undo;
        (far.length ? far : stack).shift();
    }
}
function selectVersion(i) {
    const states=timeline();
    const previous=undo.length;
    label=states[i].label;
    undo.splice(0,undo.length,...states.slice(0,i));
    redo.splice(0,redo.length,...states.slice(i+1).reverse());
    trimHistory(i<previous ? redo : undo);
}
function clearEarly() {
    if (!earlyUrl) return;
    $("early").hidden=true;
    $("sheet").hidden=false;
    $("early").removeAttribute("src");
    URL.revokeObjectURL(earlyUrl);
    earlyUrl=null;
}
let worker, current, imageUrl, mode = "open", pending, page = 0, count = 0, zoom = 1;

const visual=visualEditor((action,change)=>request(action,page,zoom,action==="proof" ? current : undefined,undefined,change),message);
let policy="";
const form=formEditor(controls,saveForm,visual.close,(action,change)=>{
    if (change.file?.size>32768) return message("La firma CMS supera los 32 KiB.",true);
    request(action,page,zoom,undefined,undefined,change);
});
function saveForm(downloadAfter) {
    request("fill",page,zoom,undefined,undefined,form.changes());
    pending.downloadAfter=downloadAfter;
}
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
        button.disabled = !!pending ||
            !!policy && (button.hasAttribute("data-edit") || key==="direct" || key==="merge") ||
            form.dirty && !["save","applyForm","discardForm","fieldPrev","fieldNext","thumbnails"].includes(key) ||
            !current && !["open","sample"].includes(key)
            || key === "left" && page === 0
            || key === "right" && page === count-1
            || key === "delete" && count === 1 || key === "undo" && !undo.length || key === "redo" && !redo.length;
    }
    visual.busy(!!pending);
    form.update(!!pending);
    $("stop").hidden = !pending;
    $("canvas").setAttribute("aria-busy",String(!!pending));
}
function message(text,error = false) {
    $("status").classList.toggle("error",error);
    $("status").textContent = text;
}
function reset(reason,error) {
    clearEarly();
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
        if (current && !["open","sample","formSample","undo","redo"].includes(action)) {
            worker.postMessage({action:"restore",bytes:current,index:page,zoom,quiet:true});
        }
    }
    pending = {action,name,start:performance.now(),jump:action==="jump" ? change : undefined};
    controls();
    message("Procesando…");
    worker.postMessage({action,index,zoom:scale,bytes,change,text:$("text").value,before:$("before").value});
}
function receive({data}) {
    if (this !== worker || !pending) return;
    if (data.progress) return message(data.progress);
    if (data.early) {
        earlyUrl=URL.createObjectURL(new Blob([data.early],{type:"image/png"}));
        $("early").src=earlyUrl;
        $("sheet").hidden=true;
        $("early").hidden=false;
        message("Vista provisional · "+data.end+" de "+data.size+" bytes");
        return;
    }
    clearEarly();
    if (data.error) {
        if (pending.action === "thumbnails") $("overview").close();
        reset(pending.action==="sign" ? "La firma CMS no corresponde a esta revisión o no es compatible. Se conserva el PDF anterior." :
            pending.action==="prepare" ? "No se puede preparar este campo de firma." :
            pending.action==="fill" && $("calculate").checked ? "No se pudieron aplicar todas las reglas. Revisa los valores, dependencias y fórmulas. Se conservan los cambios pendientes." :
            pending.action==="fill" && policy==="xfa" ? "No se pudo actualizar el conjunto de datos XFA. Comprueba los valores y enlaces. Se conservan los cambios pendientes." :
            pending.action==="fill" ? "No se pudieron aplicar los campos. Se conservan tus cambios pendientes. Revisa la longitud, los caracteres y el tamaño del PDF." : "No se pudo completar la operación. Se conserva la copia anterior. "+data.error,true);
        return;
    }
    const {action,name,start,jump,downloadAfter} = pending;
    pending = null;
    if (data.payload) {
        download(data.payload,"datos-para-firmar.bin","application/octet-stream");
        message("Firma los datos sin cambiar el PDF ni el campo seleccionado.");
    } else if (data.comparison) {
        showComparison(data.comparison);
        message("Comparación terminada.");
    } else if (data.office) {
        const mime={docx:"wordprocessingml.document",xlsx:"spreadsheetml.sheet",pptx:"presentationml.presentation"};
        download(data.office,"documento."+data.format,"application/vnd.openxmlformats-officedocument."+mime[data.format]);
        message("Exportación lista. Revisa la estructura antes de compartir.");
    } else if (data.items) {form.close();visual.show(data.items);}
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
            if (action === "open" || action === "sample" || action==="formSample" || action==="sign") {
                undo.length=redo.length=0;
                label="Original";
            } else if (action==="undo") selectVersion(undo.length-1);
            else if (action==="redo") selectVersion(undo.length+1);
            else if (action==="jump") selectVersion(jump);
            else {
                redo.length=0;
                undo.push({bytes:current,page,label});
                trimHistory(undo);
                label=action==="fill" ? "Rellenar formulario" : document.querySelector('[data-edit="'+action+'"]')?.textContent ??
                    (action==="merge" ? "Añadir PDF" : "Edición visual");
            }
            current = data.bytes;
        }
        if (name) $("name").textContent = name;
        page = data.index;
        count = data.count;
        zoom = data.zoom;
        $("ocrTools").hidden=document.querySelector("[data-edit=ocr]").hidden = !data.hasOcr;
        $("geometry").textContent = data.info;
        $("timing").textContent = Math.round(performance.now()-start)+" ms";
        if (imageUrl) URL.revokeObjectURL(imageUrl);
        imageUrl = URL.createObjectURL(new Blob([data.png],{type:"image/png"}));
        $("page").src = imageUrl;
        $("page").hidden = false;
        policy=data.mode;
        $("protection").hidden=!policy;
        $("protection").textContent=({
            signed:"Firmas · Solo lectura. Se conserva el original. Identidad y confianza sin validar.\n"+data.review,
            protected:"PDF protegido · Solo lectura.",
            xfa:"Formulario XFA · Al aplicar se recalculan los campos y se conserva la plantilla dinámica.",
            unsupported:"XFA no compatible con la edición · Solo lectura."
        })[policy] ?? "";
        form.show(data.fields,action);
        if (!["visual","fill"].includes(action)) $("canvas").scrollTo(0,0);
        if (editing && action==="visual") request("items");
        const size = n => (n/1024).toFixed(1)+" KiB";
        if (downloadAfter) download(current,"documento.pdf");
        if (action==="sign") message("Firma incorporada. Descarga el PDF firmado.");
        else if (action==="fill") message("Cambios aplicados. El formulario sigue siendo interactivo.");
        else if (data.fields?.unavailable) message("Vista disponible. No se pudieron leer los campos.",true);
        else message(data.words ? "OCR · "+data.words+" palabras reconocidas" : data.missing ? "No se encontró la palabra." : action === "compact" ? size(before)+" → "+size(current.length) : size(current.length)+" · Copia local");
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
    $("goPage").disabled=$("earlier").disabled=$("later").disabled=true;
    $("interval").textContent="Generando…";
    $("previews").setAttribute("aria-busy","true");
    request("thumbnails",start);
}
function showPreviews(start,images) {
    firstPreview=start;
    $("goPage").disabled=false;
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
    $("jumpPage").max=count;
    $("jumpPage").value=page+1;
    $("overview").showModal();
    loadPreviews(page-page%6);
};
$("goPage").onclick=()=>{
    if (pending || !$("jumpPage").reportValidity()) return;
    $("overview").close();
    request("view",$("jumpPage").valueAsNumber-1);
};
$("jumpPage").onkeydown=event=>{ if (event.key==="Enter") $("goPage").click(); };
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
    if (button.dataset.edit==="ocr") {
        const options={languages:["spa","eng"].filter(id=>$(id).checked),confidence:$("confidence").valueAsNumber,
            model:$("ocrModel").files[0],font:$("ocrFont").files[0]};
        if (!options.languages.length && !options.model) return message("Selecciona al menos un idioma.",true);
        if (!(options.confidence>=0 && options.confidence<=100)) return message("Usa una confianza entre 0 y 100.",true);
        return request("ocr",page,zoom,undefined,undefined,options);
    }
    request(button.dataset.edit);
};
$("versions").onclick=()=>showHistory(timeline(),undo.length,i=>{
    const target=timeline()[i];
    request("jump",target.page,zoom,target.bytes,undefined,i);
});
for (const id of ["open","merge","compare"]) $(id).onclick = () => { mode = id; $("file").click(); };
$("file").onchange = async () => {
    const file = $("file").files[0],action=mode;
    $("file").value = "";
    mode="open";
    if (!file) return;
    if (file.size>32*1024*1024) return message("El límite es de 32 MiB.",true);
    try {
        if (action==="open") return request("open",0,1,undefined,file.name,file);
        const bytes = new Uint8Array(await file.arrayBuffer());
        if (String.fromCharCode(...bytes.subarray(0,5)) !== "%PDF-")
            return message("Falta la cabecera PDF. Se conserva la copia anterior.",true);
        request(action,page,zoom,bytes);
    } catch { message("No se pudo leer el archivo.",true); }
};
for (const button of document.querySelectorAll("[data-office]"))
    button.onclick=()=>request("office",page,zoom,undefined,undefined,button.dataset.office);
$("save").onclick = () => form.dirty ? saveForm(true) : download(current,"documento.pdf");
$("formSample").onclick = () => request("formSample",0,1,undefined,"Formulario.pdf");
for (const [action,stack] of [["undo",undo],["redo",redo]]) {
    $(action).onclick = () => {
        const target = stack.at(-1);
        if (target) request(action,target.page,zoom,target.bytes);
    };
}
$("find").onclick = () => $("before").value.trim() ? request("find") : $("before").focus();
document.addEventListener("keydown",event => {
    if (!(event.metaKey || event.ctrlKey) || event.altKey || event.key.toLowerCase() !== "z"
        || event.target.closest("input,textarea,[contenteditable]") || document.querySelector("dialog[open]")) return;
    event.preventDefault();
    $(event.shiftKey ? "redo" : "undo").click();
});
$("stop").onclick = () => reset("Operación cancelada.");
$("docs").onclick = () => $("help").showModal();
$("close").onclick = () => $("help").close();
$("sample").onclick = () => request("sample",0,1,undefined,"Ejemplo.pdf");
$("sample").click();
