import { connectClient } from "./client.mjs";

export const mountViewer = (host, port) => mount(host, port, false);
export const mountEditor = (host, port) => mount(host, port, true);

const template = `
<style>
:host {display:block;min-width:0;color:#182334;font:14px/1.45 system-ui,sans-serif}
* {box-sizing:border-box}
section {background:white;border:1px solid #d5dce7;border-radius:12px;overflow:hidden}
header,footer,form,nav {display:flex;flex-wrap:wrap;align-items:center;gap:6px}
header,footer,form {padding:10px 12px}
header {justify-content:space-between;background:#19253b;color:white}
nav {font-variant-numeric:tabular-nums}
button,input {font:inherit;border:1px solid #bac7d6;border-radius:6px;background:white;color:#243450;padding:6px 10px}
button {cursor:pointer;font-weight:550}
header button {background:#293951;border-color:#51617b;color:white}
button:hover:enabled {background:#deedff;color:#12294b}
button:disabled {opacity:.55;cursor:default}
:focus-visible {outline:3px solid #3596f5;outline-offset:1px}
figure {height:var(--pdf-height,55vh);min-height:180px;overflow:auto;background:#e8ecf1;margin:0;padding:16px}
#sheet {position:relative;width:max-content;margin:auto}
#sheet mark {position:absolute;background:#ffc40065;outline:1px solid #ae7400;pointer-events:none}
[role=search] {display:flex;gap:6px;flex-wrap:wrap;align-items:center;padding:8px 12px}
img {display:block;margin:auto;box-shadow:0 2px 9px #0f172a24}
input {flex:1;min-width:120px}
.primary {background:#234fba;color:white;border-color:#234fba}
footer {justify-content:space-between;border-top:1px solid #e1e6ef;color:#425675}
ol {margin:0;max-height:12rem;overflow:auto;padding:0 12px;list-style:none}
li {overflow-wrap:anywhere;padding:8px 0;border-top:1px solid #e1e6ef}
li button {margin-left:6px}
[role=alert] {color:#b32330}
[hidden] {display:none}
</style>
<section aria-label="PDF">
<header>
<nav aria-label="Pages"><button id="prev" aria-label="Previous page">‹</button>
<span id="page"></span><button id="next" aria-label="Next page">›</button></nav>
<nav aria-label="Zoom"><button id="out" aria-label="Zoom out">−</button>
<span id="scale"></span><button id="in" aria-label="Zoom in">+</button></nav>
<button id="save">Download</button>
</header>
<div role="search" aria-label="Document search">
<input id="query" type="search" aria-label="Search PDF" maxlength="256" placeholder="Search PDF">
<button id="find">Find page</button><button id="clear" hidden>Clear</button>
<span id="result" role="status"></span>
</div>
<figure aria-busy="true"><div id="sheet"><img alt="PDF"></div></figure>
<form hidden>
<input id="text" maxlength="4096" aria-label="Text" placeholder="Comment or new text">
<button class="primary" id="comment" type="submit">Comment</button>
<input id="before" maxlength="4096" aria-label="Find text" placeholder="Find text">
<button id="replace" type="button">Replace</button>
<button id="add" type="button">Add text</button>
<button id="rotate" type="button">Rotate</button>
</form>
<ol aria-label="Revision history"></ol>
<footer><span id="revision" role="status"></span><span role="alert"></span></footer>
</section>`;

