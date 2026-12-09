// Browser preferences that belong to the demo application, as in the Blazor sample (MainLayout and
// theming-playground.js): the theme and language live on <html>, in localStorage ("dnet.theme",
// "dnet.language") and in the ?theme= / ?lang= query, which also lets tests pick them.
const themes = ["light", "dark", "liquid-glass", "liquid-glass-dark", "modern", "compact", "high-contrast"];
const query = new URLSearchParams(typeof location !== "undefined" ? location.search : "");

// Stored as JSON, as the sample's dnetinterop.set writes them.
function stored(name) {
  try {
    const raw = localStorage.getItem(name);
    if (raw === null) return null;
    try { return JSON.parse(raw); } catch { return raw; }
  } catch { return null; }
}

function store(name, value) { try { localStorage.setItem(name, JSON.stringify(value)); } catch { } }

export function getTheme() {
  const requested = query.get("theme") ?? stored("dnet.theme");
  if (requested === "") return "light";
  return themes.includes(requested) ? requested : "liquid-glass";
}

export function getLanguage() {
  const requested = query.get("lang") || stored("dnet.language") || "";
  return requested && requested.toLowerCase().startsWith("en") ? "en-US" : "es-ES";
}

// Light is the default token set: like the Blazor sample, it is stored and applied as an empty value.
export function setTheme(theme) {
  const value = theme === "light" ? "" : theme;
  document.documentElement.dataset.dnetTheme = value;
  store("dnet.theme", value);
}

// The address carries the theme and the language so a link opens the demo as it was shared; links inside the app drop
// them, so the shell writes them back after every navigation (the sample's syncPreferencesUrl).
export function syncPreferencesUrl(theme, language) {
  if (typeof location === "undefined" || typeof history === "undefined") return;
  const url = new URL(location.href);
  url.searchParams.set("theme", theme);
  url.searchParams.set("lang", language);
  if (url.href !== location.href) history.replaceState(history.state, "", url);
}

export function setLanguage(culture) {
  document.documentElement.lang = culture;
  store("dnet.language", culture);
}

// The sample's contacts (wwwroot/sample-data/person_500.json, copied from the Blazor sample). Parsed here and handed
// to .NET as one string (fields separated by U+001F, people by U+001E), so the demo needs no JSON serializer.
export async function loadPeople(url) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`HTTP ${response.status} for ${url}`);
  const people = await response.json();
  // The grid demos also read the other fields (after the first six, which the list demos use).
  const text = value => value === null || value === undefined ? "" : String(value);
  return people.map(p => [p.name ?? "", p.company ?? "", p.address ?? "", p.eyeColor ?? "", p.email ?? "", p.isActive ? "1" : "",
    text(p.personId), text(p.index), text(p.balance), text(p.picture), text(p.age), text(p.gender), text(p.phone), text(p.registered),
    text(p.latitude), text(p.longitude), text(p.greeting), text(p.favoriteFruit)].join("\u001f")).join("\u001e");
}

// The theme studio (/theming), from the Blazor sample's theming-playground.js and dnetinterop: it reads the document's
// theme settings, overrides three custom properties on <html> and copies the resulting CSS.
function toHexColor(value) {
  const color = value.trim();
  const shortHex = /^#([\da-f]{3})(?:[\da-f])?$/i.exec(color);
  if (shortHex) return `#${[...shortHex[1]].map(channel => channel + channel).join("")}`.toLowerCase();
  const fullHex = /^#([\da-f]{6})(?:[\da-f]{2})?$/i.exec(color);
  if (fullHex) return `#${fullHex[1]}`.toLowerCase();

  const probe = document.createElement("span");
  probe.style.color = color;
  probe.style.display = "none";
  document.documentElement.appendChild(probe);
  const resolved = getComputedStyle(probe).color;
  probe.remove();

  const rgb = /^rgba?\(([^)]+)\)$/i.exec(resolved);
  if (rgb) {
    const channels = rgb[1].split(/[\s,\/]+/).slice(0, 3);
    return `#${channels.map(channel => {
      const number = parseFloat(channel) * (channel.endsWith("%") ? 2.55 : 1);
      return Math.round(Math.max(0, Math.min(255, number))).toString(16).padStart(2, "0");
    }).join("")}`;
  }

  // CSS Color 4 values can remain in their original space after computation.
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = 1;
  const context = canvas.getContext("2d", { willReadFrequently: true });
  context.fillStyle = resolved;
  context.fillRect(0, 0, 1, 1);
  return `#${Array.from(context.getImageData(0, 0, 1, 1).data).slice(0, 3)
    .map(channel => channel.toString(16).padStart(2, "0")).join("")}`;
}

// The settings as "theme|#rrggbb|space unit|radius", so .NET needs no JSON serializer.
export function readThemeSettings() {
  const root = document.documentElement;
  const styles = getComputedStyle(root);
  const radius = styles.getPropertyValue("--dnet-btn-radius").trim()
    || styles.getPropertyValue("--dnet-button-border-radius").trim()
    || styles.getPropertyValue("--dnet-sys-radius-pill").trim();
  return [root.dataset.dnetTheme || "", toHexColor(styles.getPropertyValue("--dnet-sys-primary")),
    parseInt(styles.getPropertyValue("--dnet-sys-space-unit"), 10), parseInt(radius, 10)].join("|");
}

export function setThemeProperty(name, value) {
  document.documentElement.style.setProperty(name, value);
}

export function resetThemeOverrides() {
  const style = document.documentElement.style;
  style.removeProperty("--dnet-sys-primary");
  style.removeProperty("--dnet-sys-space-unit");
  style.removeProperty("--dnet-btn-radius");
}

export async function copyText(text) {
  await navigator.clipboard.writeText(text);
  return "copied";
}

