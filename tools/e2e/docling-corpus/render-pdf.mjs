// Compare the C# PNG export to a local PDF.js build. No reference renderer
// is installed into the Lab. The report never includes input names or text.
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, readdirSync, lstatSync } from "node:fs";
import { join } from "node:path";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const [reference, ...inputs] = process.argv.slice(2);
if (!reference) throw Error("Pass the local PDF.js build directory and optional PDF files.");
const files = [];
function collect(path, depth = 0) {
    const stat = lstatSync(path);
    if (stat.isSymbolicLink()) return;
    if (stat.isDirectory()) {
        if (depth >= 32) throw Error("Input directory nesting limit.");
        for (const name of readdirSync(path).sort()) collect(join(path,name),depth+1);
    } else if (stat.isFile() && /\.pdf$/i.test(path)) files.push(path);
}
for (const path of inputs) collect(path);
if (inputs.length && !files.length) throw Error("No PDF files found.");
const maxPages = Number(process.env.PDF_PAGES ?? 0);
const tolerance = Number(process.env.PDF_MAX_ERROR ?? 255);
if (!Number.isSafeInteger(maxPages) || maxPages < 0 || !(tolerance >= 0 && tolerance <= 255))
    throw Error("Invalid PDF_PAGES or PDF_MAX_ERROR.");
const origin = "http://127.0.0.1:8769";
const localLab = process.env.PDF_LAB_DIR;
const resources = {};
const assets = new Map();
for (const [option,dir] of Object.entries({standardFontDataUrl:"standard_fonts",cMapUrl:"cmaps",wasmUrl:"wasm",iccUrl:"iccs"})) {
    const folder = join(reference,"..",dir);
    if (!existsSync(folder)) continue;
    resources[option] = origin+"/ref/"+dir+"/";
    for (const entry of readdirSync(folder,{withFileTypes:true}))
        if (entry.isFile()) assets.set("/ref/"+dir+"/"+entry.name,join(folder,entry.name));
}
const modules = new Map(["pdf.min.mjs", "pdf.worker.min.mjs", "pdf.renderer.min.mjs"]
    .map(name => ["/ref/" + name, join(reference, name)]));

function strokes() {
    const ops = `14 w
0 J 30 365 m 110 365 l S
1 J 30 330 m 110 330 l S
2 J 30 295 m 110 295 l S
0 J 0 j 145 315 m 170 370 l 195 315 l S
1 j 210 315 m 235 370 l 260 315 l S
2 j 145 225 m 170 280 l 195 225 l S
0 j 1 M 210 225 m 235 280 l 260 225 l S
10 M 30 205 70 50 re S
q 1 0 0 .4 0 0 cm 30 415 m 110 415 l S Q
q 0 0 1 RG 1 J [0 23] 0 d 30 130 m 120 130 l S Q
q /Transparent gs 160 110 m 210 175 l 260 110 l S Q
q 1 0 0 RG 2 J [20 24] 8 d 30 75 m 200 75 l S Q
q 1 .3 .2 1 0 0 cm 30 20 m 170 20 l S Q`;
    return fixture(ops,"/ExtGState << /Transparent << /CA .5 >> >>");
}

// ASCII-only sources keep byte offsets independent of the host locale.
function fixture(ops,resources,extra = []) {
    const objects = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Contents 4 0 R /Resources << " + resources + " >> >>",
        "<< /Length " + ops.length + " >>\nstream\n" + ops + "\nendstream", ...extra
    ];
    let body = "%PDF-1.6\n", xref = "xref\n0 " + (objects.length+1) + "\n0000000000 65535 f \n";
    objects.forEach((value,i) => {
        xref += String(body.length).padStart(10,"0") + " 00000 n \n";
        body += (i+1) + " 0 obj\n" + value + "\nendobj\n";
    });
    return Buffer.from(body + xref + "trailer\n<< /Size " + (objects.length+1) + " /Root 1 0 R >>\nstartxref\n" + body.length + "\n%%EOF\n");
}

function fontSheet(faces, sample) {
    const fonts = faces.map((name,i) => "/F"+i+" << /Type /Font /Subtype /Type1 /BaseFont /"+name+" >>");
    const rows = [];
    for (let i=0; i<faces.length; i++) {
        const y = 380-i*Math.floor(360/faces.length);
        for (const [size,offset] of [[10,0],[16,23],[21,52]])
            rows.push("BT /F"+i+" "+size+" Tf 12 "+(y-offset)+" Td ("+sample+") Tj ET");
    }
    return fixture(rows.join("\n"),"/Font << "+fonts.join(" ")+" >>");
}

