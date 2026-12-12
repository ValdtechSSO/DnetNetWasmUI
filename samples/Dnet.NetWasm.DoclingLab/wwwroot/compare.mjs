// Compare the entire outputs before limiting what is mounted in the dialog.
function normalize(text) {
    return text.replace(/\r\n?/g, "\n").replace(/\n$/, "");
}

function firstDifference(left, right) {
    let index = 0, line = 1;
    while (index < left.length && left[index] === right[index]) {
        if (left[index] === "\n") line++;
        index++;
    }
    return { index, line };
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
    verdict.textContent = t("comparing");
    dialog.showModal();
    let worker;
    dialog.onclose = () => {
        worker?.terminate();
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
    worker.onerror = fail;
    worker.onmessage = ({ data }) => {
        if (data.error) return fail(data.error);
        worker.terminate();
        const left = normalize(result.markdown), right = normalize(data.markdown);
        const diff = left === right ? null : firstDifference(left, right);
        verdict.textContent = diff ? t("different") + diff.line :
            t(result.markdown === data.markdown ? "same" : "lineEndings");
        $("rust-title").textContent = "docling.rs " + data.version + " · Rust";
        const ms = elapsed => elapsed.toLocaleString(document.documentElement.lang, { maximumFractionDigits: 2 }) + " ms";
        $("managed-ms").textContent = ms(result.elapsed);
        $("rust-ms").textContent = ms(data.elapsed);
        $("managed-save").onclick = () => save(result.markdown, ".dnet.md");
        $("rust-save").onclick = () => save(data.markdown, ".rust.md");
        outputs.hidden = false;
        showText($("managed"), left, diff, t("end"));
        showText($("rust"), right, diff, t("end"));
    };
    worker.postMessage(file);
}
