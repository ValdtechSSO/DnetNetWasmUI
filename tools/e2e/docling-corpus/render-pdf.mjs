// Compare the C# PNG export to a local PDF.js build. No reference renderer
// is installed into the Lab. The report never includes input names or text.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { chromium, webkit } from "../../../tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.mjs";

const [reference, ...files] = process.argv.slice(2);
if (!reference) throw Error("Pass the local PDF.js build directory and optional PDF files.");
const origin = "http://127.0.0.1:8769";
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
    const objects = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 400] /Contents 4 0 R /Resources << /ExtGState << /Transparent << /CA .5 >> >> >> >>",
        "<< /Length " + ops.length + " >>\nstream\n" + ops + "\nendstream"
    ];
    let body = "%PDF-1.6\n", xref = "xref\n0 5\n0000000000 65535 f \n";
    objects.forEach((value,i) => {
        xref += String(body.length).padStart(10,"0") + " 00000 n \n";
        body += (i+1) + " 0 obj\n" + value + "\nendobj\n";
    });
    return Buffer.from(body + xref + "trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + body.length + "\n%%EOF\n");
}

async function compare(browser, buffer) {
    const page = await browser.newPage({serviceWorkers:"block"});
    try {
        page.setDefaultTimeout(30000);
        await page.route("**/*", route => {
            const url = new URL(route.request().url());
            if (url.origin !== origin) return route.abort();
            if (modules.has(url.pathname))
                return route.fulfill({path:modules.get(url.pathname),contentType:"text/javascript"});
            if (url.pathname === "/ref/input.pdf")
                return route.fulfill({body:buffer,contentType:"application/pdf"});
            return route.continue();
        });
        await page.goto(origin);
        await page.waitForSelector("#workspace[aria-busy=false]");
        await page.setInputFiles("#file",{name:"input.pdf",mimeType:"application/pdf",buffer});
        await page.waitForSelector("#workspace[aria-busy=false]");
        await page.waitForSelector("#canvas:visible");
        await page.click("#native");
        await page.waitForSelector("#native-page:visible");
        return await page.evaluate(async () => {
            const image = document.querySelector("#native-page");
            await image.decode();
            const pdfjs = await import("/ref/pdf.min.mjs");
            pdfjs.GlobalWorkerOptions.workerSrc = "/ref/pdf.worker.min.mjs";
            const data = await (await fetch("/ref/input.pdf")).arrayBuffer();
            const pdf = await pdfjs.getDocument({data,disableFontFace:true}).promise;
            const source = await pdf.getPage(1);
            const view = source.getViewport({scale:1});
            const scale = Math.min(3,1800/Math.max(view.width,view.height));
            const viewport = source.getViewport({scale});
            const canvas = document.createElement("canvas");
            const width = canvas.width = image.naturalWidth;
            const height = canvas.height = image.naturalHeight;
            if (Math.abs(width-viewport.width)>1 || Math.abs(height-viewport.height)>1)
                throw Error("Page dimensions differ.");
            const context = canvas.getContext("2d",{willReadFrequently:true});
            await source.render({canvasContext:context,viewport}).promise;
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
            return {pdfjs:pdfjs.version,width,height,meanAbsoluteError:total/(3*width*height),above32};
        });
    } finally {
        await page.close();
    }
}

for (const engine of [chromium,webkit]) {
    const browser = await engine.launch();
    try {
        for (let i=0; i<=files.length; i++) {
            const result = await compare(browser,i ? readFileSync(files[i-1]) : strokes());
            console.log(JSON.stringify({browser:engine.name(),input:i || "strokes",...result}));
        }
    } finally {
        await browser.close();
    }
}
