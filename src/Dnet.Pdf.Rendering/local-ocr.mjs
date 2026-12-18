// Run inside a dedicated module worker. The application owns the local
// Tesseract.js distribution, trained languages and embeddable fonts.
export async function recognizeLocal(pdf,count,assets,options,progress) {
    const base=new URL("./",assets);
    if (base.origin!==self.location.origin) throw Error("Expected same-origin OCR assets.");
    const {languages,model,font,confidence}=options;
    const codes=[...new Set(languages)];
    if (codes.some(code=>!/^[a-z][a-z0-9_]{1,31}$/.test(code)) || codes.length>7 ||
        !(confidence>=0 && confidence<=100)) throw Error("Invalid OCR settings.");
    if (model) {
        const match=/^([a-z][a-z0-9_]{1,31})\.traineddata$/.exec(model.name);
        if (!match || codes.includes(match[1]) || model.size<1 || model.size>32*1024*1024)
            throw Error("Usa un modelo local distinto con nombre como fra.traineddata y hasta 32 MiB.");
        const data=new Uint8Array(await model.arrayBuffer());
        if (data[0]===31 && data[1]===139) throw Error("Usa el modelo .traineddata sin comprimir.");
        codes.push({code:match[1],data});
    }
    if (!codes.length) throw Error("Selecciona al menos un idioma.");
    if (font && (font.size<1 || font.size>8*1024*1024)) throw Error("La fuente debe ocupar hasta 8 MiB.");
    const fallback=font ? new Uint8Array(await font.arrayBuffer()) : new Uint8Array();
    const response=await fetch(new URL("LiberationSansRegular.ttf",base),{mode:"same-origin",redirect:"error"});
    if (!response.ok) throw Error("No se pudo cargar la fuente local.");
    const regular=new Uint8Array(await response.arrayBuffer());
    const {default: engine}=await import(base.href+"tesseract.esm.min.js");
    const ocr=await engine.createWorker(codes,1,{
        workerPath:base.href+"ocr-worker.js",workerBlobURL:false,langPath:base.href,corePath:base.href,
        cacheMethod:"none",errorHandler:()=>{}
    });
    try {
        pdf.beginOcr(regular,fallback);
        let words=0;
        for (let i=0;i<count;i++) {
            progress?.(i+1,count,words);
            const {data}=await ocr.recognize(pdf.scan().slice(),{},{tsv:true,text:false});
            words+=pdf.words(data.tsv,confidence);
        }
        if (!words) throw Error("No se reconocieron palabras.");
        return {bytes:pdf.finishOcr().slice(),words};
    } finally { await ocr.terminate(); }
}
