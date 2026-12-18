const $=id=>document.getElementById(id);
export function visualEditor(send,notify) {
    const layer=$("objects");
    let width,height,turn,selected,items=[],busy=false,version=0,proof;
    const clamp=(n,max)=>Math.max(0,Math.min(n,max));
    function setControls() {
        for(const key of ["itemWidth","itemHeight","line","commitVisual","cancelVisual","proof","removeVisual"])
            $(key).disabled=busy || !selected || key==="itemWidth" && selected.text!==null ||
                key==="removeVisual" && selected.slot<0;
        $("lineLabel").hidden=selected?.text==null;
        layer.inert=busy;
    }
    function position(item,button) {
        const {x,y,w,h}=item;
        const a=x/width,b=y/height,c=w/width,d=h/height;
        const [left,top,r,s]=turn===90 ? [1-b-d,a,d,c] : turn===180 ? [1-a-c,1-b-d,c,d] :
            turn===270 ? [b,1-a-c,d,c] : [a,b,c,d];
        Object.assign(button.style,{left:left*100+"%",top:top*100+"%",width:r*100+"%",height:s*100+"%"});
    }
    function clearProof() {
        if (proof) {
            $("page").src=proof.previous;
            URL.revokeObjectURL(proof.url);
            proof=null;
        }
    }
    function select(item) {
        if (selected===item) return;
        clearProof();
        if (selected) {
            const {button,slot}=selected;
            if (slot<0) button.remove();
            else { position(items.find(v=>v.slot===slot),button); button.setAttribute("aria-pressed","false"); }
        }
        selected=item;
        if (item) {
            item.button.setAttribute("aria-pressed","true");
            $("line").value=item.text??"";
            $("itemHeight").value=item.h;
            $("itemWidth").value=item.w;
        }
        setControls();
    }
    function move(dx,dy) {
        clearProof();
        selected.x=clamp(selected.x+dx,width-selected.w);
        selected.y=clamp(selected.y+dy,height-selected.h);
        position(selected,selected.button);
    }
    function mount(item) {
        const button=document.createElement("button");
        button.setAttribute("aria-label",item.text!==null ? "Editar "+item.text : item.rect ? "Rectángulo" : "Imagen");
        button.setAttribute("aria-pressed","false");
        position(item,button);
        layer.append(button);
        const activate=()=>{ if (selected?.button!==button) select({...item,button}); };
        button.onclick=activate;
        let drag;
        button.onpointerdown=e=>{
            if (e.button!==0) return;
            activate();
            button.setPointerCapture(e.pointerId);
            drag=[e.clientX,e.clientY];
        };
        button.onlostpointercapture=()=>drag=null;
        button.onpointermove=e=>{
            if (!drag || selected?.button!==button) return;
            const dx=(e.clientX-drag[0])/layer.clientWidth,dy=(e.clientY-drag[1])/layer.clientHeight;
            drag=[e.clientX,e.clientY];
            const [u,v]=delta(dx,dy);
            move(u*width,v*height);
        };
        button.onkeydown=e=>{
            if (e.key==="Escape") { select(null);return; }
            const args={ArrowUp:[0,-1],ArrowDown:[0,1],ArrowRight:[1,0],ArrowLeft:[-1,0]}[e.key];
            if (!Array.isArray(args)) return;
            e.preventDefault();
            activate();
            const [x,y]=delta(...args);
            move(x*(e.shiftKey?10:1),y*(e.shiftKey?10:1));
        };
        if (item.slot<0) { activate(); button.focus(); }
    }
    function delta(x,y) { return turn===90 ? [y,-x] : turn===180 ? [-x,-y] : turn===270 ? [-y,x] : [x,y]; }
    function add(kind,w,h,extra) {
        const fit=Math.min(1,width*.8/w,height*.8/h);
        w*=fit; h*=fit;
        mount({kind,slot:-1,x:(width-w)/2,y:(height-h)/2,w,h,text:null,...extra});
    }
    $("newText").onclick=()=>add("newText",90,15,{text:"Nuevo texto"});
    $("newBox").onclick=()=>add("newBox",96,40,{rect:true});
    $("newImage").onclick=()=>$("picture").click();
    $("picture").onchange=async()=>{
        const file=$("picture").files[0],ticket=version;
        $("picture").value="";
        if (!file) return;
        let bitmap;
        try {
            if (file.size>8388608 || !["image/jpeg","image/png"].includes(file.type)) throw Error();
            bitmap=await createImageBitmap(file);
            if (ticket!==version || busy) return;
            const w=bitmap.width,h=bitmap.height;
            if (w*h>4194304) throw Error();
            const canvas=document.createElement("canvas");
            canvas.width=w; canvas.height=h;
            const ctx=canvas.getContext("2d",{willReadFrequently:true});
            ctx.fillStyle="white";ctx.fillRect(0,0,w,h);ctx.drawImage(bitmap,0,0);
            const pixels=ctx.getImageData(0,0,w,h).data,rgb=new Uint8Array(8+3*w*h),view=new DataView(rgb.buffer);
            view.setInt32(0,w,true);view.setInt32(4,h,true);
            for (let i=0,k=8;i<pixels.length;i+=4) {rgb[k++]=pixels[i];rgb[k++]=pixels[i+1];rgb[k++]=pixels[i+2];}
            add("newImage",w*.75,h*.75,{rgb});
        } catch { notify("Usa un PNG o JPEG de hasta 8 MiB y 4 megapíxeles.",true); }
        finally { bitmap?.close(); }
    };
    function adjust() {
        if (!selected) return;
        clearProof();
        if (selected.text!==null) selected.text=$("line").value;
        const h=$("itemHeight").valueAsNumber;
        const w=selected.text!==null ? h*.6*selected.text.length : $("itemWidth").valueAsNumber;
        if (!(w>0 && w<=width && h>0 && h<=height)) return false;
        selected.h=h;selected.w=w;
        if (selected.text!==null) $("itemWidth").value=w.toFixed(2);
        move(0,0);
        return true;
    }
    for (const id of ["line","itemWidth","itemHeight"]) $(id).oninput=adjust;
    for (const [id,action] of [["commitVisual","visual"],["proof","proof"],["removeVisual","remove"]]) {
        $(id).onclick=()=>{
            if (!selected || busy) return;
            if (action!=="remove" && !adjust()) return notify("El objeto debe caber en la página y tener contenido.",true);
            const {button,...change}=selected;
            if (action==="remove") change.kind="remove";
            send(action==="proof" ? action : "visual",change);
        };
    }
    $("cancelVisual").onclick=()=>{select(null);notify("Ajustes descartados.");};
    function close() {
        version++;select(null);items=[];layer.replaceChildren();
        layer.hidden=$("editor").hidden=true;
        $("direct").setAttribute("aria-pressed","false");
    }
    $("direct").onclick=()=>{
        if (layer.hidden) send("items");
        else {close();notify("Edición visual cerrada.");}
    };
    return {
        close,
        busy(value) { busy=value;setControls(); },
        show(data) {
            close();
            [width,height,turn]=data;
            layer.hidden=$("editor").hidden=false;
            $("direct").setAttribute("aria-pressed","true");
            items=data.slice(3).map(([slot,x,y,w,h,text,rect])=>({kind:"change",slot,x,y,w,h,text,rect}));
            items.forEach(mount);
            notify(items.length+" objetos editables. Selecciona uno o añade contenido.");
        },
        preview(bytes) {
            clearProof();
            proof={previous:$("page").src,url:URL.createObjectURL(new Blob([bytes],{type:"image/png"}))};
            $("page").src=proof.url;
            notify("Vista previa sin guardar. Pulsa Aplicar para confirmar.");
        }
    };
}
