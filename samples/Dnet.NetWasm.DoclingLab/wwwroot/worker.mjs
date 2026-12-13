import { open, canSeek, readArchive, jsonBlob, previewPage, beginBatch, endBatch } from "./lab-io.mjs";

let session, matches, lastQuery, chunkCount = 0;
function block(engine, i) {
    const box = engine.blockBox(i);
    const image = engine.imageIndex(i);
    return { kind: engine.blockKind(i), page: engine.blockPage(i) || null, text: engine.blockText(i),
        box: box.length ? Array.from(box) : undefined, image: image >= 0 ? image : undefined,
        alt: image >= 0 ? engine.imageAlt(i) : undefined };
}
function addCells(engine, row, index) {
    if (row.kind === "table") {
        row.cells = Array.from({length:engine.rowCount(index)}, (_,r) => engine.cells(index,r));
        if (engine.barChart(index)) row.chart = true;
    }
}
function chunk(engine, i) {
    const row = { section: engine.chunkPath(i), page: engine.chunkPage(i) || null, text: engine.chunkText(i) };
    const id = engine.chunkId(i);
    if (id) {
        row.id = id;
        [row.firstBlock,row.lastBlock,row.units] = engine.chunkRange(i);
    }
    return row;
}

// Limit DOM work separately from the library's input and decompression limits.
function preview(engine, count, read, start = 0) {
    const rows = [];
    let remaining = 120000;
    while (rows.length < Math.min(300, count-start) && remaining > 0) {
        const row = read(engine, start+rows.length);
        // Keep a complete block or chunk together when it fits on a fresh page.
        if (rows.length && row.text.length + (row.section?.length ?? 0) > remaining) break;
        if (row.section) {
            const length = row.section.length;
            if (length > remaining) row.section = row.section.slice(0, remaining) + "…";
            remaining -= length;
        }
        const length = row.text.length;
        if (length > remaining) {
            row.text = row.text.slice(0, Math.max(0, remaining)) + "…";
            row.truncated = true;
        }
        remaining -= length;
        if (remaining >= 0) addCells(engine,row,start+rows.length);
        rows.push(row);
    }
    return { rows, start, count, limited: start > 0 || remaining < 0 || count > rows.length };
}

// Serialize directly from the engine so the download never contains preview ellipses.
function allChunks(engine) {
    const parts = ["["];
    let buffer = "", remaining = 64*1024*1024-2; // Reserve both JSON brackets.
    function flush() {
        const part = new Blob([buffer]);
        remaining -= part.size;
        if (remaining < 0) throw new RangeError("Chunk export limit");
        parts.push(part);
        buffer = "";
    }
    for (let i = 0; i < chunkCount; i++) {
        const row = chunk(engine,i);
        if (row.text.length + row.section.length > remaining) throw new RangeError("Chunk export limit");
        buffer += (i ? "," : "") + JSON.stringify(row);
        if (buffer.length >= 65536) flush();
    }
    flush();
    parts.push("]");
    return new Blob(parts,{type:"application/json"});
}

// Browse all blocks without serializing an entire large document to the UI.
function browse(engine, { query, start, request, reveal, backwards }) {
    if (query !== lastQuery) {
        matches = query ? engine.findBlocks(query) : null;
        lastQuery = query;
    }
    const total = matches ? matches.length / 2 : engine.blockCount();
    const rows = [];
    let remaining = 120000;
    // A click in the PDF may land anywhere, without a previous results page.
    const step = backwards ? -1 : 1;
    for (let n = backwards ? start-1 : start; n >= 0 && n < total && rows.length < 300 && remaining > 0; n += step) {
        const index = matches ? matches[2*n] : n;
        const offset = matches ? matches[2*n+1] : 0;
        const row = block(engine,index);
        if (row.text.length > remaining && rows.length) break;
        if (query && row.box) {
            const hit = engine.matchBox(index,offset,query.length);
            if (hit.length) row.hit = Array.from(hit);
        }
        const from = Math.max(0,offset - Math.floor(remaining/2));
        const truncated = row.text.length > remaining;
        if (!truncated) addCells(engine,row,index);
        const begin = truncated ? from : 0;
        row.text = (begin ? "…" : "") + row.text.slice(begin,begin+remaining)
            + (row.text.length > begin+remaining ? "…" : "");
        remaining -= row.text.length;
        rows.push({ ...row, index, match:offset-begin+(begin ? 1 : 0), truncated });
    }
    if (backwards) {
        start -= rows.length;
        rows.reverse();
    }
    return { rows, start, total, request, query, reveal };
}

async function convert(engine, bytes, name, password, file) {
    const read = () => file ? readArchive(engine,file) : typeof password === "string"
        ? engine.convertProtectedPdf(bytes, name, password) : engine.convert(bytes, name);
    const error = read();
    if (error !== "mapsRequired") return error;
    const {default:integrity} = await import("./docling-cmaps.mjs");
    const response = await fetch(new URL("./docling-cmaps.bin", import.meta.url), {mode:"same-origin",integrity});
    if (!response.ok) return "unsupported";
    const data = new Uint8Array(await response.arrayBuffer());
    engine.loadMaps(data);
    return read();
}

