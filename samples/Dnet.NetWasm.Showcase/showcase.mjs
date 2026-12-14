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

// Optional editor comparison settings, fixed when the app starts.
export function useOriginalPhoton() {
  return query.get("imageEngine") === "original";
}

export function imageGpu() {
  return query.get("imageGpu") === "1";
}

export function imageMaxDimension() {
  const size = Number(query.get("imageMax"));
  return Number.isInteger(size) && size > 0 && size <= 16384 ? size : 0;
}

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

export function isDarkTheme() {
  if (typeof document === "undefined") return false;
  const t = document.documentElement.dataset.theme || "";
  return t === "dark" || t === "liquid-glass-dark";
}

export function observeBlockingTime(onBlockingMs) {
  if (typeof PerformanceObserver === "undefined") {
    return { dispose() {} };
  }
  let observer = null;
  try {
    const supported = Array.isArray(PerformanceObserver.supportedEntryTypes)
      ? PerformanceObserver.supportedEntryTypes
      : [];
    const type = supported.includes("long-animation-frame")
      ? "long-animation-frame"
      : supported.includes("longtask")
        ? "longtask"
        : null;
    if (type) {
      observer = new PerformanceObserver(list => {
        let delta = 0;
        for (const entry of list.getEntries()) {
          if (type === "long-animation-frame") {
            const b = typeof entry.blockingDuration === "number"
              ? entry.blockingDuration
              : Math.max(0, entry.duration - 50);
            delta += b;
          } else {
            delta += Math.max(0, entry.duration - 50);
          }
        }
        if (delta > 0) onBlockingMs(delta);
      });
      observer.observe({ type, buffered: false });
    }
  } catch {
    observer = null;
  }
  return {
    dispose() {
      if (observer) {
        try { observer.disconnect(); } catch {}
        observer = null;
      }
    }
  };
}

function prepareHiDpiCanvas(canvasId) {
  if (typeof document === "undefined") return null;
  const canvas = document.getElementById(canvasId);
  if (!canvas || typeof canvas.getContext !== "function") return null;
  const w = Math.max(1, Math.floor(canvas.clientWidth));
  const h = Math.max(1, Math.floor(canvas.clientHeight));
  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  const pw = Math.floor(w * dpr);
  const ph = Math.floor(h * dpr);
  if (canvas.width !== pw || canvas.height !== ph) {
    canvas.width = pw;
    canvas.height = ph;
  }
  const ctx = canvas.getContext("2d");
  if (!ctx) return null;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  return { ctx, w, h };
}

