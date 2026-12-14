import "./controls/_content/Dnet.NetWasm/assets/dnet.mjs";
import { open } from "./controls/browser/DnetDocLab.Controls.mjs";

const choices = new WeakMap();
const root = document.getElementById("lab-controls");
const ui = await open({modules:{labControls:{
    selected(id, index) {
        const host = document.getElementById(id);
        const options = choices.get(host);
        // Dispatch after DnetSelect has detached its panel and finished its signal batch.
        queueMicrotask(() => {
            if (!host?.isConnected || !options?.[index] || choices.get(host) !== options) return;
            host.value = options[index][0];
            host.dispatchEvent(new Event("input",{bubbles:true}));
            host.dispatchEvent(new Event("change",{bubbles:true}));
        });
    }
}}});
ui.start();

export function selectLanguage(language) {
    ui.language(language);
}

// Each row is [value, display text, optional group]. Only the generated host id is a selector.
export function setChoices(host, label, rows, value = rows[0]?.[0], placeholder = "") {
    choices.set(host, rows);
    const index = rows.findIndex(row => row[0] === value);
    host.value = index < 0 ? "" : value;
    ui.options(host.id, label, placeholder, JSON.stringify(rows), index);
}

export function disableChoices(host, disabled) {
    if (host.disabled === disabled) return;
    host.disabled = disabled;
    ui.disable(host.id, disabled);
}

export function removeChoices(parent) {
    for (const host of parent.querySelectorAll(".lab-select")) {
        choices.delete(host);
        ui.remove(host.id);
    }
}

// A native modal makes everything outside it inert. Keep the one DnetOverlay
// in the same top layer as its trigger, including the expanded PDF viewer.
function placeOverlay(event) {
    const host = event.target.closest(".lab-select");
    if (!host) return;
    const container = host.closest("dialog[open]") ?? document.body;
    if (root.parentElement !== container) container.append(root);
}
document.addEventListener("pointerdown", placeOverlay, true);
document.addEventListener("focusin", placeOverlay, true);
document.addEventListener("close", event => {
    if (root.parentElement === event.target) document.body.append(root);
},true);
