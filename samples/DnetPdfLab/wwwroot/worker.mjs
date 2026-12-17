import { open } from "./browser/DnetPdfLab.mjs";

const engine = open();
let count = 0;
self.onmessage = async ({data}) => {
    try {
        const pdf = await engine;
        let {action, bytes, index, zoom, text} = data;
        if (action === "sample") bytes = pdf.sample().slice();
        let missing = false;
        if (["open","sample","restore","undo","redo"].includes(action)) {
            count = pdf.load(bytes);
            if (data.quiet) return;
        } else if (action === "find") {
            const found = pdf.find(data.before.trim(),index);
            missing = found < 0;
            if (!missing) index = found;
        } else if (action !== "view") {
            bytes = pdf.edit(action,index,text,data.before,bytes ?? new Uint8Array()).slice();
            if (action === "extract") {
                self.postMessage({extracted:bytes},[bytes.buffer]);
                return;
            }
            count = pdf.load(bytes);
            if (action === "left") index--;
            if (action === "right" || action === "duplicate") index++;
        }
        index = Math.min(count-1,index);
        const info = pdf.inspect(index);
        const png = pdf.render(index,zoom*1.6).slice();
        self.postMessage({count,index,info,png,bytes,zoom,missing},bytes ? [png.buffer,bytes.buffer] : [png.buffer]);
    } catch (error) {
        self.postMessage({error:String(error.message ?? error).slice(0,200)});
    }
};