export function drawTradingChart(canvasId, opens, highs, lows, closes, volumes, bid, ask, lastPrice, isDark) {
  const prep = prepareHiDpiCanvas(canvasId);
  if (!prep) return;
  const { ctx, w, h } = prep;
  const n = Math.min(opens.length, highs.length, lows.length, closes.length, volumes.length);
  if (n <= 0) return;

  const padL = 8;
  const padR = 64;
  const padT = 10;
  const padB = 18;
  const plotW = Math.max(20, w - padL - padR);
  const plotH = Math.max(20, h - padT - padB);
  const volH = Math.max(18, plotH * 0.22);
  const priceH = Math.max(20, plotH - volH - 6);

  const bg = isDark ? "#0b111c" : "#f8fafc";
  const gridColor = isDark ? "rgba(148,163,184,0.12)" : "rgba(15,23,42,0.08)";
  const textColor = isDark ? "#94a3b8" : "#475569";
  const upColor = "#10b981";
  const downColor = "#ef4444";
  const upVol = isDark ? "rgba(16,185,129,0.28)" : "rgba(16,185,129,0.24)";
  const downVol = isDark ? "rgba(239,68,68,0.28)" : "rgba(239,68,68,0.24)";
  const emaColor = isDark ? "#38bdf8" : "#0284c7";
  const vwapColor = isDark ? "#f59e0b" : "#d97706";

  ctx.fillStyle = bg;
  ctx.fillRect(0, 0, w, h);

  let minP = lows[0];
  let maxP = highs[0];
  let maxV = 1;
  for (let i = 0; i < n; i++) {
    if (lows[i] < minP) minP = lows[i];
    if (highs[i] > maxP) maxP = highs[i];
    if (volumes[i] > maxV) maxV = volumes[i];
  }
  if (bid > 0 && bid < minP) minP = bid;
  if (ask > 0 && ask > maxP) maxP = ask;
  const span = Math.max(0.05, maxP - minP);
  minP -= span * 0.08;
  maxP += span * 0.08;
  const range = maxP - minP;
  const yOf = p => padT + ((maxP - p) / range) * priceH;

  // Horizontal grid + price scale
  ctx.strokeStyle = gridColor;
  ctx.lineWidth = 1;
  ctx.font = "600 10px ui-monospace, SFMono-Regular, Menlo, monospace";
  ctx.fillStyle = textColor;
  ctx.textAlign = "left";
  ctx.textBaseline = "middle";
  for (let g = 0; g <= 4; g++) {
    const gy = Math.round(padT + (priceH * g) / 4) + 0.5;
    ctx.beginPath();
    ctx.moveTo(padL, gy);
    ctx.lineTo(padL + plotW, gy);
    ctx.stroke();
    const gp = maxP - (range * g) / 4;
    ctx.fillText(gp.toFixed(2), padL + plotW + 6, gy);
  }

  // Vertical grid lines
  const stepX = plotW / n;
  for (let i = 0; i < n; i += 8) {
    const gx = Math.round(padL + (i + 0.5) * stepX) + 0.5;
    ctx.beginPath();
    ctx.moveTo(gx, padT);
    ctx.lineTo(gx, padT + plotH);
    ctx.stroke();
  }

  // Subtle bid-ask band
  if (bid > 0 && ask > bid) {
    const yAsk = yOf(ask);
    const yBid = yOf(bid);
    ctx.fillStyle = isDark ? "rgba(56,189,248,0.08)" : "rgba(2,132,199,0.08)";
    ctx.fillRect(padL, yAsk, plotW, Math.max(1.5, yBid - yAsk));
  }

  // Volume histogram + candlesticks
  const bodyW = Math.max(2, Math.min(10, stepX * 0.66));
  const volBaseY = padT + plotH;
  for (let i = 0; i < n; i++) {
    const cx = padL + (i + 0.5) * stepX;
    const bull = closes[i] >= opens[i];

    // Volume bar
    const vh = Math.max(1, (volumes[i] / maxV) * volH);
    ctx.fillStyle = bull ? upVol : downVol;
    ctx.fillRect(cx - bodyW * 0.5, volBaseY - vh, bodyW, vh);

    // Candle wick
    const yH = yOf(highs[i]);
    const yL = yOf(lows[i]);
    const yO = yOf(opens[i]);
    const yC = yOf(closes[i]);
    const col = bull ? upColor : downColor;
    ctx.strokeStyle = col;
    ctx.lineWidth = 1.25;
    ctx.beginPath();
    ctx.moveTo(Math.round(cx) + 0.5, yH);
    ctx.lineTo(Math.round(cx) + 0.5, yL);
    ctx.stroke();

    // Candle body
    const top = Math.min(yO, yC);
    const bh = Math.max(1.5, Math.abs(yC - yO));
    ctx.fillStyle = col;
    ctx.fillRect(cx - bodyW * 0.5, top, bodyW, bh);
  }

  // EMA-9 overlay
  ctx.strokeStyle = emaColor;
  ctx.lineWidth = 1.4;
  ctx.beginPath();
  let ema = closes[0];
  const k = 2 / (9 + 1);
  for (let i = 0; i < n; i++) {
    ema = i === 0 ? closes[0] : closes[i] * k + ema * (1 - k);
    const cx = padL + (i + 0.5) * stepX;
    const cy = yOf(ema);
    if (i === 0) ctx.moveTo(cx, cy);
    else ctx.lineTo(cx, cy);
  }
  ctx.stroke();

  // Rolling VWAP overlay
  ctx.strokeStyle = vwapColor;
  ctx.lineWidth = 1.2;
  ctx.setLineDash([3, 3]);
  ctx.beginPath();
  let pvSum = 0;
  let vSum = 0;
  for (let i = 0; i < n; i++) {
    const tp = (highs[i] + lows[i] + closes[i]) / 3;
    const v = Math.max(1, volumes[i]);
    pvSum += tp * v;
    vSum += v;
    const cx = padL + (i + 0.5) * stepX;
    const cy = yOf(pvSum / vSum);
    if (i === 0) ctx.moveTo(cx, cy);
    else ctx.lineTo(cx, cy);
  }
  ctx.stroke();
  ctx.setLineDash([]);

  // Live price dashed line + right-axis pill
  const yLast = Math.max(padT + 8, Math.min(padT + priceH - 8, yOf(lastPrice)));
  const liveBull = closes[n - 1] >= opens[n - 1];
  const liveColor = liveBull ? upColor : downColor;
  ctx.strokeStyle = liveColor;
  ctx.lineWidth = 1;
  ctx.setLineDash([4, 3]);
  ctx.beginPath();
  ctx.moveTo(padL, Math.round(yLast) + 0.5);
  ctx.lineTo(padL + plotW, Math.round(yLast) + 0.5);
  ctx.stroke();
  ctx.setLineDash([]);

  const tagX = padL + plotW + 2;
  const tagW = padR - 4;
  const tagH = 16;
  ctx.fillStyle = liveColor;
  ctx.fillRect(tagX, yLast - tagH / 2, tagW, tagH);
  ctx.fillStyle = "#ffffff";
  ctx.font = "700 10px ui-monospace, SFMono-Regular, Menlo, monospace";
  ctx.fillText(lastPrice.toFixed(2), tagX + 4, yLast + 0.5);

  // Legend top-left
  ctx.font = "600 10px ui-sans-serif, system-ui, sans-serif";
  ctx.fillStyle = emaColor;
  ctx.fillText("EMA 9", padL + 4, padT + 7);
  ctx.fillStyle = vwapColor;
  ctx.fillText("VWAP", padL + 44, padT + 7);
}

