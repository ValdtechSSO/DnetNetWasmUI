// Fixed workloads for the published DoclingLab worker. No user files or network inputs.
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { readFile,writeFile } from "node:fs/promises";
import { createServer } from "node:http";
import { execFileSync } from "node:child_process";

const [report,baseline] = process.argv.slice(2);
if (!report) throw Error("Usage: node scale-wasm.mjs REPORT.json [BASELINE.json]");
const publish = new URL("../../../samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish/",import.meta.url);

async function measure(name) {
    const io = await import("./lab-io.mjs");
    const engine = await io.open();
    const encoder = new TextEncoder();
    const hash = async bytes => Array.from(new Uint8Array(await crypto.subtle.digest("SHA-256",bytes)),
        b => b.toString(16).padStart(2,"0")).join("");
    const hashes = [];
    let managedBytes = 0, ms = 0, archive;
    function timed(operation) {
        const start = performance.now();
        const value = operation();
        ms += performance.now()-start;
        managedBytes = Math.max(managedBytes,engine.managedBytes());
        return value;
    }
    function convert(file) {
        const error = timed(() => io.readArchive(engine,file));
        if (error) throw Error(file.name+": "+error);
    }
    function pdf() {
        const objects = ["<< /Type /Catalog /Pages 2 0 R >>",""];
        const kids = [];
        for (let i=0;i<32;i++) {
            const id = objects.length+1;
            kids.push(id+" 0 R");
            const ops = "0.2 0.4 0.8 rg "+(i*10)+" 40 170 320 re f BT /F1 30 Tf 90 600 Td (Page "+(i+1)+") Tj ET";
            objects.push("<< /Type /Page /Parent 2 0 R /Contents "+(id+1)+" 0 R >>",
                "<< /Length "+ops.length+" >>\nstream\n"+ops+"\nendstream");
        }
        objects[1] = "<< /Type /Pages /MediaBox [0 0 612 792] /Count 32 /Kids ["+kids.join(" ")+
            "] /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>";
        let data = "%PDF-1.4\n", xref = "xref\n0 "+(objects.length+1)+"\n0000000000 65535 f \n";
        for (const [i,obj] of objects.entries()) {
            xref += String(data.length).padStart(10,"0")+" 00000 n \n";
            data += (i+1)+" 0 obj\n"+obj+"\nendobj\n";
        }
        return new File([data,xref,"trailer\n<< /Size "+(objects.length+1)+" /Root 1 0 R >>\nstartxref\n"+data.length+"\n%%EOF\n"],"pages.pdf");
    }
    try {
        if (name === "text") {
            const line = "alpha bravo delta niño ".repeat(42);
            const text = Array.from({length:6144},(_,i)=>i+" "+line).join("\n\n");
            convert(new File([text],"large.txt"));
            const markdown = timed(()=>engine.markdown());
            if (markdown !== text) throw Error("Markdown changed");
            const count = timed(()=>engine.split(64,8,"words"));
            if (count < 1) throw Error("Missing chunks");
            const chunks = Array.from({length:count},(_,i)=>engine.chunkText(i));
            hashes.push(await hash(encoder.encode(markdown)),await hash(encoder.encode(JSON.stringify(chunks))));
        } else if (name === "pages") {
            convert(pdf());
            if (engine.pageCount() !== 32) throw Error("Missing pages");
            const order = Array.from({length:32},(_,i)=>i+1).concat([31,30,31,32,1,2,1]);
            for (const n of order) {
                const pixels = timed(()=>io.previewPage(engine,n,1500));
                if (pixels.length !== 1160*1500*4) throw Error("Wrong raster size");
                const digest = await hash(pixels);
                if (hashes[n-1] && hashes[n-1] !== digest) throw Error("Stale cached page "+n);
                hashes[n-1] = digest;
            }
            if (new Set(hashes).size !== 32) throw Error("Duplicate pages");
        } else {
            let state = 123456;
            const files = [];
            for (let n=1;n<=20;n++) {
                const bytes = new Uint8Array(512*1024);
                for (let i=0;i<bytes.length;i++) {
                    state = (Math.imul(state,1664525)+1013904223) >>> 0;
                    bytes[i] = i%128 === 126 || i%128 === 127 ? 10 : 65+(state>>>16)%26;
                }
                files.push(new File([bytes],"item"+n+".txt"));
                hashes.push(await hash(bytes.subarray(0,bytes.length-2)));
            }
            timed(()=>io.beginBatch ? io.beginBatch(engine) : engine.beginBatch());
            for (let i=0;i<files.length;i++) {
                convert(files[i]);
                timed(()=>engine.addBatch(i+1));
            }
            archive = timed(()=>io.endBatch ? io.endBatch(engine) : new Blob([engine.endBatch()]));
        }
        postMessage({name,managedBytes,ms,archive,hash:await hash(encoder.encode(hashes.join(""))),entries:name==="batch" ? hashes : undefined});
    } finally { await engine.close(); }
}

