// Compare the entire outputs before limiting what is mounted in the dialog.
function normalize(text) {
    return text.replace(/\r\n?/g, "\n").replace(/\n$/, "");
}

function differences(left, right) {
    const changes = [];
    let a = 0, b = 0, line = 1;
    while (a <= left.length || b <= right.length) {
        const endA = left.indexOf("\n",a), endB = right.indexOf("\n",b);
        const managed = left.slice(a,endA < 0 ? left.length : endA);
        const rust = right.slice(b,endB < 0 ? right.length : endB);
        if (managed !== rust || a > left.length || b > right.length) {
            let i = 0;
            while (i < managed.length && managed[i] === rust[i]) i++;
            changes.push({line, a: Math.min(left.length,a+i), b: Math.min(right.length,b+i)});
        }
        line++;
        a = (endA < 0 ? left.length : endA) + 1;
        b = (endB < 0 ? right.length : endB) + 1;
    }
    return changes;
}

function showText(node, text, diff, endLabel) {
    node.replaceChildren();
    // Include context around a mismatch even if it is far beyond the preview limit.
    const start = Math.max(0, (diff?.index ?? 0) - 8000);
    const end = Math.min(text.length, (diff?.index ?? 0) + 24000);
    const snippet = text.slice(start, end);
    const before = diff ? snippet.slice(0, diff.index - start) : "";
    const relative = before.split("\n").length - 1;
    const base = (diff?.line ?? 1) - relative;
    const lines = snippet.split("\n");
    const from = Math.max(0, relative - 100);
    const to = Math.min(lines.length, relative + 400);
    for (let i = from; i < to; i++) {
        const row = document.createElement("div");
        row.className = "line";
        row.dataset.line = base + i;
        const span = document.createElement("span");
        span.textContent = (i === from && (start || from) ? "…" : "") + lines[i] +
            (i === to - 1 && (end < text.length || to < lines.length) ? "…" : "");
        if (diff && i === relative) {
            row.classList.add("difference");
            if (diff.index === text.length) span.append(" " + endLabel);
        }
        row.append(span);
        node.append(row);
    }
    const match = node.querySelector(".difference");
    node.scrollTop = match ? match.offsetTop - node.clientHeight / 3 : 0;
}

export function compareMarkdown(file, result, workerUrl, t, save) {
    const $ = id => document.getElementById(id);
    const dialog = $("comparison");
    const verdict = $("verdict");
    const outputs = $("outputs");
    outputs.hidden = true;
    $("diff-controls").hidden = true;
    verdict.textContent = t("comparing");
    dialog.showModal();
    let worker;
    dialog.onclose = () => {
        worker?.terminate();
        $("prev-diff").onclick = $("next-diff").onclick = $("diff-save").onclick = null;
        $("managed-save").onclick = $("rust-save").onclick = null;
        $("managed").replaceChildren();
        $("rust").replaceChildren();
    };
    function fail(reason) {
        worker?.terminate();
        verdict.textContent = t(reason === "refText" ? "refText" : "refError");
    }
    try {
        worker = new Worker(workerUrl, { type: "module" });
    } catch { return fail(); }
    worker.onerror = worker.onmessageerror = fail;
    worker.onmessage = ({ data }) => {
        if (data.error) return fail(data.error);
        worker.terminate();
        const left = normalize(result.markdown), right = normalize(data.markdown);
        const changes = left === right ? [] : differences(left,right);
        const diff = changes[0];
        verdict.textContent = diff ? t("different") + diff.line :
            t(result.markdown === data.markdown ? "same" : "lineEndings");
        $("rust-title").textContent = "docling.rs " + data.version + " · Rust";
        const ms = elapsed => elapsed.toLocaleString(document.documentElement.lang, { maximumFractionDigits: 2 }) + " ms";
        $("managed-ms").textContent = ms(result.elapsed);
        $("rust-ms").textContent = ms(data.elapsed);
        $("managed-save").onclick = () => save(result.markdown, ".dnet.md");
        $("rust-save").onclick = () => save(data.markdown, ".rust.md");
        outputs.hidden = false;
        let position = 0;
        function select(index) {
            position = index;
            const item = changes[index];
            $("prev-diff").disabled = index === 0;
            $("next-diff").disabled = index >= changes.length-1;
            $("diff-number").textContent = (index+1) + " / " + changes.length;
            showText($("managed"),left,item && { index:item.a, line:item.line },t("end"));
            showText($("rust"),right,item && { index:item.b, line:item.line },t("end"));
        }
        $("diff-controls").hidden = !diff;
        $("prev-diff").onclick = () => select(position-1);
        $("next-diff").onclick = () => select(position+1);
        $("diff-save").onclick = () => {
            const a = left.split("\n"), b = right.split("\n");
            save(JSON.stringify(changes.map(({line}) => ({
                line, managed:a[line-1] ?? null, rust:b[line-1] ?? null
            }))),".diff.json");
        };
        select(0);
    };
    worker.postMessage(file);
}
