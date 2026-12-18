import {dotnet} from "./scripts/_framework/dotnet.js";

async function open() {
    const runtime=await dotnet.create();
    const exports=await runtime.getAssemblyExports("PdfScripts.dll");
    return exports.DnetPdfLab.Scripts.Exports;
}
const engine=open();
let pending,keep,automation=false,proposed=false;
self.onmessage=async({data})=>{
    try {
        const job=await engine;
        if (data.file) {
            keep=data.keep;
            const datasets=data.datasets ? new Uint8Array(await data.datasets.arrayBuffer()) : new Uint8Array();
            const bytes=new Uint8Array(await data.file.arrayBuffer());
            automation=data.automation;
            pending=automation ? job.BeginAutomation(bytes,data.save,data.print) : job.Begin(bytes,data.packet,data.edits,datasets);
            if (automation && !pending) return self.postMessage({empty:true});
        } else if (automation && pending && data.approve && !proposed) {
            const source=job.Propose(pending);
            proposed=true;
            return self.postMessage(source ? {proposed:true,source} : {empty:true});
        } else if (proposed && data.exportApproved) {
            const bytes=job.ExportApproved().slice();
            return self.postMessage({bytes,archive:true},[bytes.buffer]);
        } else if (!automation && pending && data.approve) {
            pending=job.Approve(pending);
        } else throw Error();
        if (pending) {
            const {source,target,activity,actions}=JSON.parse(pending);
            // Show invisible direction controls explicitly. Never render document strings as markup.
            const visible=text=>text.replace(/[\u061c\u200b-\u200f\u202a-\u202e\u2066-\u2069\ufeff]/g,
                c=>"\\u"+c.charCodeAt(0).toString(16).padStart(4,"0"));
            if (automation) return self.postMessage({automation:true,source:actions.map((action,i)=>
                (i+1)+". "+action.activity+" · "+JSON.stringify(visible(action.target))+"\n"+visible(action.source)).join("\n\n")});
            self.postMessage({source:visible(source),target:visible(target),activity});
        } else {
            const bytes=job.Finish(keep).slice();
            self.postMessage({bytes},[bytes.buffer]);
        }
    } catch { self.postMessage({error:true}); }
};
