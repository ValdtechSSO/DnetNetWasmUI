import { disableChoices } from "./selects.mjs";

function percentile(values, p) {
    if (!values?.length) return "—";
    const sorted = [...values].sort((a,b) => a-b);
    return sorted[Math.ceil(sorted.length * p) - 1].toFixed(3);
}

const suite = [
    ["paragraph.txt","A local paragraph with accents. Café y té."],
    ["headings.md","# Daily notes\n\n## Section\n\nAn ordinary paragraph."],
    ["list.md","- First\n- Second"],
    ["data.csv","City,Value\nMadrid,100\nLima,120"],
    ["web.html","<html><body><p>First paragraph.</p><p>Second paragraph.</p></body></html>"],
    ["notes.adoc","= Report\n\nText."],
    ["message.eml","From: Ana <ana@example.com>\r\nSubject: Field report\r\nContent-Type: text/plain\r\n\r\nA field report."]
].map(([name,value]) => new File([value],name));

export function benchmark(url, t, save, getFile, engineUrl) {
    const $ = id => document.getElementById(id);
    const dialog = $("bench"), history = [];
    let worker;
    function stop() {
        worker?.terminate();
        worker = undefined;
        disableChoices($("runs"),false);
        for (const id of ["measure","batch","batch-zip","suite"]) $(id).disabled = id === "measure" && !getFile();
        $("stop").hidden = true;
    }
    function fields(row) {
        return [row.name, row.count, percentile(row.managed,.5), percentile(row.managed,.95),
            percentile(row.reference,.5), percentile(row.reference,.95),
            row.heap ? (row.heap / 1048576).toFixed(2) : "—", row.error ?? (row.match ? "match" : "different")];
    }
    function render() {
        const body = $("history").tBodies[0];
        body.replaceChildren();
        for (const item of history) {
            const row = body.insertRow();
            const values = fields(item);
            values[7] = item.error ? t("failed") : t(item.match ? "equal" : "unequal");
            for (const value of values) row.insertCell().textContent = value;
            if (item.error) row.title = t(item.error);
        }
        $("history-csv").disabled = !history.length;
    }
    function run(files, archive = false) {
        if (!files.length) return;
        stop();
        if (!dialog.open) dialog.showModal();
        if (archive && files.length > 250) { $("bench-status").textContent = t("batchLimit"); return; }
        disableChoices($("runs"),true);
        for (const id of ["measure","batch","batch-zip","suite"]) $(id).disabled = true;
        $("stop").hidden = false;
        $("bench-status").textContent = t("busy");
        function unavailable() {
            stop();
            $("bench-status").textContent = t("startup");
        }
        try { worker = new Worker(archive ? engineUrl : url,{type:"module"}); }
        catch { return unavailable(); }
        const current = worker;
        current.onerror = current.onmessageerror = () => { if (worker === current) unavailable(); };
        current.onmessage = ({ data }) => {
            if (worker !== current) return;
            if (data.done || data.failed) {
                stop();
                if (data.zip) save(data.zip,".zip","docling");
                $("bench-status").textContent = data.failed ? (data.name ?? "")+" "+t(data.error ?? "startup") : t("finished") + " · " + files.length;
                return;
            }
            if (archive) {
                $("bench-status").textContent = data.completed+" / "+files.length+" · "+Math.round(100*data.completed/files.length)+"%";
                return;
            }
            history.unshift(data);
            if (history.length > 500) history.pop();
            $("bench-status").textContent = data.index + " / " + files.length;
            render();
        };
        current.postMessage(archive ? {batch:files} : { files, count: Number($("runs").value) });
    }
    $("benchmark").onclick = () => { stop(); render(); dialog.showModal(); };
    $("measure").onclick = () => run([getFile()]);
    $("batch").onclick = () => $("batch-files").click();
    $("batch-zip").onclick = () => $("zip-files").click();
    $("zip-files").onchange = e => { run([...e.target.files],true); e.target.value = ""; };
    $("batch-files").onchange = e => { run([...e.target.files]); e.target.value = ""; };
    $("suite").onclick = () => run(suite);
    $("stop").onclick = () => { stop(); $("bench-status").textContent = t("stopped"); };
    dialog.onclose = stop;
    $("clear").onclick = () => { history.length = 0; render(); $("bench-status").textContent = ""; };
    $("history-csv").onclick = () => {
        const rows = ["file,runs,csharp_p50_ms,csharp_p95_ms,rust_p50_ms,rust_p95_ms,managed_mib,parity,bytes,csharp_samples_ms,rust_samples_ms"];
        for (const item of history) {
            const row = fields(item);
            if (/^[=+@\-\s＝＋－＠\p{Cc}\p{Cf}]/u.test(row[0])) row[0] = "'" + row[0];
            row.push(item.size, item.managed?.join(" "), item.reference?.join(" "));
            rows.push(row.map(value => '"' + String(value ?? "").replaceAll('"','""') + '"').join(","));
        }
        save(rows.join("\r\n"),".csv","docling-benchmark");
    };
    return run;
}