self.onmessage = async ({ data }) => {
    try {
        if (data.file?.size > 64*1024*1024) return postMessage({error:"large"});
        if (data.ranks?.size > 12*1024*1024) return postMessage({error:"ranksError"});
        if (data.batch) {
            if (data.batch.length > 250) return postMessage({failed:true,error:"batchLimit"});
            const large = data.batch.find(file => file.size > 64*1024*1024);
            if (large) return postMessage({failed:true,name:large.name,error:"large"});
        }
        const engine = await (session ??= open());
        if (data.archive) {
            const {root,original,name,seconds,id} = data.archive;
            if (root.size > 131072 || original.size > 32*1024*1024)
                return postMessage({archive:"indeterminate|limit",id});
            const answer = engine.validateArchive(new Uint8Array(await original.arrayBuffer()),name,
                new Uint8Array(await root.arrayBuffer()),seconds);
            return postMessage({archive:answer,id});
        }
        if (data.batch) {
            beginBatch(engine);
            let completed = 0;
            for (const file of data.batch) {
                postMessage({processing:file.name});
                const start = performance.now();
                const error = canSeek(file) ? await convert(engine,null,file.name,null,file)
                    : await convert(engine, new Uint8Array(await file.arrayBuffer()),file.name);
                if (error) return postMessage({failed:true,name:file.name,error});
                engine.addBatch(++completed);
                postMessage({completed,elapsedMs:performance.now()-start,managedBytes:engine.managedBytes()});
            }
            return postMessage({done:true,zip:endBatch(engine)});
        }
        if (data.preview) {
            const {preview,number,limit} = data;
            let pixels;
            try {
                pixels = previewPage(engine,number,limit);
            } catch (error) {
                // A page with many nested transparency layers can exceed the
                // raster budget at full size. Retry once at a smaller scale.
                if (limit <= 900) throw error;
                pixels = previewPage(engine,number,Math.floor(limit / 2));
            }
            const info = Array.from(engine.previewInfo());
            return postMessage({preview,info,pixels},[pixels.buffer]);
        }
        if (data.native) {
            const original = previewPage(engine,data.native,0,data.quality);
            const [w,h,,angle] = engine.previewInfo();
            const [width,height] = angle === 90 || angle === 270 ? [h,w] : [w,h];
            const png = data.settings ? engine.renderVariation(data.native,JSON.stringify(data.settings),data.quality)
                : engine.renderPage(data.native,data.quality);
            const axes = data.settings ? undefined : JSON.parse(engine.fontAxes());
            return postMessage({native:data.native,request:data.request,axes,png,original,width,height,
                outlined:engine.outlinedWords(),positioned:engine.positionedWords()},[png.buffer,original.buffer]);
        }
        if (data.pageText) return postMessage({pageText:data.pageText,words:JSON.parse(engine.pageText(data.pageText))});
        if (data.inspect != null) return postMessage({inspect:data.inspect,details:JSON.parse(engine.details(data.inspect))});
        if (data.chunkStart != null) {
            const start = data.chunkStart;
            if (!Number.isInteger(start) || start < 0 || start >= chunkCount) throw Error("Invalid chunk page");
            return postMessage({chunkPage:preview(engine,chunkCount,chunk,start)});
        }
        if (data.browse) return postMessage({ found:browse(engine,data.browse) });
        if (data.page) return postMessage({ page:data.page, boxes:engine.pageBoxes(data.page) });
        if (data.export) {
            const { format, index } = data.export;
            if (format === "form") {
                try {
                    const bytes = new Uint8Array(await data.file.arrayBuffer());
                    const content = engine.writeFields(bytes,JSON.stringify(data.export.values));
                    return postMessage({exported:{format,content}});
                } catch { return postMessage({fieldSaveError:true}); }
            }
            if (format === "json" || format === "extended") {
                const content = jsonBlob(engine, format === "extended");
                return postMessage({ exported: { format, index, content } });
            }
            const content = format === "chunks.json" ? allChunks(engine) : format === "jsonl" ? engine.jsonLines() : format === "zip" ? engine.imagesZip()
                : format === "page" ? engine.renderPage(index,1)
                : format === "image" || format === "png" ? engine.imageData(index, format === "png")
                : engine.exportText(format,index);
            return postMessage({ exported: { format, index, content } },format === "page" ? [content.buffer] : []);
        }
        const result = {};
        let boundary;
        function sample(phase) {
            const now = performance.now();
            const point = {phase,elapsedMs:now-boundary,managedBytes:engine.managedBytes()};
            boundary = now;
            postMessage({sample:point});
            return point;
        }
        if (data.file || data.edit) {
            const seek = data.file && !data.fields && data.password == null && canSeek(data.file);
            const bytes = data.file && !seek ? new Uint8Array(await data.file.arrayBuffer()) : null;
            const start = boundary = performance.now();
            const locked = data.password != null;
            if (data.fields) {
                try { engine.applyFields(bytes,JSON.stringify(data.fields)); }
                catch { return postMessage({fieldError:true}); }
                result.applied = true;
            } else if (data.edit) {
                const {action,index,value,level} = data.edit;
                engine.edit(action,index,value,level);
                result.edited = action === "move" ? level : index;
            } else {
                if (data.fonts?.length) {
                    if (data.fonts.length > 32 || data.fonts.reduce((sum,font) => sum+font.size,0) > 64*1024*1024)
                        return postMessage({error:"large"});
                    for (const font of data.fonts)
                        engine.addFont(font.name.slice(0,-4),new Uint8Array(await font.arrayBuffer()));
                }
                const error = await convert(engine,bytes,data.file.name,data.password,seek ? data.file : null);
                if (error) return postMessage({ error });
            }
            result.phases = [sample(data.edit || data.fields ? "updateModel" : "convertModel")];
            matches = lastQuery = undefined;
            result.pageCount = engine.pageCount();
            result.canUndo = engine.canUndo();
            result.signatures = data.file && data.file.name.toLowerCase().endsWith(".pdf")
                ? engine.signatureReport().split(",").filter(Boolean).map(entry => entry.split("|")) : [];
            result.warnings = engine.compatibilityWarnings().split(",").filter(Boolean);
            result.signatureNames = result.signatures.length && !locked ? JSON.parse(engine.signatureNames()) : [];
            result.hasXfa = engine.hasXfa();
            result.boundXfa = result.hasXfa && engine.boundXfa();
            result.fields = locked || data.edit ? [] : JSON.parse(engine.formFields());
            result.markdown = engine.markdown();
            result.phases.push(sample("markdownPhase"));
            result.elapsed = boundary - start;
            result.memory = result.phases.at(-1).managedBytes;
            result.outline = JSON.parse(engine.outline());
            result.officePages = Array.from(engine.officePages());
            result.tables = [];
            for (let i = 0; i < engine.blockCount(); i++)
                if (engine.blockKind(i) === "table") result.tables.push(i);
            result.images = Array.from({ length: engine.imageCount() }, (_,i) => engine.imageName(i));
            result.blocks = preview(engine, engine.blockCount(), block);
            result.previews = {};
            let budget = 8 * 1024 * 1024, count = 0;
            for (const { image } of result.blocks.rows) {
                if (image === undefined || result.previews[image] || count >= 20 || engine.imageLength(image) > budget) continue;
                if (["image/jp2","image/j2c"].includes(engine.imageType(image))) {
                    count++;
                    try {
                        const png = engine.imageData(image,true);
                        if (png.length && png.length <= budget) {
                            budget -= png.length;
                            result.previews[image] = new Blob([png], {type:"image/png"});
                        }
                    } catch { /* The original is still available for export. */ }
                    continue;
                }
                budget -= engine.imageLength(image);
                count++;
                result.previews[image] = new Blob([engine.imageData(image,false)], {type:engine.imageType(image)});
            }
            result.phases.push(sample("prepareViews"));
        }
        boundary = performance.now();
        if (data.ranks) {
            try { engine.loadVocabulary(await data.ranks.text()); }
            catch { return postMessage({error:"ranksError"}); }
        }
        chunkCount = 0;
        const count = engine.split(data.words, data.overlap, data.mode ?? "words");
        if (count < 0) return postMessage({ ...result, error: "limit" });
        chunkCount = count;
        result.chunks = preview(engine, count, chunk);
        result.chunks.measurement = sample("chunks");
        result.chunks.settings = {mode:data.mode ?? "words",words:data.words,overlap:data.overlap};
        result.chunks.mode = data.mode ?? "words";
        postMessage(result);
    } catch (error) {
        if (data.export?.format === "chunks.json" && error instanceof RangeError)
            return postMessage({chunkExportLimit:true});
        if (data.archive) return postMessage({archive:"indeterminate|validation-error",id:data.archive.id});
        if (data.batch) return postMessage({failed:true,error:"exportError"});
        if (data.preview) return postMessage({preview:data.preview,error:"viewerError"});
        if (data.native) return postMessage({native:data.native,request:data.request,error:"renderError"});
        if (data.chunkStart != null) return postMessage({chunkPageError:true});
        if (data.pageText || data.inspect != null) return postMessage({inspectError:true});
        if (data.browse || data.page) return postMessage({ inspectError:true, request:data.browse?.request });
        postMessage(data.export ? { exportError: true } : { error: "invalid" });
    } finally {
        delete data.password;
        // A batch always runs in a dedicated one-shot worker. Drop partial ZIP state on failure.
        if (data.batch) self.close();
    }
};
