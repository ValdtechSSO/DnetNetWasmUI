const $=id=>document.getElementById(id);

export function scriptDialog(download) {
    const dialog=$("scriptDialog"),status=$("scriptStatus");
    let worker,timer,proposed=false;
    const hint=$("reviewHint").textContent;
    $("automate").onchange=()=>{
        $("automationOptions").hidden=!$("automate").checked;
        $("formOptions").hidden=$("automate").checked;
    };
    function stop() {
        clearTimeout(timer);
        worker?.terminate();
        worker=undefined;
        proposed=false;
        $("scriptReview").hidden=true;
        $("scriptSetup").hidden=false;
        $("scriptCode").textContent="";
    }
    function fail() {
        stop();
        status.textContent="No se pudo completar la operación. Revisa el archivo, las reglas, los límites y los valores. No se descargó ninguna copia.";
    }
    function send(data,timeout) {
        $("scriptReview").hidden=$("scriptSetup").hidden=true;
        status.textContent="Procesando en un worker local…";
        timer=setTimeout(fail,timeout);
        worker.postMessage(data);
    }
    $("reviewScripts").onclick=()=>{
        status.textContent="";
        dialog.showModal();
    };
    $("scriptCancel").onclick=()=>dialog.close();
    dialog.onclose=()=>{
        stop();
        $("scriptData").value=$("scriptFile").value=$("scriptValues").value="";
        for (const id of ["keepXfa","automate","simulateSave","simulatePrint"]) $(id).checked=false;
        $("automate").onchange();
    };
    $("scriptStart").onclick=()=>{
        const automation=$("automate").checked;
        const file=$("scriptFile").files[0],datasets=automation ? null : $("scriptData").files[0];
        const packet=/\.(xdp|xml)$/i.test(file?.name);
        if (automation && packet) {
            status.textContent="La automatización requiere un PDF sin firmar.";
            return;
        }
        if (datasets && (!datasets.size || !packet || datasets.size+file.size>2097152)) {
            status.textContent="Elige una plantilla y datos XML de hasta 2 MiB en total.";
            return;
        }
        if (!file?.size || file.size>(packet ? 2097152 : 33554432)) {
            status.textContent="Elige un PDF de hasta 32 MiB o un XDP de hasta 2 MiB.";
            return;
        }
        worker=new Worker(new URL("./script-worker.mjs",import.meta.url),{type:"module"});
        const current=worker;
        worker.onerror=()=>{ if (worker===current) fail(); };
        worker.onmessage=({data})=>{
            if (worker!==current || !dialog.open) return;
            clearTimeout(timer);
            if (data.error) return fail();
            if (data.empty) {
                stop();
                status.textContent="No hay operaciones que exportar para estos eventos.";
                return;
            }
            if (data.bytes) {
                stop();
                status.textContent="Copia procesada y descargada.";
                if (data.archive) download(data.bytes,"automatizacion.zip","application/zip");
                else download(data.bytes,"formulario-procesado.pdf");
                return;
            }
            proposed=!!data.proposed;
            status.textContent=proposed ? "Archivos propuestos" : data.automation ? "Secuencia de Acrobat" : data.target+" · "+data.activity;
            $("reviewHint").textContent=proposed ? "Revisa todos los archivos. El ZIP puede incluir datos de formulario y acciones PDF. Cancela para descartarlo." : hint;
            $("scriptApprove").textContent=proposed ? "Autorizar y descargar ZIP" : data.automation ? "Evaluar secuencia" : "Ejecutar esta acción";
            $("scriptCode").textContent=data.source;
            $("scriptReview").hidden=false;
            $("scriptCode").scrollTop=0;
            $("scriptCode").focus();
        };
        if (automation) return send({file,automation,save:$("simulateSave").checked,print:$("simulatePrint").checked},30000);
        send({file,packet,datasets,edits:$("scriptValues").value.trim() || "{}",keep:$("keepXfa").checked},30000);
    };
    $("scriptApprove").onclick=()=>send(proposed ? {exportApproved:true} : {approve:true},5000);
}
