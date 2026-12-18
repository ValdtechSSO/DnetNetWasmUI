import {dotnet} from "./scripts/_framework/dotnet.js";

async function open() {
    const runtime=await dotnet.create();
    const exports=await runtime.getAssemblyExports("PdfScripts.dll");
    return exports.DnetPdfLab.Scripts.Exports;
}
const engine=open();
let pending,keep;
self.onmessage=async({data})=>{
    try {
        const job=await engine;
        if (data.file) {
            keep=data.keep;
            const datasets=data.datasets ? new Uint8Array(await data.datasets.arrayBuffer()) : new Uint8Array();
            pending=job.Begin(new Uint8Array(await data.file.arrayBuffer()),data.packet,data.edits,datasets);
        } else if (pending && data.approve) {
            pending=job.Approve(pending);
        } else throw Error();
        if (pending) {
            const {source,target,activity}=JSON.parse(pending);
            // Show invisible direction controls explicitly. Never render document strings as markup.
            const visible=text=>text.replace(/[\u061c\u200b-\u200f\u202a-\u202e\u2066-\u2069\ufeff]/g,
                c=>"\\u"+c.charCodeAt(0).toString(16).padStart(4,"0"));
            self.postMessage({source:visible(source),target:visible(target),activity});
        } else {
            const bytes=job.Finish(keep).slice();
            self.postMessage({bytes},[bytes.buffer]);
        }
    } catch { self.postMessage({error:true}); }
};