// The image editor demo reads the chosen file itself (the Blazor sample's InputFile): its name, type and size first, so the
// demo can refuse it before reading, then its bytes, which reach .NET as a byte array.
export function selectedFile(id) {
  const file = document.getElementById(id)?.files?.[0];
  return file ? [file.name, file.type, file.size] : null;
}

export async function readSelectedFile(id) {
  const input = document.getElementById(id);
  const file = input?.files?.[0];
  if (!file) throw new Error("No file is selected.");
  const bytes = new Uint8Array(await file.arrayBuffer());
  input.value = "";
  return bytes;
}

export async function fetchBytes(url) {
  const response = await fetch(new URL(url, document.baseURI));
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
  return new Uint8Array(await response.arrayBuffer());
}

// High-frequency demo helpers (1M rows jump & 120 FPS rAF loop); no-op during Node prerendering.
export function subscribeFrames(listener) {
  let active = true;
  let rafId = 0;
  function step(timestamp) {
    if (!active) return;
    listener(timestamp);
    if (active) rafId = requestAnimationFrame(step);
  }
  if (typeof requestAnimationFrame === "function") {
    rafId = requestAnimationFrame(step);
  }
  return {
    dispose() {
      active = false;
      if (rafId && typeof cancelAnimationFrame === "function") cancelAnimationFrame(rafId);
    }
  };
}

export function afterNextPaint(callback) {
  let active = true;
  let raf1 = 0;
  let raf2 = 0;
  if (typeof requestAnimationFrame === "function") {
    raf1 = requestAnimationFrame(() => {
      if (!active) return;
      raf2 = requestAnimationFrame(() => {
        if (!active) return;
        active = false;
        callback();
      });
    });
  }
  return {
    dispose() {
      active = false;
      if (raf1 && typeof cancelAnimationFrame === "function") cancelAnimationFrame(raf1);
      if (raf2 && typeof cancelAnimationFrame === "function") cancelAnimationFrame(raf2);
    }
  };
}

export function scrollGridToRatioAndMeasure(hostId, ratio, onDone) {
  let active = true;
  let raf1 = 0;
  let raf2 = 0;
  let vp = null;
  let onScroll = null;

  const finish = t0 => {
    if (!active) return;
    active = false;
    if (vp && onScroll) vp.removeEventListener("scroll", onScroll);
    onDone(performance.now() - t0);
  };

  if (typeof document !== "undefined") {
    vp = document.querySelector(`#${hostId} .blg-viewport`);
    if (vp) {
      const t0 = performance.now();
      const max = Math.max(0, vp.scrollHeight - vp.clientHeight);
      const target = Math.round(max * Math.max(0, Math.min(1, ratio)));
      if (Math.abs(vp.scrollTop - target) < 1) {
        if (typeof requestAnimationFrame === "function") {
          raf1 = requestAnimationFrame(() => finish(t0));
        } else {
          finish(t0);
        }
      } else {
        onScroll = () => {
          if (!active) return;
          if (raf2 && typeof cancelAnimationFrame === "function") cancelAnimationFrame(raf2);
          if (typeof requestAnimationFrame === "function") {
            raf1 = requestAnimationFrame(() => finish(t0));
          } else {
            finish(t0);
          }
        };
        vp.addEventListener("scroll", onScroll, { once: true, passive: true });
        vp.scrollTop = target;
        // Safety fallback if the browser clamps scrollTop without firing scroll.
        if (typeof requestAnimationFrame === "function") {
          raf2 = requestAnimationFrame(() => {
            if (!active) return;
            raf2 = requestAnimationFrame(() => finish(t0));
          });
        }
      }
    }
  }

  return {
    dispose() {
      active = false;
      if (vp && onScroll) vp.removeEventListener("scroll", onScroll);
      if (raf1 && typeof cancelAnimationFrame === "function") cancelAnimationFrame(raf1);
      if (raf2 && typeof cancelAnimationFrame === "function") cancelAnimationFrame(raf2);
    }
  };
}

export function scrollGridBy(hostId, deltaPx) {
  if (typeof document === "undefined") return;
  const vp = document.querySelector(`#${hostId} .blg-viewport`);
  if (!vp) return;
  const max = Math.max(0, vp.scrollHeight - vp.clientHeight);
  if (max <= 0) return;
  const next = vp.scrollTop + deltaPx;
  vp.scrollTop = next >= max ? 0 : next;
}

// Returns the actual viewport-visible view-row range (excluding top/bottom overscan) packed as
// (firstVisible * 4096 + visibleCount) to avoid per-frame array allocations across JS interop.
export function getGridVisibleRange(hostId, rowHeight) {
  if (typeof document === "undefined" || rowHeight <= 0) return 0;
  const vp = document.querySelector(`#${hostId} .blg-viewport`);
  if (!vp) return 0;
  const firstEl = document.querySelector(`#${hostId} .blg-center-cols-container [data-blg-row-index]`);
  if (!firstEl) return 0;
  const vpRect = vp.getBoundingClientRect();
  if (vpRect.height <= 0) return 0;
  const firstRect = firstEl.getBoundingClientRect();
  // data-blg-row-index is 1-based (zone.Offset + i + 1 in BlgBody.cs).
  const domStart = Math.max(0, (Number(firstEl.dataset.blgRowIndex) || 1) - 1);
  const topDelta = Math.max(0, vpRect.top - firstRect.top);
  const skippedTop = Math.floor(topDelta / rowHeight);
  const firstVisible = domStart + skippedTop;
  const partialTop = topDelta - skippedTop * rowHeight;
  const visibleCount = Math.max(1, Math.min(4095, Math.ceil((vpRect.height + partialTop) / rowHeight)));
  return firstVisible * 4096 + visibleCount;
}