export function drawOrderBookDepth(canvasId, bidCumSizes, askCumSizes, isDark) {
  const prep = prepareHiDpiCanvas(canvasId);
  if (!prep) return;
  const { ctx, w, h } = prep;
  const nB = bidCumSizes.length;
  const nA = askCumSizes.length;
  if (nB <= 0 || nA <= 0) return;

  const padL = 6;
  const padR = 6;
  const padT = 8;
  const padB = 14;
  const plotW = Math.max(20, w - padL - padR);
  const plotH = Math.max(16, h - padT - padB);
  const midX = padL + plotW * 0.5;
  const halfW = plotW * 0.5 - 4;
  const baseY = padT + plotH;

  ctx.fillStyle = isDark ? "#0b111c" : "#f8fafc";
  ctx.fillRect(0, 0, w, h);

  let maxCum = 1;
  for (let i = 0; i < nB; i++) if (bidCumSizes[i] > maxCum) maxCum = bidCumSizes[i];
  for (let i = 0; i < nA; i++) if (askCumSizes[i] > maxCum) maxCum = askCumSizes[i];

  // Bids (left side: level 0 closest to mid, level nB-1 furthest left)
  ctx.beginPath();
  ctx.moveTo(midX - 2, baseY);
  for (let i = 0; i < nB; i++) {
    const x = midX - 2 - (i / Math.max(1, nB - 1)) * halfW;
    const y = baseY - (bidCumSizes[i] / maxCum) * plotH;
    ctx.lineTo(x, y);
  }
  ctx.lineTo(midX - 2 - halfW, baseY);
  ctx.closePath();
  ctx.fillStyle = isDark ? "rgba(16,185,129,0.22)" : "rgba(16,185,129,0.20)";
  ctx.fill();

  ctx.beginPath();
  for (let i = 0; i < nB; i++) {
    const x = midX - 2 - (i / Math.max(1, nB - 1)) * halfW;
    const y = baseY - (bidCumSizes[i] / maxCum) * plotH;
    if (i === 0) ctx.moveTo(x, y);
    else ctx.lineTo(x, y);
  }
  ctx.strokeStyle = "#10b981";
  ctx.lineWidth = 1.6;
  ctx.stroke();

  // Asks (right side: level 0 closest to mid, level nA-1 furthest right)
  ctx.beginPath();
  ctx.moveTo(midX + 2, baseY);
  for (let i = 0; i < nA; i++) {
    const x = midX + 2 + (i / Math.max(1, nA - 1)) * halfW;
    const y = baseY - (askCumSizes[i] / maxCum) * plotH;
    ctx.lineTo(x, y);
  }
  ctx.lineTo(midX + 2 + halfW, baseY);
  ctx.closePath();
  ctx.fillStyle = isDark ? "rgba(239,68,68,0.22)" : "rgba(239,68,68,0.20)";
  ctx.fill();

  ctx.beginPath();
  for (let i = 0; i < nA; i++) {
    const x = midX + 2 + (i / Math.max(1, nA - 1)) * halfW;
    const y = baseY - (askCumSizes[i] / maxCum) * plotH;
    if (i === 0) ctx.moveTo(x, y);
    else ctx.lineTo(x, y);
  }
  ctx.strokeStyle = "#ef4444";
  ctx.lineWidth = 1.6;
  ctx.stroke();

  // Center mid-price divider + labels
  ctx.strokeStyle = isDark ? "rgba(148,163,184,0.35)" : "rgba(15,23,42,0.25)";
  ctx.lineWidth = 1;
  ctx.setLineDash([2, 2]);
  ctx.beginPath();
  ctx.moveTo(Math.round(midX) + 0.5, padT);
  ctx.lineTo(Math.round(midX) + 0.5, baseY);
  ctx.stroke();
  ctx.setLineDash([]);

  ctx.font = "600 9px ui-monospace, SFMono-Regular, Menlo, monospace";
  ctx.fillStyle = isDark ? "#64748b" : "#64748b";
  ctx.textAlign = "left";
  ctx.fillText("BIDS", padL + 2, h - 3);
  ctx.textAlign = "right";
  ctx.fillText("ASKS", w - padR - 2, h - 3);
}

// Resolve against the published (possibly fingerprinted) SDK module directory. This policy
// can only construct the single fixed, same-origin transit worker URL.
let metroPolicy, city;
export function startRushHour(names, report) {
    const url = new URL("./workers/RushHour.Engine/dispatch.mjs", import.meta.url);
    const workerUrl = globalThis.trustedTypes
        ? (metroPolicy ??= trustedTypes.createPolicy("rush-hour-worker", {
            createScriptURL: () => url.href
        })).createScriptURL("")
        : url;
    const session = { disposed: false, settings: [1000, 1000, false, false, false, 0, false] };
    city = session;
    import(new URL("rush-hour/city.mjs", document.baseURI).href).then(({ start }) => {
        if (!session.disposed) session.stop = start(workerUrl, names.split("|"), session, report);
    }).catch(error => { if (!session.disposed) report("error|" + error.message); });
    return { dispose() {
        session.disposed = true;
        session.stop?.();
        if (city === session) city = undefined;
    } };
}
export function configureRushHour(population, rate, closed, paused, follow, station, mainThread) {
    if (city) city.settings = [population, rate, closed, paused, follow, station, mainThread];
}
