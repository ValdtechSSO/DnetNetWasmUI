import { scriptDialog } from "./scripts.mjs";
import { formEditor } from "./form.mjs";
import { showHistory, showComparison } from "./revisions.mjs";
import { visualEditor } from "./visual.mjs";
import { bindPdfToolbar } from "./pdf-toolbar.mjs";
import { bindFileFields } from "./file-fields.mjs";
const $ = id => document.getElementById(id);
bindFileFields(document);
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
let policy="", encryptedSource, lockedFile;
const form=formEditor(controls,saveForm,visual.close,(action,change)=>{
    if (encryptedSource) return message("No se puede firmar una copia descifrada desde el Lab.",true);
    if (change.token && (!change.token.size || change.token.size>36864))
        return message("Selecciona un token o respuesta RFC 3161 de hasta 36 KiB.",true);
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
scriptDialog(download);
function controls() {
    navigation.update(page,count,zoom,!!pending);
    for (const button of document.querySelectorAll("aside button,header button")) {
        const key = button.dataset.edit ?? button.id;
        if (key === "stop" || key === "docs") continue;
        button.disabled = !!pending ||
            policy==="partial" && (button.hasAttribute("data-office") || ["find","compare","versions","png"].includes(key)) ||
            encryptedSource && key==="extract" ||
            !!policy && (button.hasAttribute("data-edit") || key==="direct" || key==="merge") ||
            form.dirty && !["save","applyForm","discardForm","fieldPrev","fieldNext","thumbnails"].includes(key) ||
            !current && !["open","sample"].includes(key)
            || key === "left" && page === 0
            || key === "right" && page === count-1
            || key === "delete" && count === 1 || key === "undo" && !undo.length || key === "redo" && !redo.length;
    }
    visual.busy(!!pending);
    form.update(!!pending);
    if (encryptedSource) $("stampRequest").disabled=$("applyStamp").disabled=$("prepare").disabled=$("sign").disabled=true;
    $("trustTools").inert=!!pending;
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
            worker.postMessage({action:"restore",bytes:current,index:page,zoom,quiet:true,partial:policy==="partial"});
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
        reset(pending.action==="archiveSeal" ? "No se pudo sellar el archivo. Revisa el campo, las raíces, la evidencia y el token. Se conserva el original." :
            pending.action==="protect" ? "No se pudo cifrar esta copia. No se descargó ningún archivo." :
            pending.action==="validateTrust" ? "No se pudo comprobar el certificado. Revisa la raíz y las pruebas de revocación." :
            pending.action==="sign" || pending.action==="stampRequest" ? "La firma CMS no corresponde a esta revisión o no es compatible. Se conserva el PDF anterior." :
            pending.action==="prepare" ? "No se puede preparar este campo de firma." :
            pending.action==="fill" && $("calculate").checked ? "No se pudieron aplicar todas las reglas. Revisa los valores, dependencias y fórmulas. Se conservan los cambios pendientes." :
            pending.action==="fill" && (policy==="xfa" || policy==="hybrid") ? "No se pudo actualizar el conjunto de datos XFA. Comprueba los valores y enlaces. Se conservan los cambios pendientes." :
            pending.action==="fill" ? "No se pudieron aplicar los campos. Se conservan tus cambios pendientes. Revisa la longitud, los caracteres y el tamaño del PDF." : "No se pudo completar la operación. Se conserva la copia anterior. "+data.error,true);
        return;
    }
    const {action,name,start,jump,downloadAfter} = pending;
    pending = null;
    if (data.locked) {
        // The rejected file must never replace the previous worker's page count.
        reset(data.recipient ? "El archivo requiere un certificado y una clave privada." : "El archivo requiere una contraseña.");
        $("usePfx").checked=!!data.pfx;
        keyMode();
        $("recipientKeys").hidden=$("recipientKeys").disabled=!data.recipient;
        $("passwordAccess").hidden=$("openPassword").disabled=!!data.recipient;
        lockedFile=data.locked;
        $("unlockError").textContent=!data.rejected ? "" : data.recipient
            ? "Certificado o clave incorrectos, permisos insuficientes o cifrado no compatible."
            : "Contraseña incorrecta, permisos insuficientes o cifrado no compatible.";
        $("unlockDialog").showModal();
        return;
    }
    if (data.seal) {
        if (data.request) download(data.seal,"sello.tsq","application/timestamp-query");
        else download(data.seal,"archivo-sellado.pdf");
        message(data.request ? "Solicita la respuesta TSR o el token a tu autoridad de sellado sin cambiar los datos." :
            "Se verificó y descargó la nueva revisión. Ábrela para añadir otro sello.");
    } else if (data.encrypted) {
        download(data.encrypted,"documento-cifrado.pdf");
        message("Copia cifrada descargada. La copia de trabajo sigue abierta.");
    } else if (data.trust) {
        $("trustReport").textContent=data.trust;
        message("Comprobación local terminada.");
    } else if (data.stampRequest) {
        download(data.stampRequest,"sello-firma.tsq","application/timestamp-query");
        message("Solicita la respuesta TSR o el token de firma a tu autoridad de sellado.");
    } else if (data.payload) {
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
                encryptedSource=data.original;
                $("decrypted").hidden=!encryptedSource;
                $("decrypted").textContent=data.mode==="unsupported"
                    ? "Copia de lectura descifrada. Descargar conserva el PDF cifrado original."
                    : "Copia de trabajo descifrada. Al descargar, vuelve a elegir el cifrado y los permisos. Las exportaciones a otros formatos se guardan sin cifrar.";
                for (const id of ["sealName","sealCerts","sealCrl","sealOcsp","sealToken"]) $(id).value="";
                $("ltaPin").value=$("ltaXml").value=$("archiveField").value=$("tsaRoot").value=$("trustRoot").value=$("evidence").value=$("trustReport").textContent="";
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
        imageUrl = data.png.length ? URL.createObjectURL(new Blob([data.png],{type:"image/png"})) : null;
        if (imageUrl) $("page").src = imageUrl;
        else $("page").removeAttribute("src");
        $("page").hidden = !imageUrl;
        $("unavailable").hidden = !!imageUrl;
        policy=data.mode;
        $("save").querySelector(".dnet-button-wrapper").lastChild.data=policy==="partial" ? "Descargar original" : "Descargar";
        $("protect").hidden=!!policy && !["hybrid","xfa"].includes(policy);
        $("trustTools").hidden=policy!=="signed";
        $("protection").hidden=!policy;
        $("protection").textContent=({
            partial:"Vista parcial · Solo lectura. Pueden faltar elementos. La descarga conserva el original.\n"+data.review,
            signed:"Firmas · Solo lectura. Se conserva el original. Valida la cadena con una raíz local.\n"+data.review,
            protected:"PDF protegido · Solo lectura.",
            hybrid:"Formulario híbrido · Se actualizan los campos de la página y los datos XFA.",
            xfa:"Formulario XFA · Al aplicar se recalculan los campos y se conserva la plantilla dinámica.",
            unsupported:"XFA no compatible con la edición · Solo lectura."
        })[policy] ?? "";
        form.show(data.fields,action);
        if (!["visual","fill"].includes(action)) $("canvas").scrollTo(0,0);
        if (editing && action==="visual") request("items");
        const size = n => (n/1024).toFixed(1)+" KiB";
        if (downloadAfter) saveCopy();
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
        if (bytes.length) {
            img.src=URL.createObjectURL(new Blob([bytes],{type:"image/png"}));
            previewUrls.push(img.src);
            button.append(img);
        }
        button.append("Página "+(index+1)+(bytes.length ? "" : " · Sin vista"));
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
for (const id of ["open","merge","compare"]) $(id).onclick = () => {
    mode=id;
    $("file").accept=id==="open" ? ".pdf,.xdp,application/pdf" : ".pdf,application/pdf";
    $("file").click();
};
$("file").onchange = () => {
    const file = $("file").files[0],action=mode;
    $("file").value = "";
    mode="open";
    if (file) openFile(file,action);
};
async function openFile(file,action) {
    if (file.size>32*1024*1024) return message("El límite es de 32 MiB.",true);
    try {
        if (action==="open") return request("open",0,1,undefined,file.name,file);
        const bytes = new Uint8Array(await file.arrayBuffer());
        if (String.fromCharCode(...bytes.subarray(0,5)) !== "%PDF-")
            return message("Falta la cabecera PDF. Se conserva la copia anterior.",true);
        request(action,page,zoom,bytes);
    } catch { message("No se pudo leer el archivo.",true); }
}
// Dropping a PDF or XDP on the preview opens it like Abrir PDF, under the same conditions.
// Elsewhere a stray drop is ignored, so the browser never navigates away from unsaved edits.
const preview=$("canvas").parentElement;
let dragDepth=0;
const carriesFiles=event=>event.dataTransfer?.types.includes("Files");
const nativeDrop=event=>event.target.closest?.(".file-box");
const canOpen=()=>!$("open").disabled && !document.querySelector("dialog[open]");
function endDrag() { dragDepth=0; preview.classList.remove("dropping"); }
document.addEventListener("dragover",event=>{
    if (!carriesFiles(event) || nativeDrop(event)) return;
    event.preventDefault();
    event.dataTransfer.dropEffect=preview.contains(event.target) && canOpen() ? "copy" : "none";
});
document.addEventListener("drop",event=>{ if (carriesFiles(event) && !nativeDrop(event)) event.preventDefault(); });
preview.addEventListener("dragenter",event=>{
    if (!carriesFiles(event)) return;
    dragDepth++;
    preview.classList.toggle("dropping",canOpen());
});
preview.addEventListener("dragleave",()=>{ if (--dragDepth<=0) endDrag(); });
preview.addEventListener("drop",event=>{
    endDrag();
    if (!carriesFiles(event) || !canOpen()) return;
    const files=Array.from(event.dataTransfer.files);
    const file=files.find(item=>/\.(pdf|xdp)$/i.test(item.name) || item.type==="application/pdf");
    if (!file) return message(files.length ? "Suelta un archivo PDF o XDP." : "No se pudo leer el archivo.",true);
    openFile(file,"open");
});
for (const button of document.querySelectorAll("[data-office]"))
    button.onclick=()=>request("office",page,zoom,undefined,undefined,button.dataset.office);
function saveCopy() {
    if (policy==="partial") download(current,"original.pdf");
    else if (encryptedSource && policy==="unsupported") download(encryptedSource,"original.pdf");
    else if (encryptedSource) showEncryption();
    else download(current,"documento.pdf");
}
$("save").onclick = () => form.dirty ? saveForm(true) : saveCopy();
function showEncryption() {
    $("encryptError").textContent="";
    encryptionMode();
    $("encryptDialog").showModal();
}
function encryptionMode() {
    const byCertificate=$("byCertificate").checked;
    $("passwords").disabled=$("passwords").hidden=byCertificate;
    $("certificateAccess").disabled=$("certificateAccess").hidden=!byCertificate;
    $("encryptError").textContent="";
}
$("byCertificate").onchange=encryptionMode;
$("protect").onclick=showEncryption;
$("cancelEncrypt").onclick=()=>$("encryptDialog").close();
$("encryptDialog").onclose=()=>$("encryptForm").reset();
$("encryptForm").onsubmit=event=>{
    event.preventDefault();
    const user=$("userPassword").value,owner=$("ownerPassword").value;
    const byCertificate=$("byCertificate").checked,files=Array.from($("recipients").files);
    if (byCertificate && (!files.length || files.length>32 || files.some(f=>!f.size || f.size>131072))) {
        $("encryptError").textContent="Elige entre 1 y 32 certificados DER de hasta 128 KiB cada uno.";
        return;
    }
    if (!byCertificate && (user===owner || ![user,owner].every(s=>/^[ -~]{1,127}$/.test(s)))) {
        $("encryptError").textContent="Usa dos contraseñas ASCII distintas.";
        return;
    }
    const permissions=Number($("encryptForm").elements.namedItem("rights").value);
    $("encryptForm").reset();
    $("encryptDialog").close();
    request("protect",page,zoom,current,undefined,byCertificate ? {certificates:new Blob(files),permissions} : {user,owner,permissions});
};
function keyMode() {
    const pfx=$("usePfx").checked;
    $("pfxKeys").hidden=$("pfxKeys").disabled=!pfx;
    $("derKeys").hidden=$("derKeys").disabled=pfx;
}
$("usePfx").onchange=keyMode;
$("cancelUnlock").onclick=()=>$("unlockDialog").close();
$("unlockDialog").onclose=()=>{
    if (!$("unlockDialog").open) { $("unlockForm").reset(); lockedFile=undefined; }
};
$("unlockForm").onsubmit=event=>{
    event.preventDefault();
    const file=lockedFile,password=$("openPassword").value;
    const recipient=!$("recipientKeys").disabled;
    const certificate=$("recipient").files[0],key=$("recipientKey").files[0];
    const usePfx=recipient && $("usePfx").checked;
    const pfx=$("recipientPfx").files[0],passphrase=$("pfxPassword").value;
    if (usePfx && (!pfx?.size || pfx.size>1048576 || !passphrase)) {
        $("unlockError").textContent="Elige un archivo PFX de hasta 1 MiB e indica su contraseña.";
        return;
    }
    if (recipient && !usePfx && (!certificate?.size || certificate.size>131072 || !key?.size || key.size>32768)) {
        $("unlockError").textContent="Selecciona un certificado de hasta 128 KiB y una clave de hasta 32 KiB.";
        return;
    }
    $("unlockForm").reset();
    $("unlockDialog").close();
    request("open",0,1,undefined,file.name,usePfx ? {file,pfx,passphrase} : recipient ? {file,certificate,key} : {file,password});
};
$("ltaPin").oninput=$("ltaXml").onchange=$("archiveField").oninput=$("tsaRoot").onchange=$("trustRoot").onchange=$("evidence").onchange=()=>$("trustReport").textContent="";
$("sealRequest").onclick=()=>seal(true);
$("sealFinish").onclick=()=>seal(false);
function seal(prepare) {
    const name=$("sealName").value.trim(),approval=$("archiveField").value.trim();
    const root=$("trustRoot").files[0],tsa=$("tsaRoot").files[0],token=$("sealToken").files[0];
    const groups=["sealCerts","sealCrl","sealOcsp"].map(id=>Array.from($(id).files));
    const files=groups.flat();
    if (!name || !approval || files.length>64 || files.some(f=>!f.size) ||
        files.reduce((total,file)=>total+file.size,0)>8388608)
        return message("Indica el campo firmado y el nombre del sello. Se admiten hasta 64 archivos DER y 8 MiB en total.",true);
    if (!prepare && (!root?.size || root.size>131072 || (tsa && (!tsa.size || tsa.size>131072)) ||
        !token?.size || token.size>36864))
        return message("Selecciona la raíz de confianza y un token o respuesta RFC 3161 de hasta 36 KiB.",true);
    request("archiveSeal",page,zoom,current,undefined,{approval,name,files:groups.map(g=>new Blob(g)),
        ...(prepare ? {} : {token,root,tsa})});
}
$("validateTrust").onclick=()=>validateTrust(false);
$("validateLta").onclick=()=>validateTrust(true);
function validateTrust(strict) {
    const root=$("trustRoot").files[0],tsa=$("tsaRoot").files[0],files=Array.from($("evidence").files);
    $("trustReport").textContent="";
    if (!root?.size || root.size>131072 || (tsa && (!tsa.size || tsa.size>131072)) || files.length>16 || files.reduce((total,file)=>total+file.size,0)>4194304)
        return message("Selecciona raíces de hasta 128 KiB cada una y hasta 16 archivos de evidencia, con un máximo total de 4 MiB.",true);
    const archive=$("archiveField").value.trim(),xml=$("ltaXml").files[0],pin=$("ltaPin").value.trim();
    if (strict && (!archive || !xml?.size || xml.size>8388608 || !/^[0-9a-f]{64}$/i.test(pin)))
        return message("Indica la aprobación, un XML de hasta 8 MiB y la huella SHA-256 de confianza.",true);
    request("validateTrust",page,zoom,current,undefined,strict ? {root,tsa,archive,xml,pin} :
        {root,tsa,archive,evidence:new Blob(files)});
}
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
