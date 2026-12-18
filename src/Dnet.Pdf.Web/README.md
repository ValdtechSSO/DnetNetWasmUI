# Dnet.Pdf.Web

Extract the ZIP under a static HTTPS origin (localhost also works). Keep the directory layout, serve .mjs as JavaScript and .wasm as application/wasm. Allow module workers and blob image URLs. No Lab, framework, CDN or upload service is required.

```html
<div id="review"></div>
<div id="preview"></div>
<script type="module">
import { createWorkspace, mountViewer, mountEditor } from "./sdk/index.mjs";
const bytes = new Uint8Array(await (await fetch("./offer.pdf")).arrayBuffer());
const room = await createWorkspace(bytes);
const editor = mountEditor(document.querySelector("#review"), room.connect("Ana", "editor"));
const viewer = mountViewer(document.querySelector("#preview"), room.connect("Ben"));
await Promise.all([viewer.ready, editor.ready]);
// const updated = await editor.save();
window.addEventListener("pagehide", () => {
    viewer.dispose();
    editor.dispose();
    room.close();
}, { once: true });
</script>
```

The viewer shows a raster, document search, page navigation, zoom, the session history for that page and download. The editor adds comments and replies for reviewers. Editors can also resolve and reopen threads, rotate a page, replace supported text and add text at the default position. Set `--pdf-height` on a host to size the scrolling area. Controls are in English. A viewer can download the entire PDF and read the revision log. Never give it confidential earlier content.

For viewing alone, use `const room = await createWorkspace(bytes, { readOnly: true })` and connect viewers as above. The worker counts page leaves without building the editor. It accepts only the viewer role and rejects all changes. The download contains the original PDF including any signatures. A successful preview provides no signature or trust validation. Input is limited to 64 MiB and 10,000 pages. Unsupported page contents may fail at render time.

Both modes share a cache across participants in the same workspace. It keeps up to four recently used PNGs by page and zoom, up to 4 MiB **combined**. A new revision clears all entries. Each worker reclaims temporary buffers under allocation pressure on cache misses. Close unused workspaces to release their WebAssembly memory.

By default the owner creates one dedicated worker per unsigned PDF (64 MiB input and output limit, 4096 revisions). A connection is a transferable MessagePort. Give each participant one port with the least required role. To serve another frame use `frame.contentWindow.postMessage("review", trustedOrigin, [room.connect(name, "reviewer")])` and check the origin and source before mounting with `event.ports[0]`. Only trusted code should hold the workspace. Closing the workspace ends the session. Dispose each UI before closing.

Search shows the first occurrence on the next matching page, wrapping once. A single term matches part of a word. Phrases match consecutive whole words. Both ignore case. Enter starts the search and Escape cancels it between batches. Zoom retains highlights and a new revision clears them. Search covers extracted words only. Scans require a text layer.

For a custom UI, `await client.find(query, page, count)` searches one to eight pages starting at a zero-based index. It returns the revision, a nullable page number and normalized word boxes in rotated display coordinates. Discard results from stale revisions. Queries are limited to 256 characters and 64 words.

For a custom UI import `connectClient` and pass an unused port. Use `await client.read()` for pages, role, log and revision, `client.subscribe(number => ...)` for notifications (returns an unsubscribe function), `await client.render(page, scale)` for a PNG and `await client.save()` for PDF bytes. Call `client.close()` on disposal.

```js
const reviewer = connectClient(room.connect("Lee", "reviewer"));
const { revision } = await reviewer.read();
const key = crypto.randomUUID();
const thread = await reviewer.commit(revision, key, { action: "comment", page: 0, text: "Check price" });
```

Pages are zero-based. Actions are comment, reply, resolve, reopen, replace, add and rotate. Replies and state changes take a thread number, replacements take before and text. Retry an uncertain result with the identical key and arguments. Reconcile a stale draft against a fresh read before issuing a new request. For networked participants put the C# PdfCollaboration authority behind your authenticated service. This browser package provides local ports, without a hosted network service or persistent history.

Build from the repository root with `tools/e2e/pdf-sdk/run.sh`. The output is `artifacts/pdf/sdk/Dnet.Pdf.Web.zip` plus a SHA-256 digest. The test site is separate from the archive.
