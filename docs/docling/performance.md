# Dnet.Docling WASM performance ledger

All six metrics below are closed. Before planning a performance change, look up its workload and metric here. A regression check leaves the entry closed. Reopen it only for a reproduced regression or an explicit decision to pursue a new target for that metric. Record the reason, target and reference revision first. Append the new result, including regressions and trade-offs, and preserve the original measurements. A failing run must never overwrite its baseline.

## Closed work

| ID | Metric and workload | Reference → fix | Change | Measured result |
| --- | --- | --- | --- | --- |
| W01 | First-page PNG time and size | `32a98ed` → `6b5a8bf` | Compress RGBA rows directly and transfer the worker output | 5.3–11.4× faster median export and 59–65% smaller PNGs |
| W02 | First-page preview memory | `32a98ed` → `6b5a8bf` | Avoid an extra managed pixel copy and reuse a cleared buffer across conversions | 26–58% lower maximum sampled managed bytes |
| W03 | First-page PDF background rendering | `32a98ed` → `6b5a8bf` | Skip redundant full masks and fill opaque backgrounds directly | PowerPoint PDF preview fell from 88.9 to 9.3 ms in Chromium and 86 to 8 ms in WebKit |
| W04 | Large TXT conversion, Markdown and word splitting | `6b5a8bf` → `d382873` | Reuse single lines, allocate the Markdown result once and keep only the current word window as scratch | 54.9% lower maximum sampled managed bytes |
| W05 | Repeated navigation within a 32-page PDF | `6b5a8bf` → `d382873` | Evict before allocating and reuse exact-size unrotated buffers in the private worker cache | 64.1–64.7% lower maximum sampled managed bytes |
| W06 | Twenty files converted to a Markdown ZIP | `6b5a8bf` → `d382873` | Write Markdown pieces into individual entries, release each document and send ZIP data to the browser in blocks up to 64 KiB | 85.1% lower maximum sampled managed bytes |

