// <dnet-local-storage hidden data-key="…" data-value="…">: DesktopLayout's counterpart of Dnet.Blazor's
// admindashboardinterop.get/set (dnet-admin-dashboard-interop.js). Renderer-independent, like the other Dnet elements
// (ADR-0006, ADR-0012):
//   - once connected, it reports the stored JSON text with a bubbling "change" event whose target value is that text
//     ("" when the key is absent), so a renderer's change listener receives it;
//   - whenever the renderer sets data-value, it stores that text under data-key.
// The renderer never reads or writes `value`; the element never writes attributes.
class DnetLocalStorage extends HTMLElement {
    static observedAttributes = ["data-value"];

    #value = "";
    #reported = false;

    get value() {
        return this.#value;
    }

    connectedCallback() {
        if (this.#reported) return;
        this.#reported = true;
        // After the renderer has finished the update that inserted the element and attached its listeners.
        queueMicrotask(() => {
            if (!this.isConnected) return;
            this.#value = read(this.dataset.key);
            this.dispatchEvent(new Event("change", { bubbles: true }));
        });
    }

    attributeChangedCallback(name, previous, next) {
        if (next === null || next === previous || !this.dataset.key) return;
        try {
            localStorage.setItem(this.dataset.key, next);
        } catch {
            // Storage can be unavailable (private mode, quota); the layout keeps working without it.
        }
    }
}

function read(key) {
    if (!key) return "";
    try {
        return localStorage.getItem(key) ?? "";
    } catch {
        return "";
    }
}

if (!customElements.get("dnet-local-storage")) customElements.define("dnet-local-storage", DnetLocalStorage);
