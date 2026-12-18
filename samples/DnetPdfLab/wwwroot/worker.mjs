import { recognizeLocal } from "./local-ocr.mjs";
import { open } from "./browser/DnetPdfLab.mjs";

const engine = open();
let count = 0;
self.onmessage = async ({data}) => {
    try {
        const pdf = await engine;
        let {action, bytes, index, zoom, text} = data;
        if (action==="protect") {
            const {user,owner,permissions,certificates}=data.change;
            const encrypted=(certificates
                ? pdf.protectRecipients(bytes,new Uint8Array(await certificates.arrayBuffer()),permissions)
                : pdf.protect(bytes,user,owner,permissions)).slice();
            self.postMessage({encrypted},[encrypted.buffer]);
            return;
        }
        if (action==="archiveSeal") {
            const {approval,name,files,token,root,tsa}=data.change;
            const parts=await Promise.all([...files,token,root,tsa].map(async f=>
                f ? new Uint8Array(await f.arrayBuffer()) : new Uint8Array()));
            const seal=pdf.archiveSeal(bytes,approval,name,...parts).slice();
            self.postMessage({seal,request:!token},[seal.buffer]);
            return;
        }
        if (action==="validateTrust") {
            const root=new Uint8Array(await data.change.root.arrayBuffer());
            const evidence=data.change.evidence ? new Uint8Array(await data.change.evidence.arrayBuffer()) : new Uint8Array();
            const tsa=data.change.tsa ? new Uint8Array(await data.change.tsa.arrayBuffer()) : new Uint8Array();
            const {xml,pin,archive}=data.change;
            const trust=xml ? pdf.validateLta(bytes,root,tsa,archive,new Uint8Array(await xml.arrayBuffer()),pin)
                : pdf.validateTrust(bytes,root,evidence,archive,tsa);
            self.postMessage({trust});
            return;
        }
        if (action==="compare") {
            const same=pdf.compare(bytes),changes=[];
            let total=0,budget=4*1024*1024;
            for (;;) {
                const row=pdf.difference();
                if (!row) break;
                if (++total%10===0) self.postMessage({progress:"Comparando página "+total});
                if (row==="[]") continue;
                let image;
                if (changes.length<12 && budget>0) {
                    const png=pdf.differenceMap();
                    if (png.length<=budget) { image=png.slice();budget-=image.length; }
                }
                changes.push({details:JSON.parse(row),image});
            }
            self.postMessage({comparison:{same,total,changes}});
            return;
        }
        const unlock=action==="open" && data.change?.file instanceof Blob;
        if (unlock) {
            const encrypted=new Uint8Array(await data.change.file.arrayBuffer());
            const {file,certificate,key,password,pfx,passphrase}=data.change;
            try {
                if (pfx) {
                    const secret=new Uint8Array(await pfx.arrayBuffer());
                    try { bytes=pdf.unlockPfx(encrypted,secret,passphrase).slice(); }
                    finally { secret.fill(0); }
                } else if (certificate) {
                    const der=new Uint8Array(await certificate.arrayBuffer());
                    const secret=new Uint8Array(await key.arrayBuffer());
                    try { bytes=pdf.unlockRecipient(encrypted,der,secret).slice(); }
                    finally { secret.fill(0); }
                } else bytes=pdf.unlock(encrypted,password).slice();
            } catch { self.postMessage({locked:file,recipient:!!certificate || !!pfx,pfx:!!pfx,rejected:true}); return; }
        }
        if (action==="open" && data.change instanceof Blob && /\.xdp$/i.test(data.change.name)) {
            if (data.change.size>2097152) throw Error("El límite de XDP es 2 MiB.");
            bytes=pdf.importXdp(new Uint8Array(await data.change.arrayBuffer())).slice();
        } else if (action==="open" && data.change instanceof Blob) {
            const file=data.change;
            const head=new Uint8Array(await file.slice(0,1024).arrayBuffer());
            if (String.fromCharCode(...head.subarray(0,5))!=="%PDF-") throw Error("Falta la cabecera PDF.");
            const end=pdf.prefixSize(head,file.size);
            if (end>0 && end<file.size) {
                const prefix=new Uint8Array(await file.slice(0,end).arrayBuffer());
                const image=pdf.firstPage(prefix,file.size).slice();
                if (image.length) self.postMessage({early:image,end,size:file.size},[image.buffer]);
                bytes=new Uint8Array(file.size);
                bytes.set(prefix);
                bytes.set(new Uint8Array(await file.slice(end).arrayBuffer()),end);
            } else bytes=new Uint8Array(await file.arrayBuffer());
        }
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
        if (action === "formSample") bytes = pdf.formSample().slice();
        if (action === "sample") bytes = pdf.sample().slice();
        let missing = false, words;
        if (["open","sample","formSample","restore","undo","redo","jump"].includes(action)) {
            const local=action==="open" && !unlock && data.change instanceof Blob && !/\.xdp$/i.test(data.change.name);
            count = local || action==="restore" && data.partial ? pdf.openLocal(bytes) : pdf.load(bytes);
            if (count<0) {
                if (action!=="open" || unlock) throw Error("No se pudo descifrar el PDF.");
                self.postMessage({locked:data.change,recipient:count===-100});
                return;
            }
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
        } else if (action==="prepare" || action==="sign" || action==="stampRequest") {
            const cms=action!=="prepare" ? new Uint8Array(await data.change.file.arrayBuffer()) : new Uint8Array();
            const token=data.change.token ? new Uint8Array(await data.change.token.arrayBuffer()) : new Uint8Array();
            if (action!=="prepare" && !cms.length) throw Error("Falta la firma CMS.");
            bytes=pdf.signature(data.change.id,cms,data.change.claimed ?? 0,action==="stampRequest",token).slice();
            if (action==="stampRequest") {
                self.postMessage({stampRequest:bytes},[bytes.buffer]);
                return;
            }
            if (action==="prepare") {
                self.postMessage({payload:bytes},[bytes.buffer]);
                return;
            }
            count=pdf.load(bytes);
            if (pdf.mode()!=="signed") throw Error("Firma no reconocida.");
        } else if (action === "fill") {
            let font=new Uint8Array();
            if (data.change.values.some(([,value])=>/[^\x00-\xff]/.test(value))) {
                const response=await fetch(new URL("./ocr/LiberationSansRegular.ttf",import.meta.url));
                if (!response.ok) throw Error("No se pudo cargar la fuente del formulario.");
                font=new Uint8Array(await response.arrayBuffer());
            }
            bytes=pdf.fill(JSON.stringify(data.change.values),font,data.change.calculate).slice();
            count=pdf.load(bytes);
        } else if (action === "ocr") {
            ({bytes,words}=await recognizeLocal(pdf,count,new URL("./ocr/",import.meta.url),data.change,
                (page,total)=>self.postMessage({progress:"OCR · Página "+page+" de "+total})));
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
        const png = pdf.render(index,zoom*1.6).slice();
        const info = pdf.inspect(index);
        let fields;
        try { fields=JSON.parse(pdf.fields(index)); }
        catch { fields={unavailable:true}; }
        self.postMessage({count,index,info,png,bytes,zoom,missing,words,fields,original:unlock ? data.change.file : null,mode:pdf.mode(),review:pdf.review(),hasOcr:pdf.hasOcr()},bytes ? [png.buffer,bytes.buffer] : [png.buffer]);
    } catch (error) {
        self.postMessage({error:String(error.message ?? error).slice(0,200)});
    }
};
