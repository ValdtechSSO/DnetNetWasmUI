const $=id=>document.getElementById(id);
export function showHistory(states,current,jump) {
    const list=$("snapshots");
    list.replaceChildren();
    states.forEach(({label,bytes,page},i)=>{
        const button=document.createElement("button");
        button.textContent=(i+1)+" · "+label+" · pág. "+(page+1)+" · "+(bytes.length/1024).toFixed(1)+" KiB";
        if (i===current) {
            button.disabled=true;
            button.setAttribute("aria-current","true");
        }
        button.onclick=()=>{
            $("timeline").close();
            jump(i);
        };
        list.append(button);
    });
    $("timeline").showModal();
}
$("closeHistory").onclick=()=>$("timeline").close();
$("timeline").onclose=()=>$("snapshots").replaceChildren();

const urls=[];
function clearMaps() {
    for (const url of urls) URL.revokeObjectURL(url);
    urls.length=0;
    $("diffRows").replaceChildren();
}
export function showComparison({same,changes,total}) {
    $("diffSummary").textContent=changes.length+" de "+total+" páginas con diferencias. "+
        (same ? "Coinciden el número de páginas, los marcadores, los campos y las etiquetas revisadas." :
            "Hay cambios en la estructura del documento.")+" Comparación por posición a 36 ppp.";
    let start=0;
    function populate() {
        clearMaps();
        for (const {details,image} of changes.slice(start,start+6)) {
            const [number,pixels,structure,text,before,after]=details;
            const row=document.createElement("article");
            const info=document.createElement("div");
            const heading=document.createElement("strong");
            heading.textContent="Página "+number+" · "+pixels+" píxeles distintos"+(structure ? " · Estructura distinta" : "");
            info.append(heading);
            row.append(info);
            if (text) {
                for (const [label,value] of [["Actual",before],["Segundo PDF",after]]) {
                    const p=document.createElement("p");
                    p.textContent=label+" · "+(value??"Página ausente");
                    info.append(p);
                }
            }
            if (image) {
                const img=document.createElement("img");
                img.alt="Píxeles distintos en rojo, página "+number;
                img.src=URL.createObjectURL(new Blob([image],{type:"image/png"}));
                urls.push(img.src);
                row.append(img);
            }
            $("diffRows").append(row);
        }
        $("diffPrev").disabled=start===0;
        $("diffNext").disabled=start+6>=changes.length;
        $("diffInterval").textContent=changes.length ? (start+1)+"–"+Math.min(start+6,changes.length)+" de "+changes.length : "";
        $("comparison").scrollTop=0;
    }
    $("diffPrev").onclick=()=>{ start-=6;populate(); };
    $("diffNext").onclick=()=>{ start+=6;populate(); };
    populate();
    $("comparison").showModal();
}
$("closeComparison").onclick=()=>$("comparison").close();
$("comparison").onclose=()=>{
    clearMaps();
    $("diffPrev").onclick=$("diffNext").onclick=null;
};