const server = createServer(async (req,res)=>{
    const send = (type,data)=>{ res.setHeader("Content-Type",type); res.end(data); };
    if (req.url === "/") return send("text/html","<title>Docling scale</title>");
    if (req.url === "/measure.mjs") return send("text/javascript",
        "onmessage=({data})=>("+measure.toString()+")(data).catch(e=>postMessage({error:String(e)}))");
    if (/^\/(browser\/[\w.-]+\.(mjs|wasm|json)|lab-io\.mjs)$/.test(req.url)) {
        const data = await readFile(new URL(req.url.slice(1),publish)).catch(()=>null);
        if (data) return send(req.url.endsWith(".mjs") ? "text/javascript" :
            req.url.endsWith(".wasm") ? "application/wasm" : "application/json",data);
    }
    res.writeHead(404).end();
});
const previous = baseline && JSON.parse(await readFile(baseline,"utf8"));
if (baseline && report === baseline) throw Error("The report must not overwrite the baseline");
await new Promise((resolve,reject)=>server.once("error",reject).listen(0,"127.0.0.1",resolve));
const results = [];
try {
    for (const type of [chromium,webkit]) {
        const browser = await type.launch();
        try {
            const page = await browser.newPage();
            await page.goto("http://127.0.0.1:"+server.address().port+"/");
            for (const name of ["text","pages","batch"]) {
                const result = await page.evaluate(async name=>{
                    const job = new Worker("/measure.mjs",{type:"module"});
                    let timer;
                    try {
                        return await new Promise((resolve,reject)=>{
                            timer = setTimeout(()=>reject(Error("Timed out: "+name)),120000);
                            job.onerror = e=>reject(Error(e.message));
                            job.onmessage = ({data})=>{
                                if (data.error) return reject(Error(data.error));
                                if (data.archive) {
                                    const link = document.createElement("a");
                                    link.href = URL.createObjectURL(data.archive);
                                    link.download = "batch.zip";
                                    window.batchLink = link;
                                    delete data.archive;
                                }
                                resolve(data);
                            };
                            job.postMessage(name);
                        });
                    } finally { clearTimeout(timer); job.terminate(); }
                },name);
                if (name === "batch") {
                    const download = page.waitForEvent("download");
                    await page.evaluate(()=>window.batchLink.click());
                    execFileSync("python3",["-c",`
import hashlib,json,sys,zipfile
with zipfile.ZipFile(sys.argv[1]) as z:
    expected=json.loads(sys.argv[2])
    if len(z.infolist())!=len(expected): raise ValueError("Wrong entry count")
    for n,(entry,digest) in enumerate(zip(z.infolist(),expected),1):
        if entry.filename!=f"{n:04}-item{n}.md" or hashlib.sha256(z.read(entry)).hexdigest()!=digest:
            raise ValueError(f"Bad entry {n}")
`,await (await download).path(),JSON.stringify(result.entries)]);
                    delete result.entries;
                }
                const row = {browser:type.name(),version:browser.version(),...result};
                console.log(row.browser,name,row.managedBytes,Math.round(row.ms)+" ms",row.hash);
                results.push(row);
            }
        } finally { await browser.close(); }
    }
    await writeFile(report,JSON.stringify({results},null,2)+"\n");
    const failures = [];
    for (const row of results) {
        const label = row.browser+" "+row.name;
        if (!(row.managedBytes > 0) || !Number.isFinite(row.managedBytes))
            failures.push(label+": missing heap samples");
        if (!previous) continue;
        const old = previous.results.find(r=>r.name===row.name && r.browser===row.browser);
        if (!old || old.hash !== row.hash) failures.push(label+": missing baseline or changed output");
        if (!(old?.managedBytes > 0) || row.managedBytes > old.managedBytes*1.1)
            failures.push(label+": managed bytes "+row.managedBytes+" vs "+old?.managedBytes+" (+10% allowed)");
    }
    if (failures.length) throw Error(failures.join("\n"));
} finally { server.close(); }
