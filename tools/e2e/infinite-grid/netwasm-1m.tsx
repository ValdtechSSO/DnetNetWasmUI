import React, { useEffect } from 'react';
import { BENCH_COLUMNS, BENCH_GRID_HEIGHT, BENCH_GRID_WIDTH, BENCH_ROW_HEIGHT, generateBenchData } from '../../benchmark/data';
import { BenchAdapter, installBenchmark } from '../../benchmark/harness';
import { getBenchView } from '../../benchmark/updates';

const root = () => document.querySelector<HTMLElement>('#netwasm-grid .blg-root');
const viewport = () => root()?.querySelector<HTMLElement>('.blg-viewport') ?? null;
const cells = '.blg-center-cols-container [role="gridcell"]';
const col = (field: string) => BENCH_COLUMNS.findIndex(c => c.field === field) + 1;
const adapter: BenchAdapter = {
  grid: 'netwasm', version: process.env.NEXT_PUBLIC_NETWASM_REVISION || 'local AOT', getRoot: root, getVerticalScroller: viewport,
  getHorizontalScroller: () => root()?.querySelector<HTMLElement>('.blg-body-horizontal-scroll-viewport') ?? null,
  getBodyRect() {
    const v = viewport();
    if (!v) return null;
    const r = v.getBoundingClientRect();
    return { top: r.top + v.clientTop, left: r.left + v.clientLeft, width: v.clientWidth, height: v.clientHeight };
  },
  getRenderedColumnCells: field => Array.from(document.querySelectorAll(cells + '[aria-colindex="' + col(field) + '"]')),
  getRenderedRowCells: index => Array.from(document.querySelectorAll(cells + '[aria-rowindex="' + (index + 1) + '"]')),
  getCellRowIndex: cell => Number(cell.getAttribute('aria-rowindex')) - 1,
  getCellColumnId: cell => BENCH_COLUMNS[Number(cell.getAttribute('aria-colindex')) - 1].field,
  getCell: (i, field) => document.querySelector(cells + '[aria-colindex="' + col(field) + '"][aria-rowindex="' + (i + 1) + '"]'),
  getHeaderCell: field => root()?.querySelector('[role="columnheader"][title="' + BENCH_COLUMNS[col(field) - 1].header + '"] .blg-header-sort-button') ?? null,
};

export default function NetWasmPage() {
  useEffect(() => {
    const params = new URLSearchParams(location.search);
    const host = document.getElementById('netwasm-grid')!;
    host.style.height = (BENCH_GRID_HEIGHT + Number(params.get('extraHeight') || 0)) + 'px';
    async function prepare() {
      const moduleUrl = '/netwasm/browser/GridComparison.mjs';
      const behaviorsUrl = '/netwasm/_content/Dnet.NetWasm/assets/dnet.mjs';
      await import(/* webpackIgnore: true */ behaviorsUrl);
      const app = await (await import(/* webpackIgnore: true */ moduleUrl)).open();
      const start = performance.now();
      const rows = generateBenchData(1_000_000);
      const gen = performance.now() - start;
      const fields = BENCH_COLUMNS.map(c => c.field);
      // Transfer the upstream values without regenerating or sorting them. All fields are TSV-safe.
      for (let i = 0; i < rows.length; i += 2048) {
        const batch = rows.slice(i, i + 2048).map(row => fields.map(f => row[f]).join('\t'));
        app.append(batch.join('\n'));
      }
      const view = getBenchView(location.search);
      let mounted = false;
      installBenchmark(adapter, { view, mount() { app.mount(view, view === 'grouped' && params.get('updateMode') !== 'full'); mounted = true; }, isMounted: () => mounted,
        update(batch) { app.update(batch.map(r => [r.id, r.salary, r.bonus, r.hours, r.score].join('\t')).join('\n')); }
      }, rows, gen);
      // Validate the values actually ingested by the AOT grid against the shared JS oracle.
      const sourceChecksum = window.__bench!.getChecksum;
      window.__bench!.getChecksum = () => {
        const expected = sourceChecksum(), actual = app.checksum();
        if (actual !== expected) throw Error('AOT checksum ' + actual + ', expected ' + expected);
        return actual;
      };
      if (params.get('autoMount') !== '0') await window.__bench!.mount();
    }
    void prepare();
  }, []);
  return <><link rel="stylesheet" href="/netwasm/_content/Dnet.NetWasm/assets/dnet-styles.css"/>
    <div data-benchmark-grid="netwasm" id="netwasm-grid" style={{position:'fixed',left:0,top:0,width:BENCH_GRID_WIDTH,height:BENCH_GRID_HEIGHT}}/></>;
}
