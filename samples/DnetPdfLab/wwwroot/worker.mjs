import { open } from "./browser/DnetPdfLab.mjs";

const engine = open();
let count = 0;
async function recognize(pdf) {
    const base = new URL("./ocr/",import.meta.url).href;
    const {default: engine} = await import(base+"tesseract.esm.min.js");
    const ocr = await engine.createWorker(["spa","eng"],1,{
        workerPath:base+"worker.min.js",workerBlobURL:false,langPath:base,corePath:base,
        cacheMethod:"none",errorHandler:()=>{}
    });
    try {
        pdf.beginOcr();
        let words = 0;
        for (let i=0;i<count;i++) {
            self.postMessage({progress:"OCR · Página "+(i+1)+" de "+count});
            const {data} = await ocr.recognize(pdf.scan().slice(),{},{tsv:true,text:false});
            words += pdf.words(data.tsv);
        }
        if (!words) throw new Error("No se reconocieron palabras.");
        return {bytes:pdf.finishOcr().slice(),words};
    } finally { await ocr.terminate(); }
}
self.onmessage = async ({data}) => {
    try {
        const pdf = await engine;
        let {action, bytes, index, zoom, text} = data;
        if (action === "thumbnails") {
            const previews = [];
            for (let i=index;i<Math.min(index+6,count);i++) previews.push(pdf.thumbnail(i).slice());
            self.postMessage({previews,index},previews.map(p=>p.buffer));
            return;
        }
        if (action==="office") {
            const office=pdf.office(data.change).slice();
            self.postMessage({office,format:data.change},[office.buffer]);
            return;
        }
        if (action==="items") {
            self.postMessage({items:JSON.parse(pdf.items(index))});
            return;
        }
        if (action === "sample") bytes = pdf.sample().slice();
        let missing = false, words;
        if (["open","sample","restore","undo","redo"].includes(action)) {
            count = pdf.load(bytes);
            if (data.quiet) return;
        } else if (action==="visual" || action==="proof") {
            const previous=bytes;
            const v=data.change;
            bytes=pdf.visual(index,v.kind,v.slot,v.x,v.y,v.w,v.h,v.text,v.rgb ?? new Uint8Array()).slice();
            count=pdf.load(bytes);
            if (action==="proof") {
                const proof=pdf.render(index,zoom*1.6).slice();
                count=pdf.load(previous);
                self.postMessage({proof},[proof.buffer]);
                return;
            }
        } else if (action === "ocr") {
            ({bytes,words} = await recognize(pdf));
            count = pdf.load(bytes);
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
        self.postMessage({count,index,info,png,bytes,zoom,missing,words,hasOcr:pdf.hasOcr()},bytes ? [png.buffer,bytes.buffer] : [png.buffer]);
    } catch (error) {
        self.postMessage({error:String(error.message ?? error).slice(0,200)});
    }
};
