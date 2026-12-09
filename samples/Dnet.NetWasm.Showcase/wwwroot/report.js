"use strict";

// Built strictly with DOM APIs (no innerHTML) so the page runs cleanly under the showcase CSP
// (script-src 'self' + require-trusted-types-for 'script'; trusted-types nwui).
const rows = [
  {
    cat: "scroll", status: "tie",
    metric: "Scrollbar reach",
    sub: "Last row reachable by dragging the scrollbar",
    mui: "838,860 (capped)", muiCapped: true,
    ag: "1,000,000",
    tan: "838,860 (capped)", tanCapped: true,
    inf: "1,000,000",
    dnet: "1,000,000",
    result: "Tied #1 (full 1M reach)"
  },
  {
    cat: "mount", status: "win",
    metric: "mount — first paint / settled",
    sub: "sd ±1.80 ms · scripting 180 ms",
    mui: "264 / 264 ms", ag: "563 / 666 ms", tan: "220 / 220 ms", inf: "165 / 168 ms",
    dnet: "63.4 / 63.4 ms",
    result: "#1 · 2.60× faster than Infinite"
  },
  {
    cat: "mount", status: "win",
    metric: "mount — retained JS heap",
    sub: "JS heap after GC (excludes WASM linear memory)",
    mui: "145 MB", ag: "213 MB", tan: "287 MB", inf: "89.8 MB",
    dnet: "0.46 MB",
    result: "#1 · 196× lower JS heap*"
  },
  {
    cat: "sort", status: "win",
    metric: "sort-string Asc (painted)",
    sub: "code column (1M strings) · sd ±16.1 ms",
    mui: "2,629 ms", ag: "2,221 ms", tan: "3,490 ms", inf: "1,020 ms",
    dnet: "267 ms",
    result: "#1 · 3.82× faster than Infinite"
  },
  {
    cat: "sort", status: "win",
    metric: "sort-string Desc (painted)",
    sub: "code column reverse · sd ±4.58 ms",
    mui: "2,656 ms", ag: "2,558 ms", tan: "3,359 ms", inf: "1,035 ms",
    dnet: "56.8 ms",
    result: "#1 · 18.2× faster than Infinite"
  },
  {
    cat: "sort", status: "win",
    metric: "sort-number Asc (painted)",
    sub: "salary column (1M numbers) · sd ±3.29 ms",
    mui: "1,036 ms", ag: "1,940 ms", tan: "2,524 ms", inf: "243 ms",
    dnet: "164 ms",
    result: "#1 · 1.48× faster than Infinite"
  },
  {
    cat: "sort", status: "win",
    metric: "sort-number Desc (painted)",
    sub: "salary column reverse · sd ±0.85 ms",
    mui: "1,342 ms", ag: "1,914 ms", tan: "2,470 ms", inf: "232 ms",
    dnet: "50.9 ms",
    result: "#1 · 4.57× faster than Infinite"
  },
  {
    cat: "scroll", status: "mix",
    metric: "scroll-jump — median / scripting",
    sub: "10 far jumps · worst jump 8.43 ms (vs TanStack 8.42 ms)",
    mui: "7.09 / 53.7 ms", ag: "11.9 / 93.8 ms", tan: "4.56 / 29.5 ms", inf: "13.0 / 78.4 ms",
    dnet: "7.24 / 25.4 ms",
    result: "#1 scripting · 1.79× vs Infinite"
  },
  {
    cat: "scroll", status: "mix",
    metric: "scroll-vertical — full frames / fps",
    sub: "24,000 px @ 8,000 px/s · p95 8.70 ms · 0% dropped",
    mui: "99.4% / 119", ag: "59.2% / 120", tan: "99.3% / 120", inf: "99.9% / 120",
    dnet: "98.9% / 119",
    result: "0% dropped · #1 scripting (258 ms)"
  },
  {
    cat: "scroll", status: "tie",
    metric: "correctness-vertical (blank / wrong)",
    sub: "Fast wheel scroll 20,000 px/s · 100% accurate samples",
    mui: "0% / 0%", ag: "2.30% / 0%", tan: "2.93% / 0%", inf: "0% / 23.5%",
    dnet: "0% / 0%",
    result: "Tied #1 (only 1M-reach at 100%)"
  },
  {
    cat: "scroll", status: "tie",
    metric: "visual-blank-vertical (blank frames)",
    sub: "CDP screencast · frames with blank rows: 0/571",
    mui: "0% (2/572)", ag: "0% (2/575)", tan: "0.88% (4/568)", inf: "0% (0/570)",
    dnet: "0% (0/571)",
    result: "Tied #1 (0 blank frames)"
  },
  {
    cat: "scroll", status: "mix",
    metric: "scroll-horizontal — full frames / fps",
    sub: "4 sweeps @ 4,000 px/s · p95 8.70 ms · #1 scripting (129 ms)",
    mui: "97.7% / 117", ag: "97.4% / 117", tan: "77.7% / 115", inf: "98.7% / 120",
    dnet: "59.7% (±6.19) / 120",
    result: "120 fps rAF · #1 scripting · layout 54.8 ms"
  },
  {
    cat: "scroll", status: "tie",
    metric: "correctness-horizontal (blank / wrong)",
    sub: "Cell-by-cell verification after every painted frame",
    mui: "0% / 0%", ag: "0% / 0%", tan: "0% / 0%", inf: "0% / 0%",
    dnet: "0% / 0%",
    result: "Tied #1 (100% accurate)"
  },
  {
    cat: "updates", status: "win",
    metric: "updates-low (median / worst)",
    sub: "5 batches × 1,000 rows · all tasks 87.7 ms",
    mui: "218 / 245 ms", ag: "63.3 / 65.9 ms", tan: "183 / 238 ms", inf: "147 / 165 ms",
    dnet: "16.7 / 19.5 ms",
    result: "#1 · 3.8× vs AG Grid · 8.8× vs Infinite"
  },
  {
    cat: "updates", status: "win",
    metric: "updates-low-sorted (median / worst)",
    sub: "Sorted by salary desc · all tasks 120 ms",
    mui: "867 / 907 ms", ag: "2,066 / 2,086 ms", tan: "2,197 / 2,326 ms", inf: "232 / 251 ms",
    dnet: "23.8 / 25.1 ms",
    result: "#1 · 9.8× faster than Infinite"
  },
  {
    cat: "updates", status: "win",
    metric: "updates-low-filtered (median / worst)",
    sub: "Filter salary >= 115,000 (~500k rows) · all tasks 94.1 ms",
    mui: "318 / 349 ms", ag: "129 / 134 ms", tan: "520 / 555 ms", inf: "131 / 162 ms",
    dnet: "17.7 / 21.4 ms",
    result: "#1 · 7.3× vs AG Grid · 7.4× vs Infinite"
  },
  {
    cat: "updates", status: "win",
    metric: "updates-high (lag / fps / blocking)",
    sub: "50 batches/s × 100 rows for 4 s · p95 delay 7.90 ms",
    mui: "329 ms / 7.9 / 3,024 ms", ag: "57.1 ms / 29.9 / 10.8 ms", tan: "342 ms / 5.6 / 3,098 ms", inf: "166 ms / 15.8 / 2,315 ms",
    dnet: "10.4 ms / 120 / 0 ms",
    result: "#1 overall · 120 fps · 0 ms blocking"
  },
  {
    cat: "updates", status: "win",
    metric: "updates-high-sorted (lag / fps / blocking)",
    sub: "Sorted by salary desc · p95 delay 7.20 ms",
    mui: "1,183 ms / 1.7 / 4,825 ms", ag: "2,305 ms / 0.5 / 6,067 ms", tan: "2,597 ms / 0.5 / 6,420 ms", inf: "277 ms / 8.8 / 3,197 ms",
    dnet: "11.4 ms / 119 / 0 ms",
    result: "#1 overall · 24.3× lower lag"
  },
  {
    cat: "updates", status: "win",
    metric: "updates-high-filtered (lag / fps / blocking)",
    sub: "Filter salary >= 115,000 · p95 delay 7.70 ms",
    mui: "571 ms / 4.9 / 3,711 ms", ag: "139 ms / 10.5 / 1,890 ms", tan: "967 ms / 2.2 / 4,435 ms", inf: "144 ms / 16.7 / 2,048 ms",
    dnet: "10.4 ms / 120 / 0 ms",
    result: "#1 overall · 13.9× lower lag"
  }
];