const fixtures = [["strokes",strokes()]];
if (process.env.PDF_EXTENDED === "1") {
    const tile = "/Fade gs 1 0 0 rg 0 0 18 24 re f 0 0 1 rg 12 0 12 24 re f";
    const samples = "ff000000ff000000ff>";
    fixtures.push(
        ["sampled-rgb",fixture("q 20 100 255 150 re W n /Soft gs /Ramp sh Q",
            "/ExtGState << /Soft << /ca .5 >> >> /Shading << /Ramp << /ShadingType 2 /ColorSpace /DeviceRGB "+
            "/Coords [20 0 275 0] /Function 5 0 R /Extend [true true] >> >>",
            ["<< /FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1] /Size [3] /BitsPerSample 8 "+
             "/Filter /ASCIIHexDecode /Length "+samples.length+" >>\nstream\n"+samples+"\nendstream"])],
        ["multiply",fixture("0.8 0.4 0.2 rg 20 20 200 200 re f /Mix gs 0.2 0.8 0.5 rg 80 80 200 200 re f",
            "/ExtGState << /Mix << /BM /Multiply /ca .65 >> >>")],
        ["serif",fontSheet(["Times-Roman","Times-Italic","Times-Bold","Times-BoldItalic"],"Wavy edge 123.45 fi")],
        ["sans",fontSheet(["Helvetica","Helvetica-Oblique","Helvetica-Bold","Helvetica-BoldOblique"],"Wavy edge 123.45 fi")],
        ["fixed",fontSheet(["Courier","Courier-Oblique","Courier-Bold","Courier-BoldOblique"],"Wavy edge 123.45 fi")],
        ["symbols",fontSheet(["Symbol","ZapfDingbats"],"ABCDEFGH abcdefgh")],
        ["alpha-tile",fixture("0.8 g 0 0 300 400 re f /Pattern cs /Tile scn 0 0 300 400 re f",
            "/Pattern << /Tile 5 0 R >>",["<< /Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 "+
            "/XStep 30 /YStep 30 /BBox [0 0 24 24] /Resources << /ExtGState << /Fade << /ca .5 >> >> >> "+
            "/Length "+tile.length+" >>\nstream\n"+tile+"\nendstream"])]
    );
}

