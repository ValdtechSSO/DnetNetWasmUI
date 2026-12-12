// Pass a directory containing clones of both Adobe repositories. Only the pinned
// commits below are read. Conversion uses the generated tables without network I/O.
import { execFileSync } from "node:child_process";
import { deflateSync } from "node:zlib";
import { join } from "node:path";
import { writeFileSync } from "node:fs";

const root = process.argv[2];
if (!root) throw new Error("Specify the parent directory of cmap-resources and mapping-resources-pdf.");
const revisions = {
    "cmap-resources": "f5cf3bca7fdfeaceb77aa82847e974f2306c20b4",
    "mapping-resources-pdf": "2dd5e53fb74a01718b9dfd448a0d1cce6fff2aa5"
};
function git(repo,...args) {
    return execFileSync("git",["-C",join(root,repo),...args],{ encoding:"utf8" });
}
function read(repo,path) {
    return git(repo,"show",revisions[repo]+":"+path);
}
function records(text,kind) {
    const result = [];
    for (const m of text.matchAll(new RegExp("(\\d+) begin"+kind+"\\s+([\\s\\S]*?)end"+kind,"g"))) {
        const lines = m[2].trim().split(/\r?\n/);
        if (lines.length !== Number(m[1])) throw new Error("Unexpected "+kind+" record count");
        for (const line of lines) result.push(line.trim().replace(/[<>]/g," ").trim().split(/\s+/));
    }
    return result;
}
const hex = n => parseInt(n,16);
function unsigned(bytes,n) {
    if (!Number.isSafeInteger(n) || n < 0) throw new Error("Bad integer "+n);
    while (n >= 128) {
        bytes.push((n&127)|128);
        n = Math.floor(n/128);
    }
    bytes.push(n);
}
function signed(bytes,n) { unsigned(bytes,n < 0 ? -2*n-1 : 2*n); }
const strings = new Map();
function pack(bytes) {
    const encoded = deflateSync(Buffer.from(bytes),{level:9}).toString("base64");
    if (!strings.has(encoded)) strings.set(encoded,strings.size);
    return strings.get(encoded);
}
function reverse(text) {
    const values = new Map();
    for (const [cid,unicode] of records(text,"bfchar")) values.set(hex(cid),unicode);
    for (const [start,end,unicode] of records(text,"bfrange")) {
        for (let i=hex(start);i<=hex(end);i++)
            values.set(i,(BigInt("0x"+unicode)+BigInt(i-hex(start))).toString(16).padStart(unicode.length,"0"));
    }
    const bytes = [];
    unsigned(bytes,values.size);
    let last = 0, unit = 0;
    for (const [cid,str] of [...values].sort((a,b)=>a[0]-b[0])) {
        if (str.length%4 !== 0 || !str.length) throw new Error("Bad Unicode mapping");
        unsigned(bytes,(cid-last)*32+str.length/4-1);
        last = cid+1;
        for (const s of str.match(/..../g)) {
            signed(bytes,hex(s)-unit);
            unit = hex(s);
        }
    }
    return pack(bytes);
}

