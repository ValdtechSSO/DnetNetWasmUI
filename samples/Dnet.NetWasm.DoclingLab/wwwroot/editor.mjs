import { setChoices } from "./selects.mjs";

export function blockEditor(t, send, edit) {
    const $ = id => document.getElementById(id);
    const dialog = $("editor"), text = $("edit-text"), grid = $("edit-grid"), role = $("edit-role");
    let current, cells;
    function open(index, row, count) {
        current = {index, row};
        const table = row.kind === "table";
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

    function details(index, info) {
        if (!dialog.open || current.index !== index) return;
        const row = current.row;
        const values = [t("block")+" "+(index+1),info.source,info.structure,info.parent,row.page && t("page")+" "+row.page,
            row.box && row.box.map(n=>n.toFixed(1)).join(", ")+" pt",info.words && info.words+" "+t("wordsMode")];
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