async function compare(browser, buffer) {
    const page = await browser.newPage({serviceWorkers:"block"});
    try {
        page.setDefaultTimeout(30000);
        let referenceFailure = false, poppler;
        page.on("console",message => {
            if (/Unable to decode image|Jbig2Error|Dependent image isn't ready/i.test(message.text()))
                referenceFailure = true;
        });
        await page.route("**/*", route => {
            const url = new URL(route.request().url());
            if (url.origin !== origin) return route.abort();
            if (url.pathname === "/") return route.fulfill({contentType:"text/html",body:"<!doctype html><title>Local comparison</title>"});
            if (assets.has(url.pathname))
                return route.fulfill({path:assets.get(url.pathname)});
            if (modules.has(url.pathname))
                return route.fulfill({path:modules.get(url.pathname),contentType:"text/javascript"});
            if (url.pathname === "/ref/poppler.png" && poppler)
                return route.fulfill({body:poppler,contentType:"image/png"});
            if (url.pathname === "/ref/input.pdf")
                return route.fulfill({body:buffer,contentType:"application/pdf"});
            if (url.protocol === "blob:") return route.continue();
            if (localLab) {
                if (!/^\/(?:browser\/[\w.-]+\.(?:mjs|wasm|json|type-symbols)|docling-cmaps\.(?:mjs|bin))$/.test(url.pathname))
                    return route.abort();
                const path = join(localLab,url.pathname);
                if (!existsSync(path)) return route.abort();
                return route.fulfill({path,contentType: path.endsWith(".mjs") ? "text/javascript" :
                    path.endsWith(".wasm") ? "application/wasm" : path.endsWith(".json") ? "application/json" : "application/octet-stream"});
            }
            return route.continue();
        });
        await page.goto(origin);
        await page.evaluate(async resources => {
            const {open} = await import("/browser/Dnet.NetWasm.DoclingLab.mjs");
            const engine = await open();
            const data = await (await fetch("/ref/input.pdf")).arrayBuffer();
            const bytes = new Uint8Array(data);
            let error = engine.convert(bytes,"input.pdf");
            if (error === "mapsRequired") {
                const {default:integrity} = await import("/docling-cmaps.mjs");
                const response = await fetch("/docling-cmaps.bin",{integrity});
                engine.loadMaps(new Uint8Array(await response.arrayBuffer()));
                error = engine.convert(bytes,"input.pdf");
            }
            if (error) throw Error("Conversion failed.");
            const pdfjs = await import("/ref/pdf.min.mjs");
            pdfjs.GlobalWorkerOptions.workerSrc = "/ref/pdf.worker.min.mjs";
            const pdf = await pdfjs.getDocument({data,disableFontFace:true,...resources}).promise;
            if (pdf.numPages !== engine.pageCount()) throw Error("Different page counts.");
            window.comparePage = async (number, factor = 0) => {
                const image = new Image();
                const url = URL.createObjectURL(new Blob([engine.renderPage(number,1)],{type:"image/png"}));
                try {
                    image.src = url;
                    await image.decode();
                } finally { URL.revokeObjectURL(url); }
                const source = await pdf.getPage(number);
                const view = source.getViewport({scale:1});
                const scale = Math.min(3,1800/Math.max(view.width,view.height));
                const viewport = source.getViewport({scale});
                const canvas = document.createElement("canvas");
                const width = canvas.width = image.naturalWidth;
                const height = canvas.height = image.naturalHeight;
                if (Math.abs(width-viewport.width)>1 || Math.abs(height-viewport.height)>1)
                    throw Error("Page dimensions differ.");
                const context = canvas.getContext("2d",{willReadFrequently:true});
                if (factor) {
                    const reference = new Image();
                    reference.src = "/ref/poppler.png";
                    await reference.decode();
                    if (Math.abs(reference.naturalWidth-viewport.width*factor)>1 ||
                        Math.abs(reference.naturalHeight-viewport.height*factor)>1)
                        throw Error("Unexpected Poppler dimensions.");
                    context.imageSmoothingEnabled = false;
                    context.drawImage(reference,0,0,width,height);
                } else await source.render({canvasContext:context,viewport}).promise;
                const expected = context.getImageData(0,0,width,height).data;
                context.clearRect(0,0,width,height);
                context.drawImage(image,0,0);
                const actual = context.getImageData(0,0,width,height).data;
                let total = 0, above32 = 0;
                for (let i=0; i<actual.length; i+=4) {
                    let peak = 0;
                    for (let j=i; j<i+3; j++) {
                        const diff = Math.abs(expected[j]-actual[j]);
                        total += diff;
                        peak = Math.max(peak,diff);
                    }
                    if (peak>32) above32++;
                }
                source.cleanup();
                return {pdfjs:pdfjs.version,width,height,scale,meanAbsoluteError:total/(3*width*height),above32};
            };
            window.count = pdf.numPages;
        },resources);
        const count = await page.evaluate(() => window.count);
        const results = [];
        for (let number = 1; number <= Math.min(count,maxPages || count); number++) {
            try {
                referenceFailure = false;
                const first = await page.evaluate(n => window.comparePage(n),number);
                if (!referenceFailure) {
                    results.push({number,...first});
                    continue;
                }
                // PDF.js can complete a render after silently replacing a failed image
                // with blank paper. Keep that measurement separate from valid references.
                const diagnostic = {number,pdfjsImageError:true,unreliableError:first.meanAbsoluteError};
                if (!process.env.PDF_POPPLER) {
                    results.push({...diagnostic,error:"reference-image"});
                    continue;
                }
                // Sample small bilevel fixtures at pixel centers to avoid Poppler's
                // interpolation on modest enlargements. Bound the reference raster.
                const factor = Math.max(first.width,first.height) <= 450 ? 4 : 1;
                poppler = execFileSync(process.env.PDF_POPPLER,["-f",String(number),"-l",String(number),
                    "-singlefile","-cropbox","-r",String(first.scale*72*factor),"-png","-"],
                    {input:buffer,timeout:30000,maxBuffer:32*1024*1024,stdio:["pipe","pipe","pipe"]});
                const second = await page.evaluate(([n,f]) => window.comparePage(n,f),[number,factor]);
                results.push({...diagnostic,reference:"poppler",...second});
            } catch {
                results.push({number,error:referenceFailure ? "reference-image" : "render"});
            } finally {
                poppler = undefined;
            }
        }
        return results;
    } finally {
        await page.close();
    }
}

for (const engine of [chromium,webkit]) {
    let browser = await engine.launch(), batchPages = 0;
    try {
        let pages = 0, alternate = 0, failed = 0, exceeded = 0, pixels = 0, above32 = 0, total = 0;
        const cases = [...fixtures,...files.map((file,i) => [i+1,file])];
        let highest = 0;
        for (const [input,source] of cases) {
            // Recycle browser processes between documents on long runs. In
            // particular, keep the next document isolated after large rasters.
            if (batchPages >= 32) {
                await browser.close();
                browser = await engine.launch();
                batchPages = 0;
            }
            let results;
            try {
                results = await compare(browser,Buffer.isBuffer(source) ? source : readFileSync(source));
            } catch {
                results = [{error:"conversion"}];
            }
            batchPages += results.length;
            for (const result of results) {
                console.log(JSON.stringify({browser:engine.name(),input,...result}));
                if (result.error) { failed++; continue; }
                pages++;
                if (result.reference === "poppler") alternate++;
                pixels += result.width*result.height;
                above32 += result.above32;
                total += result.meanAbsoluteError*result.width*result.height;
                highest = Math.max(highest,result.meanAbsoluteError);
                if (result.meanAbsoluteError > tolerance) exceeded++;
            }
        }
        console.log(JSON.stringify({browser:engine.name(),summary:true,resources:Object.keys(resources),inputs:cases.length,highest,pages,alternate,failed,exceeded,
            meanAbsoluteError:pixels ? total/pixels : null,above32,pixels}));
        if (failed || exceeded || !pages) process.exitCode = 1;
    } finally {
        await browser.close();
    }
}
