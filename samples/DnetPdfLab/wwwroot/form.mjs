const $ = id => document.getElementById(id);

// Draft values span pages. Keys are local to one worker revision and never
// derived from user-controlled PDF names or labels.
export function formEditor(refresh, apply, closeVisual) {
    const layer=$("fieldLayer"), panel=$("formPanel"), toggle=$("formMode");
    const drafts=new Map();
    let model, active=false, selected=-1, detail, entries=[], busy=false;
    const valueOf = c => drafts.get(c.id) ?? c.value;
    const isButton = c => c.kind==="checkbox" || c.kind==="radio";

    function sync(input,c) {
        const value=valueOf(c);
        if (isButton(c)) input.checked=value===c.on;
        else input.value=value;
    }
    function edit(input,c) {
        const value=isButton(c) ? (input.checked ? c.on : "Off") : input.value;
        if (value===c.value) drafts.delete(c.id);
        else drafts.set(c.id,value);
        for (const item of entries) {
            if (item.c.id!==c.id) continue;
            if (input!==item.input) sync(item.input,item.c);
            item.box.classList.toggle("dirty",drafts.has(c.id));
        }
        if (detail && detail!==input && entries[selected]?.c.id===c.id) sync(detail,entries[selected].c);
        refresh();
    }
    function control(c,i,parent,large) {
        const input=document.createElement(c.kind==="multiline" ? "textarea" : c.kind==="choice" ? "select" : "input");
        if (isButton(c)) {
            input.type=c.kind;
            if (c.kind==="radio") input.name=(large ? "side-" : "sheet-")+c.id;
        } else if (c.kind==="choice" || c.kind==="combo") {
            let list=input;
            if (c.kind==="combo") {
                list=document.createElement("datalist");
                list.id=(large ? "options-side-" : "options-")+i;
                input.setAttribute("list",list.id);
                parent.append(list);
            }
            if (c.kind==="choice" && !c.options.some(([code])=>code===c.value)) {
                const current=new Option(c.value || "Elegir…",c.value);
                current.disabled=true;
                list.append(current);
            }
            for (const [code,label] of c.options) list.append(new Option(label,code));
        }
        if (!isButton(c) && c.kind!=="choice") input.maxLength=c.limit;
        const label=c.kind==="radio" ? c.label+" · "+c.on : c.label;
        input.autocomplete="off";
        input.setAttribute("aria-label",large ? "Editar "+label : label);
        input.title=label;
        input.dataset.field=c.name;
        input.oninput=()=>edit(input,c);
        sync(input,c);
        parent.append(input);
        return input;
    }

    function select(i,focus=false) {
        if (!entries[i]) return;
        if (selected!==i) {
            entries[selected]?.box.classList.remove("selected");
            selected=i;
            const {box,c}=entries[i];
            box.classList.add("selected");
            $("fieldPosition").textContent="Campo "+(i+1)+" de "+entries.length+" en esta página";
            const label=document.createElement("label");
            label.textContent=c.label+(c.kind==="radio" ? " · "+c.on : "");
            $("fieldDetail").replaceChildren(label);
            detail=control(c,i,label,true);
            update(busy);
        }
        if (focus) {
            entries[i].input.focus({preventScroll:true});
            entries[i].input.scrollIntoView({block:"nearest",inline:"nearest"});
        }
    }

    function mount(c,i) {
        const {width,height,rotation}=model;
        const u=(c.x+c.w/2)/width, v=(c.y+c.h/2)/height;
        const [cx,cy]=rotation===90 ? [1-v,u] : rotation===180 ? [1-u,1-v] : rotation===270 ? [v,1-u] : [u,v];
        const sideways=rotation===90 || rotation===270;
        const w=c.w/(sideways ? height : width), h=c.h/(sideways ? width : height);
        const box=document.createElement("div");
        box.className="field";
        box.classList.toggle("dirty",drafts.has(c.id));
        const size=Math.min(12,c.h*(c.kind==="multiline" ? .4 : .72));
        Object.assign(box.style,{left:(cx-w/2)*100+"%",top:(cy-h/2)*100+"%",width:w*100+"%",height:h*100+"%",
            transform:"rotate("+rotation+"deg)",fontSize:100*size/(sideways ? height : width)+"cqw"});
        const input=control(c,i,box,false);
        input.onfocus=()=>select(i);
        layer.append(box);
        return {box,c,input};
    }
    function render() {
        layer.replaceChildren();
        $("fieldDetail").replaceChildren();
        selected=-1; detail=null; entries=[];
        toggle.hidden=!model?.count;
        $("formSample").hidden=!!model?.count;
        toggle.textContent=active ? "Cerrar formulario" : "Rellenar formulario · "+(model?.count ?? 0);
        toggle.setAttribute("aria-pressed",String(active));
        layer.hidden=panel.hidden=!active;
        if (active) {
            entries=model.controls.map(mount);
            $("fieldPosition").textContent="Sin campos editables en esta página";
            select(0);
        }
    }
    function update(locked) {
        busy=locked;
        layer.inert=panel.inert=busy;
        toggle.disabled=busy || drafts.size>0;
        $("fieldPrev").disabled=busy || selected<=0;
        $("fieldNext").disabled=busy || selected+1>=entries.length;
        $("applyForm").disabled=$("discardForm").disabled=busy || drafts.size===0;
        $("fieldHint").textContent=drafts.size
            ? drafts.size+(drafts.size===1 ? " campo modificado." : " campos modificados.")+" Descargar aplica los cambios."
            : "Escribe sobre la página o edita aquí el campo seleccionado.";
    }
    toggle.onclick=()=>{
        closeVisual();
        active=!active;
        render();
        refresh();
    };
    $("fieldPrev").onclick=()=>select(selected-1,true);
    $("fieldNext").onclick=()=>select(selected+1,true);
    $("discardForm").onclick=()=>{drafts.clear();render();refresh();};
    $("applyForm").onclick=()=>apply(false);
    return {
        update,
        get dirty() {return drafts.size!==0;},
        changes:()=>Array.from(drafts),
        close() { active=false;render(); },
        show(data,action) {
            if (!["view","find"].includes(action)) drafts.clear();
            if (action==="open" || action==="sample") active=false;
            if (action==="formSample") active=true;
            model=data;
            if (!model?.count) active=false;
            render();
        }
    };
}