function makeCell(className, text) {
  const td = document.createElement("td");
  td.className = className;
  td.textContent = text;
  return td;
}

function renderTable(filter) {
  const tbody = document.getElementById("tbody");
  if (!tbody) return;
  tbody.replaceChildren();

  for (const r of rows) {
    if (filter !== "all" && r.cat !== filter) continue;

    const tr = document.createElement("tr");
    if (r.status === "win") tr.className = "win-row";

    const metricTd = document.createElement("td");
    metricTd.className = "left metric-cell sticky-col";
    metricTd.append(document.createTextNode(r.metric));
    const subSpan = document.createElement("span");
    subSpan.className = "metric-sub";
    subSpan.textContent = r.sub;
    metricTd.append(subSpan);
    tr.append(metricTd);

    tr.append(makeCell(r.muiCapped ? "right other-cell capped" : "right other-cell", r.mui));
    tr.append(makeCell("right other-cell", r.ag));
    tr.append(makeCell(r.tanCapped ? "right other-cell capped" : "right other-cell", r.tan));
    tr.append(makeCell("right other-cell", r.inf));
    tr.append(makeCell("right ours-cell " + r.status, r.dnet));

    const resTd = document.createElement("td");
    resTd.className = "left res-cell";
    const badge = document.createElement("span");
    badge.className = "res-badge " + r.status;
    badge.textContent = r.result;
    resTd.append(badge);
    tr.append(resTd);

    tbody.append(tr);
  }
}