const names = [], collections = [];
const tables = new Map();
for (const folder of ["Adobe-Japan1-7","Adobe-GB1-6","Adobe-CNS1-7","Adobe-Korea1-2","Adobe-KR-9"]) {
    const collection = folder.split("-")[1];
    const repo = "cmap-resources";
    const source = read("mapping-resources-pdf","pdf2unicode/Adobe-"+collection+"-UCS2");
    collections.push('        "' +collection+ '" => '+reverse(source)+',');
    const files = git(repo,"ls-tree","--name-only",revisions[repo]+":"+folder+"/CMap").trim().split("\n");
    for (const name of files) {
        const text = read(repo,folder+"/CMap/"+name);
        const parent = text.match(/^\/(\S+)\s+usecmap/m)?.[1];
        const mode = Number(text.match(/\/WMode\s+([01])/)[1]);
        const spaces = records(text,"codespacerange").map(([lo,hi])=>
            "new("+(lo.length/2)+",0x"+lo+",0x"+hi+")").join(",");
        const codec = name.match(/-(UTF8|UTF16|UTF32|UCS2)-/)?.[1];
        const ranges = [];
        function key(code,length) {
            if (!codec) return length*2**32+code;
            if (codec==="UTF8") {
                const b = Buffer.from(code.toString(16).padStart(2*length,"0"),"hex");
                const s = b.toString("utf8");
                if (!Buffer.from(s).equals(b)) throw new Error("Invalid UTF-8 data");
                return s.codePointAt(0);
            }
            if (codec==="UTF16" && length===4)
                return 65536+((code>>>16)-0xd800)*1024+(code&65535)-0xdc00;
            return code;
        }
        for (const kind of ["cidchar","cidrange"]) {
            for (const fields of records(text,kind)) {
                const a = fields[0], b = fields.length===2 ? a : fields[1];
                const from = key(hex(a),a.length/2), to = key(hex(b),b.length/2);
                if (to-from !== hex(b)-hex(a)) throw new Error("Nonlinear range "+name);
                ranges.push([from,to,Number(fields.at(-1))]);
            }
        }
        ranges.sort((a,b)=>a[0]-b[0]);
        tables.set(name,{collection,parent,mode,spaces,codec,ranges});
    }
}
for (const [name,t] of tables) {
    let {collection,parent,mode,spaces,codec,ranges} = t;
    // UTF-8, UTF-16 and UTF-32 variants use the same scalar keys. Store
    // deviations from a related horizontal table instead of duplicating it.
    if (!parent && codec) {
        const base = ["UniJIS","UniGB","UniCNS","UniKS","UniAKR"][["Japan1","GB1","CNS1","Korea1","KR"].indexOf(collection)]+"-UTF16-H";
        if (name!==base) {
            const inherited = new Map();
            for (const [lo,hi,cid] of tables.get(base).ranges)
                for (let i=lo;i<=hi;i++) inherited.set(i,cid+i-lo);
            const diff = [];
            for (const [lo,hi,cid] of ranges) {
                for (let i=lo;i<=hi;i++) {
                    if (inherited.get(i)!==cid+i-lo) diff.push([i,i,cid+i-lo]);
                    inherited.delete(i);
                }
            }
            for (const i of inherited.keys()) diff.push([i,i,0]);
            if (diff.length < ranges.length) {
                ranges = diff.sort((a,b)=>a[0]-b[0]);
                parent = base;
            }
        }
    }
    if (parent && !tables.has(parent)) throw new Error("Missing "+parent);
    const bytes = [];
    unsigned(bytes,ranges.length);
    let prev=0, value=0;
    for (const [lo,hi,cid] of ranges) {
        unsigned(bytes,(lo-prev)*2+(lo===hi ? 0 : 1));
        if (lo!==hi) unsigned(bytes,hi-lo);
        signed(bytes,cid-value);
        prev=hi+1;
        value=cid+hi-lo+1;
    }
    names.push('        "/'+name+'" => new("'+collection+'",'+(parent?'"/'+parent+'"':'null')+','+
        (mode===1)+',Codec.'+(codec??"Legacy")+', ['+spaces+'],'+pack(bytes)+'),');
}
const result = [
    "// <auto-generated>Adobe CMap data. See Adobe-CMaps-LICENSE.txt and tools/build-docling-cmaps.mjs.</auto-generated>",
    "#nullable enable","namespace Dnet.Docling;","",
    "internal sealed partial class PdfCMap","{",
    "    private static Table? Predefined(string name) => name switch","    {",...names,
    "        _ => null","    };","",
    "    private static int? Reverse(string collection) => collection switch","    {",...collections,
    "        _ => null","    };","",
    "    private static ReadOnlySpan<byte> Data(int index) => index switch","    {",
    ...Array.from(strings,([s,index])=>{
        const bytes=Buffer.from(s,"base64"), rows=[];
        for (let i=0;i<bytes.length;i+=40) rows.push("            "+bytes.subarray(i,i+40).join(","));
        return "        "+index+" => [\n"+rows.join(",\n")+"],";
    }),
    "        _ => throw new InvalidDataException()","    };",
    "}",""
];
writeFileSync("src/Dnet.Docling/PdfCMaps.g.cs",result.join("\n"));
const license = read("cmap-resources","LICENSE.md");
const notices = [
    "Adobe CMap resources and PDF mapping resources",
    ...Object.entries(revisions).map(([name,sha])=>"https://github.com/adobe-type-tools/"+name+"/tree/"+sha),
    "",
    "Copyright 1990-2019 Adobe. All rights reserved.",
    "Copyright 1990-2020 Adobe. All rights reserved.",
    "Copyright 1990-2022 Adobe. All rights reserved.",
    license.trim(),""
];
writeFileSync("src/Dnet.Docling/Adobe-CMaps-LICENSE.txt",notices.join("\n"));
console.log(names.length+" encodings, "+collections.length+" CID collections, "+strings.size+" unique tables");
