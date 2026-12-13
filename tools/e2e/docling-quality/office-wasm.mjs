// Use the browser test project's Playwright and the published Lab worker API.
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { readFile, readdir, stat, writeFile } from "node:fs/promises";
import { createServer } from "node:http";
import { join } from "node:path";

const [inputs, report] = process.argv.slice(2);
if (!inputs || !report) throw Error("Usage: node office-wasm.mjs INPUTS REPORT.json");
const files = (await readdir(inputs, {withFileTypes:true}))
    .filter(f => f.isFile() && !f.name.startsWith("~$") && /\.(docx|pptx|xlsx)$/i.test(f.name))
    .map(f => f.name).sort();
for (const ext of ["docx","pptx","xlsx"])
    if (!files.some(f => f.toLowerCase().endsWith("."+ext))) throw Error("Missing "+ext+" input");
const publish = new URL("../../../samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish/", import.meta.url);
const iterations = 20;
const worker = `
import {open,canSeek,readArchive} from "./lab-io.mjs";
self.onmessage = async ({data:{file,iterations}}) => {
    try {
        const engine = await open();
        const convert = [], render = [];
        let managedBytes = 0, pages = 0;
        const seek = canSeek(file);
        const bytes = seek ? null : new Uint8Array(await file.arrayBuffer());
        try {
            for (let i = -1; i < iterations; i++) {
                const start = performance.now();
                const error = seek ? readArchive(engine,file) : engine.convert(bytes,file.name);
                if (error) throw Error(error);
                engine.markdown();
                const end = performance.now();
                pages = engine.pageCount();
                if (!pages) throw Error("Missing Office preview");
                managedBytes = Math.max(managedBytes,engine.managedBytes());
                const before = performance.now();
                const png = engine.renderPage(1,1);
                const after = performance.now();
                if (png.length < 24 || png[0] !== 137 || png[1] !== 80 || png[2] !== 78 || png[3] !== 71)
                    throw Error("Invalid page PNG");
                managedBytes = Math.max(managedBytes,engine.managedBytes());
                if (i >= 0) { convert.push(end-start); render.push(after-before); }
            }
        } finally { await engine.close(); }
        function times(samples) {
            samples.sort((a,b) => a-b);
            return {p50:samples[Math.ceil(samples.length*.5)-1],p95:samples[Math.ceil(samples.length*.95)-1]};
        }
        postMessage({pages,seek,convertMs:times(convert),firstPageMs:times(render),managedBytes});
    } catch (e) { postMessage({error:String(e)}); }
};`;

// Serve only program files on loopback. Send the document directly to Playwright.
const server = createServer(async (req,res) => {
    const path = req.url;
    const send = (type,data) => { res.setHeader("Content-Type",type); res.end(data); };
    if (path === "/") return send("text/html","<title>Docling Office timings</title>");
    if (path === "/measure.mjs") return send("text/javascript",worker);
    if (/^\/(browser\/[\w.-]+\.(mjs|wasm|json)|lab-io\.mjs)$/.test(path)) {
        const data = await readFile(new URL(path.slice(1),publish)).catch(() => null);
        if (data) return send(path.endsWith(".mjs") ? "text/javascript" :
            path.endsWith(".wasm") ? "application/wasm" : "application/json",data);
    }
    res.writeHead(404).end();
});
await new Promise((resolve,reject) => server.once("error",reject).listen(0,"127.0.0.1",resolve));
const results = [];
try {
    for (const type of [chromium,webkit]) {
        const browser = await type.launch();
        try {
            const page = await browser.newPage();
            await page.goto("http://127.0.0.1:"+server.address().port+"/");
            for (const name of files) {
                const path = join(inputs,name);
                if ((await stat(path)).size > 64*1024*1024) throw Error("Input exceeds 64 MiB: "+name);
                const data = (await readFile(path)).toString("base64");
                const metrics = await page.evaluate(async ({name,data,iterations}) => {
                    const file = new File([Uint8Array.from(atob(data),c => c.charCodeAt(0))],name);
                    const job = new Worker("/measure.mjs",{type:"module"});
                    let timer;
                    try {
                        return await new Promise((resolve,reject) => {
                            timer = setTimeout(() => reject(Error("Timed out: "+name)),120000);
                            job.onerror = e => reject(Error(e.message));
                            job.onmessage = ({data}) => data.error ? reject(Error(name+": "+data.error)) : resolve(data);
                            job.postMessage({file,iterations});
                        });
                    } finally { clearTimeout(timer); job.terminate(); }
                },{name,data,iterations});
                results.push({browser:type.name(),version:browser.version(),name,...metrics});
                console.log(type.name(),name,metrics);
            }
        } finally { await browser.close(); }
    }
    await writeFile(report,JSON.stringify({iterations,results},null,2)+"\n");
} finally { server.close(); }
