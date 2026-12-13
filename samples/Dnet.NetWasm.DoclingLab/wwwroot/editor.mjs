import { setChoices } from "./selects.mjs";

export function blockEditor(t, send, edit) {
    const $ = id => document.getElementById(id);
    const dialog = $("editor"), text = $("edit-text"), grid = $("edit-grid"), role = $("edit-role");
    let current, cells;
    function open(index, row, count) {
        current = {index, row};
        const table = row.kind === "table";
        const kind = /^h[1-6]$/.test(row.kind) ? t("heading")+" "+row.kind[1] : t(row.kind);
        $("block-identity").textContent = [t("block")+" "+(index+1),kind,row.page && t("page")+" "+row.page].filter(Boolean).join(" · ");
        $("page-locator").hidden = $("table-inspector").hidden = true;
        $("coordinates").replaceChildren();
        $("cell-info").textContent = "";
        const editable = !row.truncated && row.kind !== "picture" &&
            (!table || (row.cells && row.cells.reduce((n,r) => n+r.length,0) <= 2000));
        $("up").disabled = index === 0;
        $("down-block").disabled = index === count-1;
        $("apply-edit").hidden = !editable;
        $("edit-note").textContent = t(editable ? "editNote" : "readOnly");
        $("properties").textContent = t("busy");
        text.hidden = table || !editable;
        text.value = text.hidden ? "" : row.text;
        grid.hidden = !table || !editable;
        grid.replaceChildren();
        cells = [];
        if (!grid.hidden) {
            const el = document.createElement("table");
            row.cells.forEach((values,r) => {
                const tr = el.insertRow();
                cells.push(values.map((value,c) => {
                    const field = document.createElement("textarea");
                    field.setAttribute("aria-label",t("cell")+" "+(r+1)+", "+(c+1));
                    field.value = value;
                    field.onfocus = () => { current.cell = [r,c]; describeCell(); };
                    tr.insertCell().append(field);
                    return field;
                }));
            });
            grid.append(el);
        }
        $("role-field").hidden = text.hidden;
        const roles = [["-1",t("keepRole")],["0",t("p")]];
        for (let i=1;i<=6;i++) roles.push([String(i),t("heading")+" "+i]);
        setChoices(role,t("role"),roles);
        dialog.showModal();
        send({inspect:index});
    }

    function describeCell() {
        if (!current.cell) return;
        const [r,c] = current.cell;
        const span = current.spans?.find(([row,col]) => row === r && col === c);
        let label = t("cell")+" "+(r+1)+", "+(c+1);
        if (span) {
            const [,,row,column,height,width] = span;
            label += " · "+t("anchor")+" "+(row+1)+", "+(column+1)+" · "+height+" × "+width;
        }
        $("cell-info").textContent = label;
    }

    function locate(box,width,height) {
        const [x,y,right,bottom] = box;
        for (const [key,value] of [["X",x],["Y",y],[t("widthPt"),right-x],[t("heightPt"),bottom-y]]) {
            const field = document.createElement("div");
            const label = document.createElement("dt"), measure = document.createElement("dd");
            label.textContent = key;
            measure.textContent = value.toLocaleString(document.documentElement.lang,{maximumFractionDigits:2})+" pt";
            field.append(label,measure);
            $("coordinates").append(field);
        }
        if (!width || !height) return;
        const page = $("page-locator");
        page.hidden = false;
        const scale = 94/Math.max(width,height);
        page.style.width = width*scale+"px";
        page.style.height = height*scale+"px";
        Object.assign(page.firstElementChild.style,{
            left:100*x/width+"%",top:100*y/height+"%",width:100*(right-x)/width+"%",height:100*(bottom-y)/height+"%"
        });
    }

    function details(index, info) {
        if (!dialog.open || current.index !== index) return;
        const row = current.row;
        if (row.box) locate(row.box,info.pageWidth,info.pageHeight);
        if (info.rows != null) {
            $("table-inspector").hidden = false;
            $("table-shape").textContent = t("rows")+" "+info.rows+" · "+t("columns")+" "+info.columns;
            current.spans = info.spans;
            if (!grid.hidden) current.cell ??= [0,0];
            describeCell();
        }
        const values = [info.source,info.structure,info.parent,!row.box && t("noBox"),info.words && info.words+" "+t("wordsMode")];
        for (const [font,size,rgb] of info.styles)
            values.push(font+" "+size.toFixed(1)+" pt #"+rgb.toString(16).padStart(6,"0"));
        $("properties").textContent = values.filter(Boolean).join("  ·  ");
    }

    function submit(action,level,value="") {
        dialog.close();
        edit({action,index:current.index,level,value});
    }
    $("apply-edit").onclick = () => grid.hidden ? submit("text",Number(role.value),text.value)
        : submit("table",-1,JSON.stringify(cells.map(row=>row.map(field=>field.value))));
    $("up").onclick = () => submit("move",current.index-1);
    $("down-block").onclick = () => submit("move",current.index+1);
    $("undo").onclick = () => edit({action:"undo",index:0,level:0,value:""});
    return {open,details};
}