function mount(host, port, edit) {
    const client = connectClient(port);
    const container = document.createElement("div");
    const root = container.attachShadow({ mode: "open" });
    root.innerHTML = template;
    host.append(container);
    const $ = selector => root.querySelector(selector);
    const text = $("#text"), before = $("#before"), alert = $("[role=alert]");
    let page = 0, scale = 1, generation = 0, url, state, disposed = false, writing = false, draft;
    const show = error => { if (!disposed) alert.textContent = error.message; };
    const downloadUrls = new Set();
    let result, searchId = 0, searching = false;
    function clearSearch() {
        searchId++;
        result = undefined;
        searching = false;
        $("#find").textContent = "Find page";
        $("#clear").hidden = true;
        $("#result").textContent = "";
        $("#sheet").querySelectorAll("mark").forEach(mark => mark.remove());
    }
    function highlight() {
        $("#sheet").querySelectorAll("mark").forEach(mark => mark.remove());
        if (result?.page !== page || result.revision !== state.revision) return;
        for (const [left, top, right, bottom] of result.boxes) {
            const mark = document.createElement("mark");
            Object.assign(mark.style, { left: left*100+"%", top: top*100+"%",
                width: (right-left)*100+"%", height: (bottom-top)*100+"%" });
            $("#sheet").append(mark);
        }
        $("#sheet mark")?.scrollIntoView({ block: "nearest", inline: "nearest" });
    }
    async function find() {
        if (searching) { clearSearch(); return; }
        const query = $("#query").value.trim();
        if (!query || !state) return;
        const start = result ? (result.page + 1) % state.pages : page;
        clearSearch();
        const token = searchId, revision = state.revision;
        searching = true;
        alert.textContent = "";
        $("#find").textContent = "Cancel";
        try {
            for (let scanned = 0; scanned < state.pages;) {
                const first = (start + scanned) % state.pages;
                const count = Math.min(8, state.pages - first, state.pages - scanned);
                $("#result").textContent = "Searching " + (first + 1) + " / " + state.pages;
                const hit = await client.find(query, first, count);
                if (token !== searchId) return;
                if (hit.revision !== revision) { clearSearch(); return; }
                if (hit.page !== null) {
                    result = hit;
                    page = hit.page;
                    $("#result").textContent = "Match on page " + (page + 1);
                    $("#clear").hidden = false;
                    await refresh();
                    return;
                }
                scanned += count;
            }
            $("#result").textContent = "No matches";
        } catch (error) {
            if (token === searchId) { clearSearch(); show(error); }
        } finally {
            if (token === searchId) {
                searching = false;
                $("#find").textContent = result ? "Next matching page" : "Find page";
            }
        }
    }
    $("#find").onclick = find;
    $("#query").oninput = clearSearch;
    $("#query").onkeydown = event => {
        if (event.key === "Enter") find();
        if (event.key === "Escape") clearSearch();
    };
    $("#clear").onclick = () => { clearSearch(); $("#query").value = ""; $("#query").focus(); };
    function history() {
        const list = $("ol"), closed = new Set();
        list.replaceChildren();
        for (const change of state.log) {
            if (change.action === "resolve") closed.add(change.thread);
            if (change.action === "reopen") closed.delete(change.thread);
        }
        for (const change of state.log) {
            if (change.page !== page) continue;
            const { number, author, action, thread, text } = change;
            const item = document.createElement("li");
            item.textContent = "#" + number + " " + author + " · " + action +
                (thread ? " #" + thread : "") + (text ? " · " + text : "");
            if (edit && action === "comment" && state.role !== "viewer") {
                const button = (label, action) => {
                    const control = document.createElement("button");
                    control.textContent = label;
                    control.onclick = () => commit(action, number);
                    item.append(control);
                };
                if (!closed.has(number)) button("Reply", "reply");
                if (state.role === "editor") {
                    if (closed.has(number)) button("Reopen", "reopen");
                    else button("Resolve", "resolve");
                }
            }
            list.append(item);
        }
    }
    async function refresh() {
        const token = ++generation;
        $("figure").ariaBusy = "true";
        try {
            const next = await client.read();
            if (token !== generation) return;
            if (state && next.revision !== state.revision) clearSearch();
            state = next;
            $("#page").textContent = (page + 1) + " / " + state.pages;
            $("#scale").textContent = Math.round(scale * 100) + "%";
            $("#revision").textContent = "Revision " + state.revision;
            $("#prev").disabled = page === 0;
            $("#next").disabled = page === state.pages - 1;
            $("#out").disabled = scale <= 0.25;
            $("#in").disabled = scale >= 3;
            $("form").hidden = !edit || state.role === "viewer";
            for (const id of ["before", "replace", "add", "rotate"]) $("#" + id).hidden = state.role !== "editor";
            history();
            const image = await client.render(page, scale);
            if (token !== generation) return;
            if (url) URL.revokeObjectURL(url);
            url = URL.createObjectURL(new Blob([image], { type: "image/png" }));
            $("img").src = url;
            $("img").alt = "PDF page " + (page + 1);
            await $("img").decode();
            if (token === generation) highlight();
        } catch (error) {
            if (token === generation) { $("img").removeAttribute("src"); show(error); }
        } finally {
            if (token === generation) $("figure").ariaBusy = "false";
        }
    }
    async function commit(action, thread = 0) {
        if (writing || !state) return;
        const usesText = ["comment", "reply", "replace", "add"].includes(action);
        writing = true;
        alert.textContent = "";
        const expected = usesText ? draft ?? state.revision : state.revision;
        const content = text.value, find = before.value;
        try {
            await client.commit(expected, crypto.randomUUID(), {
                action, page, thread, text: usesText ? content : "", before: action === "replace" ? find : ""
            });
            if (usesText && content === text.value && find === before.value) {
                text.value = before.value = "";
                draft = undefined;
            }
        } catch (error) {
            show(error);
            if (expected !== state.revision) draft = state.revision;
        } finally { writing = false; }
    }
    $("form").oninput = () => { draft = text.value || before.value ? draft ?? state.revision : undefined; };
    $("form").onsubmit = event => { event.preventDefault(); commit("comment"); };
    for (const action of ["replace", "add", "rotate"]) $("#" + action).onclick = () => commit(action);
    function navigate(step) {
        if (!state || page + step < 0 || page + step >= state.pages) return;
        clearSearch();
        page += step;
        $("figure").scrollTop = 0;
        refresh();
    }
    $("#next").onclick = () => navigate(1);
    $("#prev").onclick = () => navigate(-1);
    $("#out").onclick = () => { scale = Math.max(.25, scale - .25); refresh(); };
    $("#in").onclick = () => { scale = Math.min(3, scale + .25); refresh(); };
    $("#save").onclick = async () => {
        try {
            const bytes = await client.save();
            if (disposed) return;
            const link = document.createElement("a");
            link.href = URL.createObjectURL(new Blob([bytes], { type: "application/pdf" }));
            downloadUrls.add(link.href);
            link.download = "document.pdf";
            link.click();
            setTimeout(() => { URL.revokeObjectURL(link.href); downloadUrls.delete(link.href); }, 10000);
        } catch (error) { show(error); }
    };
    client.subscribe(refresh);
    return {
        ready: refresh(),
        save: client.save,
        dispose() {
            clearSearch();
            disposed = true;
            generation++;
            client.close();
            if (url) URL.revokeObjectURL(url);
            for (const link of downloadUrls) URL.revokeObjectURL(link);
            container.remove();
        }
    };
}
