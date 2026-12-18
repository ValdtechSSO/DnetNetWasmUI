// Run from the repository root against an extracted SDK. Use the same
// Playwright version as the browser tests. No instrumentation in the SDK.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const [site, report, engine = 'chromium', mode = 'edit', baseline] = process.argv.slice(2);
assert.ok(['edit','view'].includes(mode));
const { default: playwright } = await import(pathToFileURL(resolve(
    'tests/Dnet.NetWasm.BrowserTests/bin/Release/net10.0/.playwright/package/index.js')));
const sha = bytes => createHash('sha256').update(bytes).digest('hex');
const browser = await playwright[engine].launch();
const result = { engine, mode, version: browser.version(), wasm: sha(readFileSync(resolve(site,'browser/DnetPdfWeb.wasm'))), rows: [] };
const fixtures = JSON.parse(readFileSync('docs/pdf/first-page-20261218.json')).warm_first_page;
const signed = new Set(['f1120--2023','f941--2023','fw9--2018']);
let bytes;
const server = createServer((request, response) => {
    const file = request.url.slice(1);
    const send = (type, body) => response.writeHead(200, { 'Content-Type': type }).end(body);
    if (!file) return send('text/html', '<title>Memory check</title>');
    if (file === 'test.pdf') return send('application/pdf', bytes);
    if (file === 'probe.mjs') return send('text/javascript', '('+probe.toString()+')('+JSON.stringify(mode)+')');
    if (/^browser\/[\w.-]+\.(mjs|json|wasm)$/.test(file)) {
        const mime = file.endsWith('wasm') ? 'application/wasm' :
            file.endsWith('json') ? 'application/json' : 'text/javascript';
        return send(mime, readFileSync(resolve(site,file)));
    }
    response.writeHead(404).end();
});
try {
    await new Promise((ok,fail) => server.on('error',fail).listen(0,'127.0.0.1',ok));
    const root = 'http://127.0.0.1:'+server.address().port+'/';
    for (const fixture of fixtures) {
        bytes = readFileSync(resolve('artifacts/pdf/public', fixture.name + '.pdf'));
        if (sha(bytes) !== fixture.hash) throw Error(fixture.name);
        const page = await browser.newPage();
        await page.goto(root);
        const row = await page.evaluate(() => new Promise((ok,fail) => {
            const worker = new Worker('probe.mjs',{type:'module'});
            const timer = setTimeout(()=>fail(Error('Timeout')),90000);
            worker.onerror = event => fail(Error(event.message));
            worker.onmessage = ({ data })=>{ clearTimeout(timer); worker.terminate(); ok(data); };
        }));
        row.name=fixture.name;
        row.input=fixture.hash;
        console.log(row.name, row.trace, row.error ?? '');
        result.rows.push(row);
        await page.close();
    }
    writeFileSync(report, JSON.stringify(result,null,2)+'\n');
} finally { server.close(); await browser.close(); }

function validate(run, expectedMode) {
    assert.equal(run.mode, expectedMode);
    assert.equal(run.engine, engine);
    assert.equal(run.version, result.version);
    assert.equal(run.rows.length, fixtures.length);
    for (const [i, fixture] of fixtures.entries()) {
        const row = run.rows[i];
        assert.equal(row.name, fixture.name);
        assert.equal(row.input, fixture.hash);
        assert.ok(row.trace.every(x => Number.isSafeInteger(x) && x > 0 && x % 65536 === 0));
        if (run.mode === 'edit' && signed.has(row.name)) {
            assert.equal(row.trace.length, 1);
            assert.match(row.error, /managed export load failed/);
            continue;
        }
        assert.equal(row.error, undefined, row.name);
        assert.equal(row.pages, fixture.pages);
        assert.equal(row.trace.length, 9);
        assert.equal(row.hashes.length, 7);
        for (const index of [2,4,6]) assert.equal(row.hashes[index], row.hashes[0]);
        assert.equal(row.hashes[1], row.hashes[5]);
    }
}
validate(result, mode);
if (baseline) {
    const old = JSON.parse(readFileSync(baseline));
    validate(old, 'edit');
    const before = [], after = [];
    for (const [i, row] of old.rows.entries()) {
        if (signed.has(row.name)) continue;
        assert.deepEqual(result.rows[i].hashes, row.hashes, row.name);
        before.push(Math.max(...row.trace));
        after.push(Math.max(...result.rows[i].trace));
    }
    function median(values) {
        values.sort((a,b) => a-b);
        return (values[(values.length-1)>>1]+values[values.length>>1])/2;
    }
    assert.ok(median(after) <= median(before), 'Median capacity increased');
    assert.ok(Math.max(...after) <= Math.max(...before), 'Maximum capacity increased');
}

async function probe(mode) {
    const trace=[], hashes=[];
    try {
        let memory;
        for (const name of ['instantiate','instantiateStreaming']) {
            const instantiate = WebAssembly[name];
            if (instantiate) WebAssembly[name]=async (...args)=>{
                const value=await instantiate(...args);
                const exports=(value.instance??value).exports;
                if (exports.memory) memory=exports.memory;
                return value;
            };
        }
        const {open}=await import('./browser/DnetPdfWeb.mjs');
        const pdf=await open();
        const sample=()=>trace.push(memory.buffer.byteLength);
        sample();
        const data=new Uint8Array(await (await fetch('test.pdf')).arrayBuffer());
        const pages=mode==='view' ? pdf.loadView(data) : pdf.load(data);
        sample();
        for (const [page,scale] of [[0,1],[0,2],[0,1],[pages-1,1],[0,1],[0,2],[0,1]]) {
            const image=pdf.render(page,scale);
            sample();
            if (image[0]!==137 || image[1]!==80) throw Error('Invalid PNG');
            const hash=new Uint8Array(await crypto.subtle.digest('SHA-256',image));
            hashes.push(Array.from(hash,x=>x.toString(16).padStart(2,'0')).join(''));
        }
        if (mode === 'view') {
            const viewer = pdf.connect('Reader','viewer');
            if (pdf.commit(viewer,0,'test','rotate',0,'',0,'') !== -1) throw Error('Read-only commit');
            pdf.disconnect(viewer);
        }
        await pdf.close();
        postMessage({pages,trace,hashes});
    } catch (e) {postMessage({trace,error:String(e)});}
}
