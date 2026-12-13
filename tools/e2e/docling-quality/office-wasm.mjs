// Use the browser test project's Playwright and the published Lab worker API.
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";
import { readFile, readdir, stat, writeFile } from "node:fs/promises";
import { createHash } from "node:crypto";
import { createServer } from "node:http";
import { join } from "node:path";

const [inputs, report, ...flags] = process.argv.slice(2);
const preview = flags.includes("--preview");
const includePdf = flags.includes("--pdf");
if (flags.some(flag => !["--preview","--pdf"].includes(flag))) throw Error("Unknown option");
if (!inputs || !report) throw Error("Usage: node office-wasm.mjs INPUTS REPORT.json [--preview] [--pdf]");
const files = (await readdir(inputs, {withFileTypes:true}))
    .filter(f => f.isFile() && !f.name.startsWith("~$") && (/\.(docx|pptx|xlsx)$/i.test(f.name) || includePdf && /\.pdf$/i.test(f.name)))
    .map(f => f.name).sort();
for (const ext of ["docx","pptx","xlsx"])
    if (!files.some(f => f.toLowerCase().endsWith("."+ext))) throw Error("Missing "+ext+" input");
const publish = new URL("../../../samples/Dnet.NetWasm.DoclingLab/bin/Release/net10.0-netwasm/publish/", import.meta.url);
const iterations = 20;
const worker = `
import * as io from "./lab-io.mjs";
const {open,canSeek,readArchive} = io;
const previewPage = io.previewPage ?? ((engine,number,limit) => engine.previewPage(number,limit));
const preview = ${preview};
self.onmessage = async ({data:{file,iterations}}) => {
    try {
        const engine = await open();
        const convert = [], render = [], cached = [];
        let conversionBytes = 0, outputBytes = 0, sample, expected;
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
                conversionBytes = Math.max(conversionBytes,engine.managedBytes());
                const before = performance.now();
                const output = preview ? previewPage(engine,1,1800) : engine.renderPage(1,1);
                const after = performance.now();
                outputBytes = output.length;
                managedBytes = Math.max(managedBytes,engine.managedBytes());
                if (preview) {
                    const [width,height] = engine.previewInfo();
                    if (!width || !height || outputBytes !== width*height*4) throw Error("Invalid preview");
                    const first = output[0];
                    output[0] ^= 255;
                    const startHit = performance.now();
                    const hit = previewPage(engine,1,1800);
                    const endHit = performance.now();
                    if (hit[0] !== first || hit.length !== outputBytes) throw Error("Preview cache mutated");
                    managedBytes = Math.max(managedBytes,engine.managedBytes());
                    if (i >= 0) cached.push(endHit-startHit);
                    if (i === iterations-1) expected = hit;
                } else {
                    if (outputBytes < 24 || output[0] !== 137 || output[1] !== 80 || output[2] !== 78 || output[3] !== 71)
                        throw Error("Invalid page PNG");
                    if (i === iterations-1) sample = output;
                }
                if (i >= 0) { convert.push(end-start); render.push(after-before); }
            }
            // Check the final preview against the exported PNG after measuring.
            if (preview) sample = engine.renderPage(1,1);
        } finally { await engine.close(); }
        function times(samples) {
            samples.sort((a,b) => a-b);
            return {p50:samples[Math.ceil(samples.length*.5)-1],p95:samples[Math.ceil(samples.length*.95)-1]};
        }
        postMessage({pages,seek,convertMs:times(convert),firstPageMs:times(render),
            cachedMs:preview ? times(cached) : undefined,conversionBytes,managedBytes:Math.max(managedBytes,conversionBytes),
            outputBytes,sample,expected},preview ? [sample.buffer,expected.buffer] : [sample.buffer]);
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
                const source = await readFile(path);
                const sourceSha256 = createHash("sha256").update(source).digest("hex");
                const data = source.toString("base64");
                const metrics = await page.evaluate(async ({name,data,iterations,preview}) => {
                    const file = new File([Uint8Array.from(atob(data),c => c.charCodeAt(0))],name);
                    const job = new Worker("/measure.mjs",{type:"module"});
                    let timer;
                    try {
                        const result = await new Promise((resolve,reject) => {
                            timer = setTimeout(() => reject(Error("Timed out: "+name)),120000);
                            job.onerror = e => reject(Error(e.message));
                            job.onmessage = ({data}) => data.error ? reject(Error(name+": "+data.error)) : resolve(data);
                            job.postMessage({file,iterations});
                        });
                        // Exclude transfer, decoding and the pixel fingerprint from the timed loop.
                        const image = new Image();
                        image.src = URL.createObjectURL(new Blob([result.sample],{type:"image/png"}));
                        delete result.sample;
                        const hash = async pixels => {
                            const digest = await crypto.subtle.digest("SHA-256",pixels);
                            return Array.from(new Uint8Array(digest),n => n.toString(16).padStart(2,"0")).join("");
                        };
                        try {
                            await image.decode();
                            const canvas = document.createElement("canvas");
                            canvas.width = image.naturalWidth;
                            canvas.height = image.naturalHeight;
                            const ctx = canvas.getContext("2d");
                            ctx.drawImage(image,0,0);
                            result.rgbaSha256 = await hash(ctx.getImageData(0,0,canvas.width,canvas.height).data);
                        } finally { URL.revokeObjectURL(image.src); }
                        if (preview && result.rgbaSha256 !== await hash(result.expected))
                            throw Error(name+": preview and PNG pixels differ");
                        delete result.expected;
                        return result;
                    } finally { clearTimeout(timer); job.terminate(); }
                },{name,data,iterations,preview});
                results.push({browser:type.name(),version:browser.version(),name,sourceSha256,...metrics});
                console.log(type.name(),name,metrics);
            }
        } finally { await browser.close(); }
    }
    await writeFile(report,JSON.stringify({iterations,mode:preview ? "preview" : "png",results},null,2)+"\n");
} finally { server.close(); }
