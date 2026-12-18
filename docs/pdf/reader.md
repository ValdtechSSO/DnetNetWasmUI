# Dnet.Pdf reader compatibility

## Opening a damaged file

DnetPdfLab first opens a local PDF normally. On an eligible structural or display failure it can switch to **Vista parcial**. Navigate to other pages even if the current one is unavailable. The warning area lists the first twelve notices and a count of the remainder. Object IDs refer to the current graph except for structural notices, which use original IDs. **Descargar original** returns the unchanged input. Editing and derived exports are disabled.

The [managed API](../../src/Dnet.Pdf.Rendering/README.md#read-only-recovery) makes this choice explicit. The isolated path handles a bounded set of failures. It does not interpret arbitrary broken syntax or guess page order. Protected files, credentials, signatures, XFA, change history and saved revisions stay on the strict path. A partial page may lack text, clipping, images or other graphics. Even a clean result cannot certify fidelity.

| Signal | Meaning |
| --- | --- |
| `structure.rebuilt` | A damaged classic revision was rebuilt for viewing. Forms, annotations and metadata can be lost. |
| `page.omitted`, `links.skipped` | Reconstruction left out a page or a link in the page tree. |
| `stream.truncated`, `length.repaired`, `stream.corrupt` | Review the corresponding source stream. |
| `content.omitted`, `form.omitted`, `annotation.omitted` | A content stream, embedded graphic or annotation was skipped. |
| `font.substituted`, `font.omitted`, `text.unmapped`, `text.incomplete` | Text may look different or be absent. |
| `image.inline`, `image.omitted`, `image.decode` | An image could not be displayed. |
| `page.unavailable` | No reliable page image. Continue to the next page. |
| `notices.truncated` | Further diagnostics exceeded the reporting limit. |

## Reproduce the comparison

Use the [quality environment](production.md#release-checks) and run the same extended corpus as CI.

```bash
DNET_PDF_BUSINESS=true tools/e2e/pdf/run-quality.sh "$PWD/artifacts/pdf/quality-env/bin/python"
```

The [generator](../../tools/e2e/pdf/ReaderCorpus.cs) verifies the SHA-256 of each public file. It requires the expected page count and contrast on these known nonblank pages. Public files use the normal preview. Six protected forms must also reject the recovery entry point. The default local run uses four public inputs. The extended run adds seven. Dynamic XFA execution is outside the static appearance comparison.

The recovery matrix uses LF, CR and CRLF, with and without Flate compression, and single and split page streams. Each combination produces one intact control and six faults covering annotations, content streams, Form XObjects, images, fonts and a missing index and trailer. A variant must report the expected notice or none on a clean control. Its two colored marks and all other RGB pixels must match the clean Dnet control.

The [independent comparison](../../tools/e2e/pdf/check_reader.py) writes `artifacts/pdf/quality/reader.json`. Check the source hash, verdicts, reference and page scores before changing an expectation. The checker tolerates one pixel of size rounding, aligns dimensions for the full raster score and measures mean absolute RGB error divided by 255. It checks both the 72 dpi raster and a Lanczos thumbnail with a maximum side of 160 pixels. Direct thumbnail rendering introduced substantial differences in text hinting. The per-page limit is 0.10 for public files and 0.01 for variants at both resolutions. These averages can miss small local defects, so retain focused assertions for each independent failure.

## Baseline on 18 December 2026

On macOS, 95 inputs covered 351 pages. PDFium and Poppler opened the same source for 339 pages. Both rejected the 12 missing-trailer variants. The report records both rejections and uses each variant's matching complete control for those 12 visual comparisons. All 84 variants had zero measured error against their respective references. The public documents had nonzero differences. Each column below is the maximum across the pages of one file.

| Public input | Pages | PDFium 72 dpi | Poppler 72 dpi | PDFium 160 px | Poppler 160 px |
| --- | ---: | ---: | ---: | ---: | ---: |
| f1040--2023 | 2 | 0.019738 | 0.055138 | 0.007507 | 0.020699 |
| f1040s1--2023 | 2 | 0.015675 | 0.029728 | 0.004702 | 0.010495 |
| fw4--2023 | 4 | 0.038602 | 0.072415 | 0.011353 | 0.023295 |
| p1--2017 | 2 | 0.066256 | 0.067158 | 0.045829 | 0.044947 |
| f1120--2023 | 6 | 0.025548 | 0.057683 | 0.009530 | 0.021770 |
| f941--2023 | 6 | 0.020822 | 0.051312 | 0.006687 | 0.016773 |
| fw9--2018 | 6 | 0.038775 | 0.069926 | 0.009592 | 0.018812 |
| p583--2021 | 28 | 0.068869 | 0.081835 | 0.062821 | 0.066011 |
| w3c-table | 1 | 0.009258 | 0.011243 | 0.006015 | 0.006839 |
| rfc9110 | 194 | 0.025430 | 0.035172 | 0.006760 | 0.010272 |
| berkshire-2023 | 16 | 0.033757 | 0.031353 | 0.014103 | 0.012662 |

Record new causes in the [ledger](ledger.md) with a failing control, the affected operation and the observed result. Keep private inputs and edited copies outside Git. Reuse an existing case ID when a failure recurs. Keep the original thresholds and baselines visible when changing the metric.
