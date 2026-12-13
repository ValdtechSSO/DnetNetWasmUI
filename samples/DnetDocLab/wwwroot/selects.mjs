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

// DnetSelect owns opening and selection. Keep the keyboard cursor on the
// trigger while the overlay virtualizes its list, even inside a modal.
let trigger, cursor;
function highlight(scroll) {
    const host = trigger.closest(".lab-select");
    const option = document.getElementById(host.id+"-option-"+cursor);
    root.querySelector(".lab-option.active")?.classList.remove("active");
    if (option) {
        trigger.setAttribute("aria-activedescendant",option.id);
        option.classList.add("active");
        if (scroll) option.scrollIntoView({block:"nearest"});
    } else {
        trigger.removeAttribute("aria-activedescendant");
        if (!scroll) return;
        const list = root.querySelector(".dnet-select-list-items");
        const row = list?.querySelector(".dnet-select-list-item");
        if (row) list.scrollTop = cursor*(row.offsetHeight+parseFloat(getComputedStyle(row).marginBottom));
    }
}

new MutationObserver(() => {
    const panel = root.querySelector(".lab-select-panel");
    if (!panel) {
        trigger?.removeAttribute("aria-controls");
        trigger?.removeAttribute("aria-activedescendant");
        trigger = undefined;
        return;
    }
    const combo = document.querySelector(".lab-select [aria-expanded=true]");
    if (!combo) return;
    if (trigger !== combo) {
        trigger = combo;
        const host = trigger.closest(".lab-select");
        trigger.setAttribute("aria-controls",panel.id);
        panel.setAttribute("aria-label",trigger.getAttribute("aria-label"));
        cursor = Math.max(0,choices.get(host).findIndex(row => row[0] === host.value));
    }
    highlight(false);
}).observe(root,{childList:true,subtree:true});

document.addEventListener("keydown",event => {
    if (!trigger) return;
    // Escape belongs to the list first. Leave the enclosing dialog open.
    if (event.key === "Escape") { event.preventDefault(); return; }
    if (event.target !== trigger) return;
    if (event.key === "Tab") {
        root.querySelector(".dnet-dialog-icon-wrapper")?.click();
        return;
    }
    if (!["ArrowDown","ArrowUp","Home","End","Enter"," "].includes(event.key)) return;
    event.preventDefault();
    event.stopPropagation();
    const host = trigger.closest(".lab-select");
    const last = choices.get(host).length-1;
    if (event.key === "Enter" || event.key === " ") {
        document.getElementById(host.id+"-option-"+cursor)?.click();
        return;
    }
    if (event.key === "Home") cursor = 0;
    else if (event.key === "End") cursor = last;
    else cursor = Math.max(0,Math.min(last,cursor+(event.key === "ArrowDown" ? 1 : -1)));
    highlight(true);
},true);
