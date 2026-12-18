// Keep the visible summary of each drop zone in step with its native file input.
// The input stays on top of the zone, so clicks, keyboard focus and drops are native.
const native = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,"value");
const size = n => n<1024 ? n+" B" : n<1048576 ? (n/1024).toFixed(1)+" KiB" : (n/1048576).toFixed(1)+" MiB";

export function bindFileFields(root) {
    for (const box of root.querySelectorAll(".file-box")) {
        const input = box.querySelector("input[type=file]");
        const name = box.querySelector(".file-name"), hint = box.querySelector(".file-hint");
        const show = () => {
            const files = Array.from(input.files ?? []);
            box.classList.toggle("chosen",files.length>0);
            name.textContent = files.length>1 ? files.length+" archivos" : files[0]?.name ??
                (input.multiple ? "Elegir archivos" : "Elegir archivo");
            hint.textContent = files.length>1 ? files.map(file=>file.name).join(", ") : files.length ? size(files[0].size) :
                input.multiple ? "o arrástralos aquí" : "o arrástralo aquí";
            box.title = files.map(file=>file.name).join("\n");
        };
        input.addEventListener("change",show);
        // The Lab clears selections by assigning "", which raises no change event.
        Object.defineProperty(input,"value",{configurable:true,
            get() { return native.get.call(this); },
            set(value) { native.set.call(this,value); show(); }});
        input.addEventListener("dragenter",()=>box.classList.toggle("over",!input.disabled));
        for (const type of ["dragleave","drop"]) input.addEventListener(type,()=>box.classList.remove("over"));
        show();
    }
}
