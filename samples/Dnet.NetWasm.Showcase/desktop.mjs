// The /Desktop demo's browser side: window placement, dragging, resizing and stacking, the spreadsheet viewport and
// the HUD's DOM counters. C# owns what each window shows; this module owns only geometry (inline left/top/width/height
// and z-index, which NetWasm.UI never binds on a window) and data-* flags, so the two never write the same attribute.
// No HTML is parsed here: the strict Content Security Policy (Trusted Types) stays satisfied.

let zTop = 10;

function front(win) {
  if (!win) return;
  const layer = win.parentElement;
  if (layer) {
    for (const other of layer.children) {
      if (other !== win && other.dataset && other.dataset.active) delete other.dataset.active;
    }
  }
  win.style.zIndex = String(++zTop);
  win.dataset.active = "1";
}

function bounds(desk) {
  const r = desk.getBoundingClientRect();
  return { w: Math.max(320, r.width), h: Math.max(240, r.height) };
}

function place(desk, win) {
  if (win.dataset.placed) return;
  win.dataset.placed = "1";
  const b = bounds(desk);
  const w = Math.min(Number(win.dataset.w) || 520, b.w - 12);
  const h = Math.min(Number(win.dataset.h) || 360, b.h - 12);
  let x = Number(win.dataset.x);
  let y = Number(win.dataset.y);
  const right = Number(win.dataset.right);
  if (right >= 0) x = b.w - w - right;
  else if (!(x >= 0)) x = 8 + Math.random() * Math.max(0, b.w - w - 16);
  if (!(y >= 0)) y = 8 + Math.random() * Math.max(0, b.h - h - 16);
  x = Math.max(0, Math.min(x, b.w - w));
  y = Math.max(0, Math.min(y, b.h - h));
  win.style.left = `${Math.round(x)}px`;
  win.style.top = `${Math.round(y)}px`;
  win.style.width = `${Math.round(w)}px`;
  win.style.height = `${Math.round(h)}px`;
  front(win);
}

export function attachDesktop(deskId, layerId) {
  if (typeof document === "undefined") return { dispose() {} };
  const desk = document.getElementById(deskId);
  const layer = document.getElementById(layerId);
  if (!desk || !layer) return { dispose() {} };

  // The newest window goes on top: place new windows in the order they were opened (data-seq), whatever order they arrive in.
  const placeAll = wins => wins
    .sort((a, b) => (Number(a.dataset.seq) || 0) - (Number(b.dataset.seq) || 0))
    .forEach(win => place(desk, win));
  placeAll([...layer.querySelectorAll(":scope > .dk-window")]);
  const observer = new MutationObserver(records => {
    const added = [];
    for (const record of records) {
      for (const node of record.addedNodes) {
        if (node.nodeType === 1 && node.classList.contains("dk-window")) added.push(node);
      }
    }
    if (added.length) placeAll(added);
  });
  observer.observe(layer, { childList: true });

  let drag = null;
  let raf = 0;
  let lastX = 0;
  let lastY = 0;

  function apply() {
    raf = 0;
    if (!drag) return;
    const b = bounds(desk);
    const dx = lastX - drag.x0;
    const dy = lastY - drag.y0;
    const s = drag.win.style;
    if (drag.mode === "move") {
      const x = Math.max(-drag.w + 80, Math.min(drag.left + dx, b.w - 80));
      const y = Math.max(0, Math.min(drag.top + dy, b.h - 32));
      s.left = `${Math.round(x)}px`;
      s.top = `${Math.round(y)}px`;
    } else {
      s.width = `${Math.round(Math.max(280, Math.min(drag.w + dx, b.w - drag.left)))}px`;
      s.height = `${Math.round(Math.max(180, Math.min(drag.h + dy, b.h - drag.top)))}px`;
    }
  }

  function onDown(e) {
    const win = e.target.closest(".dk-window");
    if (!win || !layer.contains(win)) return;
    front(win);
    if (e.button !== 0 || win.dataset.maximized) return;
    const grip = e.target.closest(".dk-resize");
    const bar = grip ? null : e.target.closest(".dk-titlebar");
    if (!grip && !bar) return;
    if (!grip && e.target.closest("button, input, select, textarea, a")) return;
    e.preventDefault();
    drag = {
      win, mode: grip ? "resize" : "move", x0: e.clientX, y0: e.clientY,
      left: win.offsetLeft, top: win.offsetTop, w: win.offsetWidth, h: win.offsetHeight,
    };
    lastX = e.clientX;
    lastY = e.clientY;
    win.dataset.dragging = "1";
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onUp);
  }

  function onMove(e) {
    if (!drag) return;
    lastX = e.clientX;
    lastY = e.clientY;
    if (!raf) raf = requestAnimationFrame(apply);
  }

  function onUp() {
    if (drag) delete drag.win.dataset.dragging;
    drag = null;
    window.removeEventListener("pointermove", onMove);
    window.removeEventListener("pointerup", onUp);
    window.removeEventListener("pointercancel", onUp);
  }

  desk.addEventListener("pointerdown", onDown);
  return {
    dispose() {
      observer.disconnect();
      desk.removeEventListener("pointerdown", onDown);
      onUp();
      if (raf) cancelAnimationFrame(raf);
    }
  };
}

// Raises a window (a taskbar click, a restore) and marks whether it is maximized, so a drag leaves it alone.
export function focusWindow(windowId, maximized) {
  if (typeof document === "undefined") return;
  const win = document.getElementById(windowId);
  if (!win) return;
  if (maximized) win.dataset.maximized = "1";
  else delete win.dataset.maximized;
  front(win);
}

// The spreadsheet's viewport: "top,left,width,height" after every scroll (once per frame) and resize.
export function observeViewport(scrollId, report) {
  if (typeof document === "undefined") return { dispose() {} };
  const el = document.getElementById(scrollId);
  if (!el) return { dispose() {} };
  let raf = 0;
  let last = "";
  const send = () => {
    raf = 0;
    const next = `${Math.round(el.scrollTop)},${Math.round(el.scrollLeft)},${el.clientWidth},${el.clientHeight}`;
    if (next !== last) {
      last = next;
      report(next);
    }
  };
  const schedule = () => { if (!raf) raf = requestAnimationFrame(send); };
  el.addEventListener("scroll", schedule, { passive: true });
  const resize = typeof ResizeObserver === "function" ? new ResizeObserver(schedule) : null;
  resize?.observe(el);
  send();
  return {
    dispose() {
      el.removeEventListener("scroll", schedule);
      resize?.disconnect();
      if (raf) cancelAnimationFrame(raf);
    }
  };
}

export function scrollViewportTo(scrollId, top, left) {
  if (typeof document === "undefined") return;
  const el = document.getElementById(scrollId);
  if (el) el.scrollTo({ top, left });
}

// Shows the element full screen, or leaves full screen. Called from a click, so the browser allows it.
export function toggleFullscreen(elementId) {
  if (typeof document === "undefined") return;
  if (document.fullscreenElement) {
    document.exitFullscreen?.().catch(() => {});
    return;
  }
  document.getElementById(elementId)?.requestFullscreen?.().catch(() => {});
}

export function domNodeCount() {
  return typeof document === "undefined" ? 0 : document.getElementsByTagName("*").length;
}

// Chromium only (performance.memory); -1 elsewhere.
export function jsHeapMegabytes() {
  const memory = typeof performance !== "undefined" ? performance.memory : undefined;
  return memory && typeof memory.usedJSHeapSize === "number" ? memory.usedJSHeapSize / 1048576 : -1;
}