function renderBars(containerId, items, maxValue) {
  const el = document.getElementById(containerId);
  if (!el) return;
  el.replaceChildren();

  for (const item of items) {
    const pct = Math.max(2, Math.min(100, (item.val / maxValue) * 100));
    const row = document.createElement("div");
    row.className = "bar-row";

    const name = document.createElement("span");
    name.className = item.ours ? "bar-name ours" : "bar-name";
    name.textContent = item.name;

    const track = document.createElement("div");
    track.className = "bar-track";
    const fill = document.createElement("div");
    fill.className = item.ours ? "bar-fill ours" : "bar-fill";
    fill.style.width = pct.toFixed(1) + "%";
    track.append(fill);

    const val = document.createElement("span");
    val.className = item.ours ? "bar-val mono tabular ours" : "bar-val mono tabular";
    val.textContent = item.label;

    row.append(name, track, val);
    el.append(row);
  }
}

renderBars("chart-mount", [
  { name: "DnetNetWasmUI", val: 63.4, label: "63.4 ms", ours: true },
  { name: "Infinite", val: 165, label: "165 ms" },
  { name: "TanStack", val: 220, label: "220 ms" },
  { name: "MUI X", val: 264, label: "264 ms" },
  { name: "AG Grid", val: 563, label: "563 ms" }
], 563);

renderBars("chart-sort", [
  { name: "DnetNetWasmUI", val: 267, label: "267 ms", ours: true },
  { name: "Infinite", val: 1020, label: "1,020 ms" },
  { name: "AG Grid", val: 2221, label: "2,221 ms" },
  { name: "MUI X", val: 2629, label: "2,629 ms" },
  { name: "TanStack", val: 3490, label: "3,490 ms" }
], 3490);

renderBars("chart-live", [
  { name: "DnetNetWasmUI", val: 119, label: "119 fps", ours: true },
  { name: "Infinite", val: 8.83, label: "8.8 fps" },
  { name: "MUI X", val: 1.74, label: "1.7 fps" },
  { name: "AG Grid", val: 0.48, label: "0.5 fps" },
  { name: "TanStack", val: 0.46, label: "0.5 fps" }
], 120);

const filters = document.getElementById("filters");
if (filters) {
  filters.addEventListener("click", (e) => {
    const btn = e.target.closest("button[data-cat]");
    if (!btn) return;
    document.querySelectorAll(".filter-btn").forEach((b) => {
      b.classList.remove("active");
      b.setAttribute("aria-selected", "false");
    });
    btn.classList.add("active");
    btn.setAttribute("aria-selected", "true");
    renderTable(btn.dataset.cat);
  });
}

const toggle = document.getElementById("themeToggle");
if (toggle) {
  toggle.addEventListener("click", () => {
    const root = document.documentElement;
    const next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
    root.setAttribute("data-theme", next);
    toggle.textContent = next === "dark" ? "☀️ Light" : "🌙 Dark";
  });
}

renderTable("all");