W01–W03 share a [five-input measurement](acceptance.md#wasm-rendering-and-memory). The W04–W06 changes preserved all 20 first-page pixel fingerprints and output sizes from those checks. General format compatibility remains closed at the [documented scope](acceptance.md#dnetdocling-11-candidate).

## Open work

| ID | Metric and workload | Reference | Reason | Target |
| --- | --- | --- | --- | --- |
| W07 | Managed allocation while one `PageRenderCache` renders pages with clip masks and transparency groups | `3c77831` | Every render allocates its clip masks, group layers and soft masks again, although consecutive pages of a document usually have the same size | Allocate at least 80% less beyond the returned rasters, reproduce every pixel digest, and leave direct `RenderPage` calls and W01–W06 unchanged |

W07 is a new input profile. W02 and W05 use pages without clip masks or groups and stay closed. The W07 baseline below comes from .NET 10 on the desktop, not from a browser, so it measures allocation volume and says nothing yet about sampled WASM memory.

### W07 measurements on 2026-12-17

Generated 8-page PDFs were rendered at 1,160 × 1,502 pixels on .NET 10 on the desktop, with 9 rounds per case. A default cache of 32 MiB renders each page once and two evicted pages again, returning 66.5 MiB of rasters. The table gives the managed bytes allocated beyond those rasters. All 28 pixel digests match the reference revision, also when returned and uncleared working buffers are filled with garbage.

| Pages | Reference MiB | With reuse MiB | Change |
| --- | ---: | ---: | ---: |
| Twelve clipped cells | 19.9 | 2.8 | −86% |
| Nested clips | 34.7 | 4.0 | −88% |
| Groups, blend modes and a soft mask | 167.2 | 16.9 | −90% |
| Groups nested in knockout groups, stroked text | 384.4 | 19.1 | −95% |
| Text, clips and groups | 86.1 | 10.7 | −88% |
| Text only | 2.2 | 2.2 | 0% |
| Vector strokes only | 7.3 | 7.3 | 0% |

Working buffers kept between renders are limited to the cache capacity. A cache of 13.3 MiB, which holds two of these pages, cannot keep both group layers of a page, and its change is −55% for the group pages and −76% for the knockout pages. Direct `RenderPage` calls keep nothing between pages and stay within 3% of the reference, except the knockout pages, where layers released inside one page now serve its later groups and total allocation falls from 360.7 to 200.1 MiB. Median render time changed by less than 4% in every cached case.

The DnetDocLab browser tests and the W04–W06 controls passed in Chromium and WebKit with this change, with the three digests unchanged. W07 stays open until its own pages are sampled in a browser and the W01–W03 inputs are measured again.

## Rejected changes

| Date | Change | Reference | Measured result |
| --- | --- | --- | --- |
| 2026-12-17 | Call the blend function of `OutlineRaster` and `StrokeRaster` once per run of covered pixels instead of once per pixel | `664a39b` | Pixels unchanged. On .NET 10 the 28 W07 cases took 1% less time in total, with nested clips 3–8% faster and thin vector strokes 2–8% slower. In the browser the W05 pages took 207 → 230 ms in Chromium and 190 → 202 ms in WebKit, medians of three runs. Not applied. |

| 2026-12-17 | Sort the rules of a page once in `PdfLayout.ReadGrids` instead of filtering runs and rules again for each closed frame | `61a9eb8` | Not implemented. Six generated 8-page PDFs were converted on .NET 10: prose with one 20 × 6 table per page, 48 and 192 small tables per page, a 60 × 12 grid with merged cells, 300 boxed fields per page, and text only. The filters run once per isolated ruled table, and a page spent at most 2,956 of its 4,000,000 grid work units. Reading grids took 0.03–0.2 ms per page, 5–27% of a conversion of 0.2–2.3 ms per page. The whole layout stage is 10–31% of the conversion; the rest is reading the PDF. |

The per-pixel delegate call is small next to compositing a pixel. A generic rasterizer with an inlined blend could save no more than that call, so it was not tried.

Adjacent tables in one row share their vertical extent, so they form one frame that no horizontal rule spans and never reach the per-frame filters. The page budget stops the remaining worst case.

## Scale measurements on 2026-12-13

Three alternating runs of the two AOT builds used the same generated input in fresh workers. The [machine-readable record](../../tools/e2e/docling-quality/scale-baseline.json) contains the highest managed sample across the three runs, median operation time, browser version and output fingerprint for each case. Times exclude startup, input generation, hashing, ZIP validation and download. Managed samples come from `GC.GetTotalMemory(false)` after worker operations. They exclude JavaScript, Blob storage and unused WASM linear memory, and can miss transient peaks.

| Workload | Chromium 149 managed MiB | WebKit 26.5 managed MiB | Chromium median ms | WebKit median ms |
| --- | ---: | ---: | ---: | ---: |
| W04 text | 60.72 → 27.37 | 60.72 → 27.37 | 70 → 59.9 | 83 → 90 |
| W05 pages | 60.55 → 21.77 | 60.55 → 21.39 | 214.5 → 217.4 | 196 → 192 |
| W06 batch | 49.61 → 7.41 | 49.61 → 7.41 | 123.8 → 134 | 143 → 142 |

The target for W04–W06 was managed memory. WebKit text took 7 ms longer and the Chromium batch took 10.2 ms longer. The Brotli module grew from 2,984,948 to 2,997,212 bytes. Large outputs still require space for the retained document, returned chunks and browser download. These workloads do not establish limits for every input.

## Regression controls

[DnetDocLab tests](../../samples/DnetDocLab/test.sh) run the [scale harness](../../tools/e2e/docling-quality/scale-wasm.mjs) in Chromium and WebKit. Each scenario must reproduce its digest and remain within 10% above its frozen maximum managed sample. The tolerance allows collection timing to vary. Elapsed time is recorded separately. A replay of `6b5a8bf` failed all six memory comparisons while retaining the same content. The optimized worker passed all six checks.

- **W04** uses 6,235,048 bytes of UTF-8 text in 6,144 paragraphs. It verifies the complete Markdown and fingerprints all 18,542 chunks at 64 words with eight words of overlap. Unit tests cover whitespace, overlapping windows, table separators and allocation volume.
- **W05** renders 39 views of 32 distinct pages at 1,160 × 1,500 RGBA pixels. Every revisited page must match its original digest. Public snapshots must remain unchanged after eviction.
- **W06** converts 20 deterministic 512 KiB files. An independent ZIP reader checks entry order, names, CRC and every decompressed byte. Browser tests also check non-ASCII Markdown and a protected input failure.

[Reproduction commands](../../tools/e2e/docling-quality/README.md#large-inputs-page-navigation-and-batches) write a separate report. Keep a new input profile or an explicitly approved new objective in a separate ledger entry.
