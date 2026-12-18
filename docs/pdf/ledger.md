# Dnet.Pdf implementation ledger

Starting point `db5f2e1`. Existing Docling extraction, rendering, form revisions and archive evidence checks and Dnet.Image.Pdf generation are inherited. Count only new public operations here. A phase stays partial until its outstanding scope is independently checked. Reopen a passing case only with a failing fixture, a newly agreed requirement or a named metric and baseline. Record the change and outcome in this file. Keep unsupported inputs explicit.

## Forty-second pass on 18 December 2026

Base `e96c368`. CI on `main` failed in two PDF jobs after the merge. No library change.

- **Linearization.** The merged two-copy layer sample `layers-web.pdf` failed `qpdf --check-linearization` on Ubuntu's qpdf 11.9.0 (`object count mismatch for page 1: hint table = 3; computed = 2`). The second page's layer is reached from that page and from `/OCProperties`. qpdf 11.9 and 12.2 put such objects with the other document objects. [qpdf 12.4.2](https://github.com/qpdf/qpdf/releases/tag/v12.4.2) fixed that as a bug: an object is shared only when more than one page uses it. Dnet already wrote the object in the second page's section with a matching count. Moving it to the end satisfied 11.9 but failed 12.4.2, so the writer is unchanged. The PDF job now installs the pinned qpdf 12.4.2 Linux archive with its SHA-256 instead of the Ubuntu package. `run-quality.sh` refuses earlier qpdf versions. On Ubuntu 24.04 x86_64, the pinned 12.4.2 accepted the one-, two- and three-copy layer variants and `merged-web.pdf`. The full harness passed on macOS with 12.4.2.
- **Docling contract.** `DocumentPaint.AlphaIsShape` (PRO-17–22) and `PdfArchiveProof.CertificateDigest` (FORM-29–31) were public but missing from the derived 1.1 contract. Dnet.Docling has not been published. The [package check](../../tools/check-docling-package.sh) now derives the unreleased 1.1 surface as 1.0 plus all three read-only properties. `api-1.0.txt` is unchanged and the full check passed.

## Forty-first pass on 18 December 2026

Base `8ce7823`. **OPEN-08**. The first page of a 14-page Chromium/Skia PDF contained two `/ActualText` spans with U+200B. The editor could parse the document, but Chromium and WebKit both failed to open the Lab preview. The shared text reader took the bounds of an empty word list when a logical replacement survived whitespace trimming. This was a valid text case outside the damaged-resource recovery path.

- [PdfText](../../src/Dnet.Docling/PdfText.cs) keeps the replacement in reading order with a zero-area anchor at the text origin. It creates no visible word. Normal word bounds and strict editing rules are unchanged.
- [Two regression cases](../../tests/Dnet.NetWasm.UnitTests/DoclingTests.cs) failed before the fix. Both a zero-width space and a printable accessibility label now survive extraction. Neither paints additional pixels before or after a full save. Neighboring visible text retains its word geometry.
- Both browsers opened the original normally, displayed all 14 pages, rotated page one, downloaded and reopened the edited copies. qpdf and pypdf verified structure, page streams, text and rotations. PDFium and Poppler matched the original pixels at 108 dpi on all 14 pages after an unedited save and the 13 untouched pages of each browser download. The source hash stayed unchanged. No private files in Git.

Release checks passed for 698 PDF and Docling unit tests, 54 AOT Lab browser tests and the forbidden API check. The [reader corpus](reader.md) retained the same measured scores on all 351 pages of 95 inputs with unchanged tolerances.

## Fortieth pass on 18 December 2026

Base `398047e`. Reader robustness. OPEN-01 through OPEN-07 remain regression controls. The existing classic salvage engine, normal editor and previous font fixes are inherited. See [reader compatibility](reader.md) for reproduction steps, limits and the per-file baseline.

| ID | Change | Evidence and scope |
| --- | --- | --- |
| ROB-01 | [Opt-in structural preview](../../src/Dnet.Pdf.Rendering/PdfReadOnlyPreview.cs) reuses the logical page tree of a damaged classic revision. | Missing index and trailer recovered. Ambiguous revisions, protected documents, encryption and XFA stay outside automatic recovery. No physical ordering fallback. |
| ROB-02 | [Isolate resources](../../src/Dnet.Docling/PdfReader.cs) in the display reader. Bound failures, skip broken streams and annotations, and roll back incomplete embedded artwork. | Tests retain unrelated marks and identify faulty fonts, images, forms, streams and annotations. Stream and image budgets still apply. |
| ROB-03 | Render a single page independently. Distinguish unavailable pages from legitimate blanks. | Broken tokens and invalid sibling geometry do not prevent reaching valid neighbors in the tested cases. Cancellation and range checks propagate. |
| ROB-04 | Report bounded, deduplicated diagnostics with page and object IDs when known. | [Managed tests](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.ReadOnlyPreview.cs) cover resource attribution, repeated faults, blank pages, partial output and reconstruction. |
| ROB-05 | [DnetPdfLab](../../samples/DnetPdfLab/Exports.cs) switches eligible local failures to read-only navigation with an original-only download. | [Browser tests](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) in Chromium and WebKit verify warnings, unavailable page visibility, navigation, disabled edits and exact downloads. The visibility assertion caught a zero-height placeholder before release. |
| ROB-06 | Generate [84 variants](../../tools/e2e/pdf/ReaderCorpus.cs) and exercise 11 pinned public documents. | 12 clean controls and 72 faults preserved both marks and matched the expected diagnostics. Six protected public forms rejected recovery. |
| ROB-07 | Run [PDFium and Poppler comparisons](../../tools/e2e/pdf/check_reader.py) in the quality job and CI. | 351 pages within the recorded bounds. 339 direct comparisons per engine and 12 paired controls after both engines rejected missing trailers. Public maximum 72 dpi errors were 0.068869 and 0.081835 respectively. Static appearance only. |

Release checks passed on macOS. 696 PDF and Docling unit tests, 52 AOT Lab browser tests, package consumers, generated API verification, forbidden API and third-party checks, full quality run with business and Office inputs, and release evidence negative controls. Windows and Acrobat Pro remain separate checks.

Private regression run on the published Lab. Both browsers opened, edited, downloaded and reopened seven originals covering 38 pages. Four forms retained 297 widgets after text edits on nine pages. Three static documents retained the first-page rotation. qpdf and pypdf checked all 14 downloads. All seven original hashes were unchanged. Private inputs and outputs remain outside Git.

## Thirty-ninth pass on 18 December 2026

Base `e74d66a`. **OPEN-07**. The editor could parse an unsigned four-page PDF but the Lab failed to preview it in Chromium and WebKit. Three CID fonts had 47, 75 and 12 disjoint width entries in nonascending order. This was independent of the previous index and Unicode mapping cases.

- [Horizontal](../../src/Dnet.Docling/PdfFont.cs) and [vertical](../../src/Dnet.Docling/PdfType3.cs) CID metrics now sort only when entries arrive out of order. Ranges stay compressed, with at most 65,536 entries per table. Duplicate, overlapping, reversed, truncated and out-of-bounds definitions still fail.
- [Synthetic regressions](../../tests/Dnet.NetWasm.UnitTests/DoclingTests.cs) reproduced two horizontal failures and one vertical failure. The ordered and unordered inputs now agree on word boxes and vertical positions. Six malformed controls failed as expected.
- Both browsers opened all four original pages and the compatibility copy, rotated only the first page, saved and reopened the downloads. qpdf and pypdf independently verified the downloads and retained text. The compatibility copy changed only the order of the width entries and also passed the previous reader. The copy and a full save without edits matched the original page streams, extracted text and rendered pixels in PDFium and Poppler at 108 dpi. The original hash stayed unchanged. No private documents in Git.
- Release checks passed for 686 PDF and Docling unit tests, 50 AOT Lab browser tests, the PDF interoperability runner and forbidden API checks.

## Thirty-eighth pass on 18 December 2026

Base `ab7d2e9`. Six private PDFs, 34 pages. Four already passed the Lab round trip in both browsers. Two failed in both browsers. Count only the three newly reproduced causes below. OPEN-01 through OPEN-03 and FORM-01/02 remain regression controls.

| ID | Failure and change | Regression evidence |
| --- | --- | --- |
| OPEN-04 | A rewrite retained multiple obsolete indexes, including one with a backward `/Prev`. The [reader](../../src/Dnet.Docling/PdfReader.cs) now ignores that stale pointer only for an embedded index with an intact terminator and a following object, subject to the existing complete index verification of both offsets. | [Index tests](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.RewrittenIndex.cs) cover full and incremental saves, mismatched offsets, negative, forward and indirect pointers. A joined terminator with `/Prev` remains invalid. Actual revision parsing is unchanged. |
| OPEN-05 | Some simple fonts mixed one-byte keys with zero-padded keys in a generic 16-bit ToUnicode space. [PdfFont](../../src/Dnet.Docling/PdfFont.cs) consumes a byte per glyph only in that case when every source value fits a byte. | [Font tests](../../tests/Dnet.NetWasm.UnitTests/DoclingTests.cs) verify padded spaces and conflicting explicit byte keys in either order. Composite encodings and real multibyte ranges keep their prior rules. |
| OPEN-06 | Once OPEN-05 was fixed, the last page selected a composite font without Unicode mappings in a saved graphics state, then restored the previous font without showing any text. Check the mapping when decoding nonempty text. | The scoped font selection now passes. Actually displaying unmapped composite text still fails explicitly. |

Release evidence. 677 PDF and Docling unit tests, 50 AOT Lab browser tests, the PDF interoperability runner and forbidden API checks passed. Private tests used the published Lab in Chromium and WebKit. Each engine opened, edited, downloaded and reopened all six originals and both replacement copies. Four forms exposed 297 page widgets (82, 44, 31, 140), including shared fields. Edited a text control on each of nine form pages and separately tested checkboxes on each form, including one shared across two pages. For each of the two static PDFs rotated page one and verified the rotation on reopening. No claim of testing every field individually.

All six full saves without edits passed qpdf and matched the original page pixels in PDFium and Poppler at 108 dpi. pypdf confirmed the form trees, widget values, positions and appearances, including the previously documented orphan reattachment. Original SHA-256 digests stayed unchanged. Only synthetic tests are tracked.

## Thirty-seventh pass on 18 December 2026

Base `0fe5580`. OPEN-03 reproduces a separate opening failure from OPEN-01/02. A rewritten two-page form retained an obsolete cross-reference stream and joined its `endobj` to the next object number. The shared [reader](../../src/Dnet.Docling/PdfReader.cs) threw `Missing endobj.` or, with whitespace restored, stopped before reaching the current widgets. No public API changes.

- **OPEN-03**. Keep the embedded stream as an object and use the actual base trailer. Require a direct length, a generation-zero header and a complete unencrypted cross-reference stream at the declared `startxref` that confirms both exact offsets. Leave the generic tokenizer, linearized indexes and incremental revision rules alone. This does not reconstruct missing terminators or guess at ambiguous boundaries.
- [Synthetic regression](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.RewrittenIndex.cs). Both positive cases failed before the change. Both now render, save and accept incremental field updates. Eleven negative controls cover conflicting offsets, unsupported trailers, invalid headers, markers and pointers.
- Local evidence only. The original opened in the AOT Lab on Chromium and WebKit. Both navigated 31 and 13 controls, edited one and reopened the download with the edit intact. A separate unedited full save passed qpdf, preserved the 44-field tree and all widget values, geometry and appearances in pypdf. PDFium and Poppler each produced identical before/after pixels on both pages at 108 dpi. The source hash stayed unchanged. No private fixtures in Git.
- Release checks passed for 668 PDF and Docling unit tests, 50 AOT Lab browser tests, the PDF interoperability runner and forbidden API checks.

## Thirty-sixth pass on 18 December 2026

Base `06e3d2b`. The priority register ended at PRO-30 with no enumerated low-priority rows. Following pass 14, this pass assigns PRO-31 through PRO-38 to eight documented gaps in viewing, revision management, templates and document utilities. Count each new behavior once. Do not count SDK reuse as a second search engine. The previous performance budgets and comparisons remain frozen.

| ID | New behavior | Acceptance evidence and boundaries |
| --- | --- | --- |
| PRO-31 | [Page-range search](../../src/Dnet.Pdf.Rendering/PdfViewer.cs) and [virtual viewer search](../../src/Dnet.Pdf.Rendering/PdfVirtualViewer.cs) index each search once and stream selected pages with word boxes. | A phrase on the second rotated page matched the full preview. Early disposal restored a nonzero stream origin. Cancellation, range exclusions, no cross-page phrase and zero rasterizations passed. Digital text only. Search limits apply separately to input size and physical reads. |
| PRO-32 | [Aligned comparisons](../../src/Dnet.Pdf.Rendering/PdfComparison.cs) use unique text in reading order to align two versions before comparing geometry, text and pixels. | The inserted cover, changed middle page and deletion produced three changed rows out of seven. A repeated-text control still detected the one page with new artwork. Missing sides have null indices. Reordered, repeated or image-only pages can be ambiguous. Positional comparison remains available. |
| PRO-33 | [History checkpoints](../../src/Dnet.Pdf/Checkpoints.cs) retain labels, IDs, selection and redo targets across a restart. | A three-entry history after eviction restored version 3, redid version 4 and branched to ID 5. Rejected truncation, changed bytes and stricter host limits. Checkpoints include prior content and require protected host storage. |
| PRO-34 | [Shared review checkpoints](../../src/Dnet.Pdf/Checkpoints.cs) recover a consistent PDF and log and reconcile discussion notes with the saved annotations. | Reopened a closed thread after a rotation and a pre-existing note. Reply pointed to annotation 1. A viewer with the original editor name could not edit. Even with a recomputed digest, a changed comment disagreed with the PDF and was rejected. The host must authenticate checkpoints and issue new connections. The digest alone cannot verify authorship. |
| PRO-35 | [Business template style](../../src/Dnet.Pdf/BusinessTemplates.cs) adds Spanish presets, custom captions, decimal punctuation, language and page sizes across four templates. | A USD invoice in Spanish retained the existing per-line rounding and produced 2,53. US Letter placed field 14 on page two. Its value was verified through XFDF independently of the visible caption. Forms still use printable Latin-1 and fixed row spacing. |
| PRO-36 | [Web SDK](../../src/Dnet.Pdf.Web/README.md) exposes typed search and highlights in both panels. Batches of up to eight pages yield between requests and discard stale results. | [Browser cases](../../tests/Dnet.NetWasm.BrowserTests/PdfSdkTests.cs) cover read-only bounds, phrase rectangles, wrapping, keyboard activation, highlights and invalidation on a shared edit. Shows the first occurrence per matching page. Cancellation takes effect between batches. |
| PRO-37 | [XMP alternatives](../../src/Dnet.Pdf/Properties.cs) preserve translated titles and descriptions, author order and the matching default Info fields. | Incremental save retained UA-2 profile metadata. Duplicate languages and missing defaults failed atomically. [pypdf](../../tools/e2e/pdf/check_edits.py) confirmed Spanish and Greek entries, both authors and the default Info values in a compact copy. Up to 256 entries per property and 1 MiB XMP. |
| PRO-38 | [Unicode page marks](../../src/Dnet.Pdf/PageMarks.cs) share a single embedded face between diagonal watermarks and Bates numbers, using actual encoded advances. | [PDFium](../../tools/e2e/pdf/check.py) extracted Cyrillic labels 0098 through 0101 and checked the right margin after four rotations. Missing glyph and insufficient space controls left the source unchanged. Requires an embeddable static TrueType face and left-to-right text without contextual shaping. |

### Acceptance for pass 36

- [Nine new unit cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Low.cs) increased the Release PDF and Docling filters from 646 to 655 passing tests. Regenerated and checked API documentation. The forbidden API scan, third-party inventory, seven package checks and two isolated consumers passed.
- DnetPdfLab AOT passed 50/50 and the extracted SDK passed 8/8 browser cases across Chromium and WebKit. No skips. Reproduce the SDK with `tools/e2e/pdf-sdk/run.sh`. A strict TypeScript 6.0.3 consumer compiled against the packaged declarations. Local ZIP size 2,983,525 bytes, SHA-256 `ef685b3aa5d30225b23d445c57b5232417b7977775f23f741bc3daf2caa5dfd4`.
- The [extended quality run](production.md#business-documents-office-interoperability-and-comparative-rendering) included the Office and native OCR controls. The business inputs retained 239 matching compacted thumbnails. The existing ten-document comparison passed 26 checks per renderer in PDFium, Poppler and Quartz. The known blend fallback difference from pass 34 remains documented.
- Seven files and twelve pages passed the strategic checks and negative controls on macOS arm64. Source fingerprint `9e7021b18d312c1ed6e0cf2cb6fb71077c2345bf81a26c19dd21e5ffb4de22c6`. No new timestamp requests, Windows or Acrobat Pro execution or certification claim.

## Thirty-fifth pass on 18 December 2026

Base `1af588c`. PRO-23 through PRO-30 cover eight extensions. Count each behavior once. The existing first-page and WASM capacity baselines stay frozen. Use the [new regression cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Pro23To30.cs), [interop fixtures](../../tools/e2e/pdf/Program.cs) and [extended quality procedure](production.md#business-documents-office-interoperability-and-comparative-rendering) to reproduce the checks.

| ID | Added behavior | Acceptance evidence and remaining limits |
| --- | --- | --- |
| PRO-23 | [Linearization](../../src/Dnet.Pdf/Linearization.cs) keeps vacant signature widgets including inherited field types, tags and layer configurations while materializing pages in place. | Nested vacant widget reopened. qpdf accepted layered, tagged and interactive structured copies. veraPDF accepted both versions of the structured sample. Existing signatures still block rewrites. |
| PRO-24 | [SalvageDamagedPages](../../src/Dnet.Pdf/PageRecovery.cs) reports inferred stream lengths, corrupt direct Flate streams and skipped links. Existing strict salvage still rejects the same damaged fixture. | One cyclic branch, repeated page and incorrect length yielded one usable page. The other depended on corrupt data and was omitted. An embedded object boundary triggered rejection. Shared 64 MiB inflation budget. Classic single revisions only. No reconstruction of lost pixels, encrypted data or covered revisions. |
| PRO-25 | [MergeWith](../../src/Dnet.Pdf/Merge.cs) traverses nested structure and number trees, preserves language changes, combines compatible custom roles and classes and remaps page and widget parents. | English and Spanish trees with different custom maps merged. A conflicting role was refused. Two UA-2 forms shared a standard namespace and their nested fields passed structural checks. The merged file still needs title preferences and XMP. Mixed tagged and untagged sources, ID trees and conflicting custom mappings remain unsupported. |
| PRO-26 | [Recipient protection](../../src/Dnet.Pdf/CertificateProtection.cs) adds CMS key identifiers, SignForCertificates and ReviewRecipientSignatures. [Store helper](../../tools/Dnet.Pdf.Recipient/Program.cs) supports read-only review by fingerprint. | OpenSSL decrypted the new envelope and signed encrypted ranges. The verifier accepted the intact file and rejected a one-byte mutation. A software RSA provider disallowed private key export. No physical card or PIN test. Single key transport per envelope, RSA-OAEP SHA-256 and AES-256. Integrity alone does not authenticate the signer. |
| PRO-27 | [RecognizeTesseractAsync](../../src/Dnet.Pdf.Rendering/NativeOcr.cs) runs a host-installed desktop engine through bounded pipes with cancellation and per-page timeout, reusing the multilingual layer. | Tesseract 5.5.5 recovered 12/12 words in five clean synthetic phrases in English, Spanish, French, German and Italian with exact accents. Invalid codes and pre-cancellation rejected before launch. External models and executable required. This is a smoke test, with no accuracy claim for field scans. |
| PRO-28 | [Office export](../../src/Dnet.Pdf.Rendering/OfficeExport.cs) preserves per-page Word sections, estimates grid widths, carries block typeface and color into Word and PowerPoint and sizes Excel rows and columns with page orientation. | [Independent readers](../../tools/e2e/pdf/check_office.py) edited cells in all three packages. LibreOffice produced two pages for each and retained the title, 42 and literal formula text. It logged Fontconfig cache warnings. Typography and widths are estimates. Excel still omits pictures. Microsoft desktop parity was not measured. |
| PRO-29 | [AccessibleContent2](../../src/Dnet.Pdf/Structure.cs) writes positioned sections, lists, scoped and spanning cells, labeled RGB figures and interactive checkboxes. [Inspector](../../src/Dnet.Pdf/ProfileInspection.cs) follows nested elements, widgets and reading order. | Initial veraPDF findings required list numbering and widget Contents. Both are now generated. veraPDF 1.30.4 and internal review returned zero findings on the sample and its linearized copy. Negative controls remove numbering, scope, Alt and tooltip separately. Human semantics, arbitrary widgets and cross-page groups remain outside the check. |
| PRO-30 | [HTML composition](../../src/Dnet.Pdf/HtmlFlow.cs) adds compound, descendant and child selectors, important declarations, relative font sizes, numbered lists and a row-major fractional grid. | Tests check specificity against inline styles, 18 pt versus 12 pt text, the second column of a 2fr/1fr grid, a partial last row and numbering across a hidden item. Grid cells use plain text. No browser scripting, general layout engine or external resource fetching. |

### Acceptance for pass 35

- Release unit filters for PdfDocumentTests and DoclingTests increased from 638 to 646 passing cases. DnetPdfLab AOT passed 50/50 Chromium and WebKit cases with the existing fixtures, no skips. Regenerated and checked the API reference. Forbidden API and third-party checks, seven packages and two isolated consumers passed.
- The extended run enabled Office, native OCR and the seven business inputs. PDFium checked 257 visible pages and 239 matching compacted thumbnails. The ten-file comparison passed 26 checks each in PDFium, Poppler and Quartz. The known PDFium fallback blend difference in pass 34 is unchanged.
- Release evidence and negative controls passed for seven files and twelve pages on macOS arm64, source fingerprint `05c9e91f640274ede1bf198a0af5020fabd7a7e9b8ce39ad6841cd9b541dd2f8`. Windows, Acrobat Pro and external qualification remain separate. No new timestamp requests.

## Thirty-fourth pass on 18 December 2026

Base `9b8f9ae`. PRO-17–22 extend six specific behaviors. Reuse the existing pagination, paint, stream, XFA, archive and browser paths. The first-page speed and WASM capacity measurements from pass 22 remain frozen. No new performance ranking, qualification decision or desktop result.

| ID | New behavior | Acceptance evidence and boundaries |
| --- | --- | --- |
| PRO-17 | [ReflowEditedLayout](../../src/Dnet.Pdf.Rendering/LayoutRecovery.cs) edits text and individual recovered cells, keeping the table grid. Small raster images attach by geometry to either side of text independent of paint order. | [Mixed fixture](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Priorities.cs) grows one page into several, retains two opposed pictures and a detected table, changes 42 to 67 and leaves the source intact. Rejects an unknown cell. A new static document is built from detected blocks. Arbitrary vectors, forms and signatures cannot be recovered as editable flow. |
| PRO-18 | [Blend selection](../../src/Dnet.Docling/PdfReader.cs) resolves indirect entries, Compatible and exhausted arrays in graphics states and shading patterns. [Knockout compositing](../../src/Dnet.Docling.Rendering/PageRenderer.cs) respects AIS through paint, JSON and reconstruction. | [Five 40 × 40 fixtures](../../tools/e2e/pdf/check_visual.py) at 72 dpi. Before, one matched both engines. After, 5/5 matched Poppler and 4/5 matched PDFium byte for byte. For `[/Foo /Screen]` PDFium returned blue, Poppler and Dnet magenta. A separate half-alpha knockout test distinguishes green 0 from 127 in both the original and a reconstructed copy. This does not imply general pixel parity. |
| PRO-19 | [Open](../../src/Dnet.Pdf/PdfDocument.cs) permits opt-in owned copies and ordinary saves above 128 MiB. [EditLarge](../../src/Dnet.Pdf/PdfWriter.cs) adds streaming incremental and number/reference-preserving output. Metadata inspection no longer materializes attachments. | [130 MiB](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Extensions.cs) full and incremental copies each allocated under 8 MiB on the calling thread. The two-revision result reopened with an explicit 132 MiB input budget, accepted another edit and serialized. A sparse 1,025 MiB payload streamed to a counting sink in writes up to 32 KiB and page extraction succeeded. The 1,792 MiB cap leaves offset headroom. The default 128 MiB and decode, graph, signature and encryption restrictions remain. |
| PRO-20 | [Editable fragments](../../src/Dnet.Pdf/Xfa.cs) map flat widget names to indexed source intervals. Capture physical text before inserting soft wraps. A split grid cell reserves a vertical caption once. [FillHybrid](../../src/Dnet.Pdf/HybridForm.cs) accepts an explicit one-to-one binding map. | Unit checks cover simultaneous edits of the first and last fragments, unknown names, recalculation in XML and widgets, and duplicate binding refusal. [Lab tests](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) changed a middle fragment and reopened three pages as two without losing the text on either side. Use the current mapping each time. Static export produces independent widgets. Ambiguous automatic bindings stay blocked. |
| PRO-21 | [ValidateArchiveApprovals and MaintainArchive](../../src/Dnet.Pdf/ArchiveMaintenance.cs) check ordered approvals and conditionally renew through host callbacks. [Revocation](../../src/Dnet.Docling/PdfRevocation.cs) supports signed cumulative deltas and scoped indirect lists. | [OpenSSL harness](../../tools/e2e/pdf/Program.cs) exercises two approvals by the test signer, skipped refresh, forced renewal, reversed and missing names, prefix preservation and four proofs per approval. [CRL controls](../../tools/e2e/pdf/ArchiveCrlChecks.cs) cover missing bases, revocation in both input orders, hold release, permanent revocation, tampering, delegated signer and serial collision across issuers. Up to eight flat approvals before the seals. Later widgets must be invisible. Delegated CRL signers require a named distribution point and a direct, validated issuer relationship. Host schedules renewal and supplies evidence. |
| PRO-22 | [Lab strict review](../../samples/DnetPdfLab/README.md) runs ValidatePadesLta in the AOT worker after checking an independently supplied SHA-256 pin for a trusted XML report. Displays both hashes and individual proof count. | Chromium and WebKit accepted the controlled DigiCert report, rejected an incorrect hash and withheld success for the missing-root report even with its correct hash. One approval per ETSI XML comparison. The operator must authenticate the report and its policy independently. Never derive trust from the PDF or an accompanying untrusted hash. |

### Acceptance for pass 34

- Release unit filters for PdfDocumentTests and DoclingTests increased from 631 to 638 passing cases. DnetPdfLab increased from 46 to 50 passing Chromium and WebKit cases with all fixtures enabled. No skips. API regeneration and comparison, forbidden APIs, third-party integrity, seven packages and two isolated consumers passed.
- The seven business inputs produced 257 visible pages and 239 matching PDFium thumbnails after compaction. The existing ten-document comparison passed 26 checks per engine in PDFium, Poppler and Quartz. These are source-versus-copy comparisons within each engine. Only the new blend tests above directly compare the three renderers.
- Reused the three sealed synthetic archives from pass 33. Offline DSS and pyHanko accepted all three, with nine individually passing timestamps. No additional TSA requests. Same trust, ESS and qualification limits as pass 33.
- The release collector rejected forms and strategic evidence from different source snapshots. Regenerated the pair with matching source fingerprint `cbb61b09d1284e6bb5672966c97ccdfe50122e7aa66d6ff0b808f6b06cd5f25b`. The seven-file, twelve-page review, veraPDF UA-2 sample and negative controls passed on macOS arm64. Some earlier Poppler runs reported a missing default Fontconfig file. The final strategic run used the bundled configuration. Windows and licensed Pro checks remain separate.

Use the [release prerequisites](production.md#release-checks) with both Poppler commands on PATH, the matching Fontconfig configuration, OpenSSL with CMS -no_signing_time and DNET_VERAPDF. Use the [pass 33 procedure](#reproduce-the-technical-checks) for fresh reports. For the Lab set all three issuer fixture variables and DNET_PDF_LTA_REPORTS to the directory containing the three independently generated report subdirectories.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter 'FullyQualifiedName~PdfDocumentTests|FullyQualifiedName~DoclingTests'
DNET_PDF_BUSINESS=true tools/e2e/pdf/run-quality.sh "$PWD/artifacts/pdf/quality-env/bin/python"
samples/DnetPdfLab/test.sh
tools/check-pdf-packages.sh
```

## Thirty-third pass on 18 December 2026

Base `892a12e`. FORM-29 desktop validation stays separate. FORM-30 and FORM-31 remain the regression baseline. New failures came from intact groups taller than the sheet, noncanonical certificate ordering and individual timestamp status. The previous signatures and test roots remain unchanged.

| ID | Change | Evidence and remaining scope |
| --- | --- | --- |
| FORM-32 | [XFA flow](../../src/Dnet.Docling/PdfXfa.cs) measures each intact occurrence and propagates the tallest required extent across parallel columns. [PDF import](../../src/Dnet.Pdf/Xfa.cs) preserves per-page media boxes. | Four new failing examples reproduced before implementation. [Unit coverage](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.FormInterpreter.cs) includes a nine-field grid, both keep modes, 140/233/140 pt after editing, dynamic save and shrink, and repeated parallel groups at 150/150/120 pt. [Chromium and WebKit](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) edit, save and reopen at 240 × 190 pt with the following page still 240 × 140 pt. Mixed sheet sizes are intentional. Over 14,400 pt or an internal forced break remains unsupported. |
| FORM-33 | [Timestamp writer](../../src/Dnet.Pdf/LongTermSignatures.cs) orders the unsigned CMS certificate SET according to DER. [Reader](../../src/Dnet.Docling/PdfCms.cs) records order without rewriting old files. | Fresh samples from all three providers initially differed from independent DER re-encoding. The nine final CMS objects match byte for byte. Historical renewal and RSA-PSS samples still pass the original archive policy. Both now fail strict comparison before invoking the host. See [RFC 5652 §5](https://www.rfc-editor.org/rfc/rfc5652.html#section-5). |
| FORM-34 | [ValidatePadesLta](../../src/Dnet.Pdf/PadesLta.cs) binds the managed archive policy to independent ETSI TS 119 102-2 v1.4.1 XML. [Negative controls](../../tools/e2e/pdf/PadesChecks.cs) check the process, approval, byte range, timestamp references, individual status, digests and XML structure. | One approval, one signature timestamp and one or more document timestamps. 3/3 positive reports accepted and 36/36 negative controls rejected across three providers. The host must authenticate the validator, enforce schema and use the exact PDF and intended policy. Reports in this test are unsigned. |
| FORM-35 | [Offline runner](../../tools/e2e/pdf/check_pades.py) checks selected [EN 319 142-1 V1.3.1 table 1](https://www.etsi.org/deliver/etsi_en/319100_319199/31914201/01.03.01_60/en_31914201v010301p.pdf#page=22) requirements for this generator, historical DSS stores, pyHanko and [DSS archival reports](../../tools/e2e/docling-quality/dss/PdfArchiveEvidence.java). | Technical test completed. External conformity assessment remains open. No EU trusted list, qualified signing identity, external checker run or certification. [ETSI's checker](https://portal.etsi.org/Services/Centre-for-Testing-Interoperability/CTITools) requires registration. No account requested or PDF uploaded. |

Release results went from 624 to 631 passing PDF and Docling unit cases and from 44 to 46 passing DnetPdfLab cases across Chromium and WebKit. Zero skips with real fixtures enabled. Regenerated and checked API reference. Forbidden API and third-party checks passed, as did clean builds for all seven packages and both isolated consumers.

### Archive evidence, 18 December 2026

Each synthetic approval has a signature timestamp, a first archive seal and a renewal. OpenSSL checked the live RFC 3161 replies and qpdf checked the output. The [live harness](../../tools/e2e/pdf/Program.cs) sends SHA-256 imprints and nonces to fixed endpoints. Only GlobalSign needed an additional request for public TSA certificate status. Its July CRL predated the October leaf certificate. DSS accepted the approval but marked all three timestamps indeterminate. Adding the OpenSSL-verified OCSP response before sealing resolved those three failures without changing policy.

| TSA | Last seal UTC | DSS 6.5.1 format and indication | Individual timestamps | pyHanko 0.38.2 |
| --- | --- | --- | --- | --- |
| DigiCert | 07:41:50 | PAdES-BASELINE-LTA TOTAL_PASSED | 3/3 | AdES-LTA OK |
| GlobalSign | 07:46:57 | PAdES-BASELINE-LTA TOTAL_PASSED | 3/3 | AdES-LTA OK |
| Sectigo | 07:41:52 | PAdES-BASELINE-LTA TOTAL_PASSED | 3/3 | AdES-LTA OK |

The independent engines rejected changed content with `HASH_FAILURE`. Removing the TSA root left all three overall DSS indications at `TOTAL_PASSED` with **zero** passing timestamps. The combined check rejects those results. Sectigo still fails the optional SHA-2-only ESS identifier policy from FORM-31. The synthetic signer lacks AIA and revocation access metadata (`BBB_XCV_AIA_PRES_ANS`, `BBB_XCV_REVOC_PRES_ANS`). All three qualification results are N/A with `QUAL_CERT_TRUSTED_LIST_REACHED_ANS`. The test roots are explicit local trust inputs, never system roots. These results apply to the validation times in the manifest.

### Reproduce the technical checks

Use the prerequisites from passes 31 and 32, a JDK (tested with 25), Maven, and a Python environment with pyHanko 0.38.2. Set all three pinned root paths, `DNET_DIGICERT_G4`, `DNET_SECTIGO_USERTRUST`, `DNET_GLOBALSIGN_R6`, and the absolute `DNET_PYHANKO` executable. The first run requests fresh proof for synthetic data. Maven resolves the existing pinned dependencies. The final step runs offline and publishes to a new directory only after every check succeeds.

```sh
export DNET_PDF_EDIT_SAMPLES="$(mktemp -d)"
dotnet run --project tools/e2e/pdf -c Release
mvn -B -f tools/e2e/docling-quality/dss/pom.xml org.apache.maven.plugins:maven-dependency-plugin:3.8.1:build-classpath -Dmdep.outputFile="$DNET_PDF_EDIT_SAMPLES/classpath"
"$DNET_PYHANKO" tools/e2e/pdf/check_pades.py "$DNET_PDF_EDIT_SAMPLES" "$DNET_PDF_EDIT_SAMPLES/reports" --classpath "$DNET_PDF_EDIT_SAMPLES/classpath"
```

Keep `manifest.json`, the three issuer directories and the policy together. The manifest includes validation times, warnings and SHA-256 hashes. The local signer certificates expire after a day. Use fresh fixtures for current-time review. Never install a fixture root.

## Thirty-second pass on 18 December 2026

Base `1342db9`. FORM-26–28 remain the baseline. This pass adds a separate desktop host, nested table-cell layout and two additional timestamp chains. No printer access, changes to viewer security settings or network access from the browser.

| ID | Change | Evidence and remaining scope |
| --- | --- | --- |
| FORM-29 | [Native Acrobat host](../../tools/e2e/pdf/NativeAcrobat.cs) and [desktop drivers](../../tools/e2e/pdf/native-acrobat.js) for [Apple events](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/interapp/IAC_API_AppleEvtObjects.html) and [Windows OLE](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/interapp/IAC_API_OLE_Objects.html). Edit and recalculate text fields in a reviewed local copy, save and independently reopen. A synthetic approval also checks open-event state, viewer edition, platform, version and flattened appearance. | 10/10 [driver contract tests](../../tools/e2e/pdf/native-acrobat.test.mjs) with simulated applications. The CLI refused duplicate updates, protected controls and a signed PDF before launch. The macOS script compiled, but the actual launch returned application unavailable (-2700). Cross-published the Windows x64 kit and verified its archive and SHA-256. **Partial** pending a licensed desktop run on each platform. The manual button check stays separate. See [desktop instructions](../../tools/e2e/pdf/desktop.md). |
| FORM-30 | [XFA nested rows](../../src/Dnet.Docling/PdfXfa.cs) stage cells independently, merge matching continuation pages and place the following row below the longest column. Repeated intact vertical groups move as units. Automatic subform columns share remaining space. | Three failing import cases reproduced before the change. Four [new cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.FormInterpreter.cs) pass, including both directions, an inner grid, exact widget rectangles, intact groups, three to four pages after edits, dynamic save and reopen, and shrinking back to three. Oversized intact groups cannot fit. Split multiline fragments remain static in AcroForm output. |
| FORM-31 | [CMS](../../src/Dnet.Docling/PdfCms.cs) checks legacy ESSCertID for RFC 3161 and publishes the effective identifier digest on each proof. Bind listed intermediates by hash, issuer and serial and require the matching ordered path in platform and managed trust checks. The SHA-2 signature and imprint requirements remain. | Sectigo initially failed with `unverified-document-timestamp`. Its signed list identifies two intermediates. Rechecking the DigiCert fixture exposed a dual-attribute case in both browsers. Both identifier versions must match the same signer. A SHA-2-only identifier policy accepts GlobalSign and DigiCert and withholds approval for Sectigo. No general SHA-1 signature support. See [RFC 5816](https://www.rfc-editor.org/rfc/rfc5816.html). |

Release results increased from 620 to 624 passing unit cases and from 40 to 44 passing Lab cases across Chromium and WebKit. No skips in the fixture-enabled run. The API reference, forbidden API, third-party and seven package checks passed, including both isolated consumers. Repeat the desktop contracts with `node --test tools/e2e/pdf/native-acrobat.test.mjs`.

### Additional timestamp authorities

The [harness](../../tools/e2e/pdf/Program.cs) generated separate synthetic approvals and sent three RFC 3161 requests per archive to [Sectigo](https://www.sectigo.com/resource-library/time-stamping-server) and [GlobalSign](https://support.globalsign.com/digital-certificates/digital-certificate-installation/timestamping-microsoft-windows). The HTTP requests contained SHA-256 imprints and nonces. The harness retrieved signed CRLs from fixed addresses. No PDF, signing key or personal document left the machine. The independently supplied roots were extracted from the local trust bundle and pinned. OpenSSL verified the replies, qpdf checked the files and Dnet.Pdf verified four proofs per archive. Local-only pyHanko with mandatory CRLs returned `AdES-LTA OK` and rejected the edited copies with `HASH_FAILURE`. This is interoperability evidence for the tested chains and dates. It does not certify regulatory compliance.

| Provider | Required profile for this fixture | Latest archive seal (UTC) | Browser result |
| --- | --- | --- | --- |
| DigiCert (reused FORM-28) | Trusted Root G4, ESSCertID and ESSCertIDv2 | 2026-12-18 07:09:00 | Both passed |
| GlobalSign | Root R6, cross-signed Timestamping Root R45, ESSCertIDv2 | 2026-12-18 07:18:52 | Both passed |
| Sectigo | USERTrust RSA Certification Authority, cross-signed Time Stamping Root R46, ESSCertID | 2026-12-18 07:19:52 | Both passed |

Each optional issuer variable enables live requests for that provider only. Use the same prerequisites as pass 31. The timestamp paths and CRL names may change upon issuer rotation. Use fresh test roots and evidence for current-time checks. The generated signer roots expire after one day. Keep them out of system trust stores.

```sh
export DNET_SECTIGO_USERTRUST=/absolute/path/to/usertrust-rsa.der
export DNET_GLOBALSIGN_R6=/absolute/path/to/globalsign-r6.der
export DNET_PYHANKO=/absolute/path/to/python-with-pyhanko
export DNET_PDF_EDIT_SAMPLES="$(mktemp -d)"
dotnet run --project tools/e2e/pdf -c Release
export DNET_SECTIGO_FIXTURES="$DNET_PDF_EDIT_SAMPLES"
export DNET_GLOBALSIGN_FIXTURES="$DNET_PDF_EDIT_SAMPLES"
dotnet run --project tools/e2e/pdf -c Release -- --verify-tsa sectigo "$DNET_SECTIGO_FIXTURES"
dotnet run --project tools/e2e/pdf -c Release -- --verify-tsa globalsign "$DNET_GLOBALSIGN_FIXTURES"
samples/DnetPdfLab/test.sh
```

The `--verify-tsa` checks are offline and include missing trust, modified content and a strict ESS identifier policy. For all 44 Lab cases also supply `DNET_DIGICERT_FIXTURES` from pass 31 and the OCR assets. Only the two public roots and the renewed PDF per issuer are needed for offline review.

## Thirty-first pass on 18 December 2026

Base `53e6bc5`. Keep FORM-22–25 as the baseline. This pass reuses the Acrobat command executor, XFA grid and RFC 3161 reader. It adds a managed route to review actions, measurement and page fragments for tables, and an independent live timestamp check.

| ID | Change | Evidence and remaining scope |
| --- | --- | --- |
| FORM-26 | [Managed Acrobat actions](../../src/Dnet.Pdf.Jint/PdfAcrobatInterpreter.cs) share definitions across host-selected events. Review source before evaluation and authorize the resulting proposals separately. The [Lab](../../samples/DnetPdfLab/README.md) previews save, page extraction, print and XFDF commands and downloads authorized results as a bounded ZIP. | Six managed cases cover repeated events, host helper bindings, refusal, cancellation and prohibited actions. Both browsers checked the archive contents. Printing produces a static PDF. No direct filesystem, printer or network privileges. Desktop Acrobat Pro was unavailable for comparison. |
| FORM-27 | [XFA tables](../../src/Dnet.Docling/PdfXfa.cs) measure automatic or omitted column widths across repeated rows after edits and calculations. Grow rows together and continue parallel multiline cells on later pages. | [Three cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.FormInterpreter.cs) check shared widths, sibling positions, 14 and 8 lines across three pages, dynamic data preservation and a return to one page with four widgets after shortening. Split text becomes static in the AcroForm conversion. Adjacent controls remain editable. Nested overflow, vertical captions on split cells and intact rows that cannot fit remain unsupported. |
| FORM-28 | [Archive trust](../../src/Dnet.Docling/PdfArchiveTrust.cs) restricts timestamp-only intermediates to timestamp paths and maintains the critical, exclusive EKU check on TSA leaves. [CRL scope](../../src/Dnet.Docling/PdfRevocation.cs) matches direct, all-reasons issuing distribution point URIs exactly against the certificate in managed and platform checks. | Both browsers refused to establish coverage from an unrelated same-issuer CRL. Indirect, delta, type- and reason-limited CRLs remain unsupported. No fetching from certificate URLs. See [RFC 5280 §6.3.3](https://www.rfc-editor.org/rfc/rfc5280.html#section-6.3.3) and [RFC 3161](https://www.rfc-editor.org/rfc/rfc3161.html). |

Release results increased from 611 to 620 passing PDF and Docling unit cases and from 36 to 40 passing Lab cases across Chromium and WebKit, with zero skips on the fixture-enabled run. Generated API, forbidden API, third-party and package checks passed, including both isolated consumers.

### Live timestamp evidence

The [integration harness](../../tools/e2e/pdf/Program.cs) used a temporary local signer and three real DigiCert timestamps. OpenSSL verified the replies. Dnet.Pdf verified four proofs including the approval, its timestamp and two document timestamps. Renewal preserved the earlier revision byte for byte. The latest seal was issued at `2026-12-18T07:09:00Z`. [Offline pyHanko](../../tools/e2e/pdf/check_lta.py) with required CRLs returned `AdES-LTA OK` and rejected a modified page with `HASH_FAILURE`. Both browsers reported indeterminate trust without the TSA root and verified the archive with both roots. This exercise covers one issuer chain and a synthetic approval. It does not certify regulatory compliance.

From the repository root, use a fresh directory, an independently trusted DigiCert Trusted Root G4 DER file, OpenSSL with CMS `-no_signing_time`, curl, qpdf and Python with pyHanko (tested with 0.38.2). Only setting `DNET_DIGICERT_G4` enables the live check. It pins the root by SHA-256, retrieves two public CRLs and posts RFC 3161 requests containing SHA-256 imprints and nonces to the [DigiCert endpoint](https://knowledge.digicert.com/general-information/rfc3161-compliant-time-stamp-authority-server) over HTTP. The PDF stays local. The intermediate and CRL names are specific to this chain. Regenerate the fixture for current-time checks when certificates or CRLs expire.

```sh
export DNET_DIGICERT_G4=/absolute/path/to/independently-trusted-g4.der
export DNET_PYHANKO=/absolute/path/to/python-with-pyhanko
export DNET_PDF_EDIT_SAMPLES="$(mktemp -d)"
dotnet run --project tools/e2e/pdf -c Release
DNET_DIGICERT_FIXTURES="$DNET_PDF_EDIT_SAMPLES" samples/DnetPdfLab/test.sh
```

The two optional browser cases read the fixture offline. The Lab does not contact the TSA. Keep the synthetic signer root local to this test.

## Thirtieth pass on 18 December 2026

Base `de957eb`. Keep FORM-18–21 as the baseline. This pass targets six NW1019 diagnostics, the failed Jint built-ins, XFA grid and property events, and direct RFC 3161 replies during archive renewal. No changes to recipient keys or the default calculation path.

| ID | Change | Evidence and remaining scope |
| --- | --- | --- |
| FORM-22 | [Advanced script worker](../../samples/DnetPdfLab/Scripts/PdfScripts.csproj) runs the same managed interpreter as desktop .NET in a separate, untrimmed browser-wasm runtime. The editor remains NetWasm AOT. Removed the custom Map and Math replacements. | Release publish went from six NW1019 warnings to zero with no warning suppression. The [browser fixture](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) uses Map, Set, spread, for-of, JSON, Math.hypot and Math.log2 and saves [7,5,3]. It checks that System and fetch are absent and that the initial editor does not request the optional runtime. The previous WASM module was 12,714,281 bytes. The entire new optional framework directory is 28,951,643 uncompressed bytes, including support files. This is a compatibility trade-off. Trimming Jint produced metadata errors. No promise of universal JavaScript support or safe execution of hostile input. |
| FORM-23 | [XFA layout](../../src/Dnet.Docling/PdfXfa.cs) supports right-to-left flow, shared table columns, explicit and measured widths, spans and repeated fixed-height rows moving together across pages. | [Unit fixtures](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.FormInterpreter.cs) verify five widget rectangles, page counts, a row crossing the page boundary and rejection of an invalid span. Up to 128 declared columns. Automatic widths need an explicitly sized single cell. Fully automatic intrinsic sizing and arbitrary overflow within a cell remain outside the grid. See [XFA 3.3, chapter 8](https://pdfa.org/norm-refs/XFA-3_3.pdf#page=329). |
| FORM-24 | [Reviewed XFA events](../../src/Dnet.Pdf/xfa-worker.mjs) evaluate local presence, access and mandatory assignments after calculations. Reflect the resulting state in reflow and exported field flags. | The subform toggled with the input value. The static view retained read-only and required controls. Protected edits and empty required values were refused. Both browsers evaluated a visibility rule reading the calculated JSON result. One property per handler, with the assignment first. No cross-field writes or privileged viewer automation. |
| FORM-25 | [Long-term signatures](../../src/Dnet.Pdf/LongTermSignatures.cs) accept successful [RFC 3161 responses](https://www.rfc-editor.org/rfc/rfc3161.html#section-2.4.2) or raw tokens for signature timestamps and verified archive seals. Reuse identical unfiltered DSS entries by category. | Five negative response cases and a duplicate evidence case passed. The [OpenSSL fixture](../../tools/e2e/pdf/Program.cs) uses a full reply for signing and renewal and a raw token for the first seal. Repeating the evidence yielded the same renewal imprint as omitting it. In a separate Lab run both browsers produced two seals with complete replies. OpenSSL and qpdf checked the output. Offline pyHanko accepted AdES-LTA and rejected altered page geometry with HASH_FAILURE. Local disposable TSA and explicit trust root only. No live TSA, automated trust maintenance or regulatory certification. |

Release totals increased from 603 to 611 passing PDF and Docling unit cases and from 34 to 36 passing Lab cases across Chromium and WebKit, with no skips. Generated API, forbidden API, third-party and seven package checks passed, including both isolated consumers. Repeat with `samples/DnetPdfLab/test.sh`, the unit command in pass 28 and `tools/check-pdf-packages.sh`. The independent browser timestamp run used temporary fixtures outside the automated suite.

## Twenty-ninth pass on 18 December 2026

Base `faf5cbb`. FORM-14–17 remain the baseline. This pass reuses the script jobs, field facade, XFA writer, archive verifier and recipient handler. The existing managed calculation path stays available without Jint.

| ID | Change | Evidence and remaining scope |
| --- | --- | --- |
| FORM-18 | [Optional managed ECMAScript](../../src/Dnet.Pdf.Jint/README.md) with Jint 4.18.2 and Acornima 1.9.1. Authorize the source, target and activity for each action. The Lab loads a separate 12,714,281-byte uncompressed WASM module on demand and terminates the worker after five seconds per approved action. | The order form saved 1506.00 and displayed $1,506.00. Browser array calculations returned 18. Denial, cancellation, rejected input, CLR access, network calls and string compilation blocked completion. Use only reviewed code. No privileged Acrobat host. The AOT build reports six NW1019 warnings in Jint interop code. Native Map, Set, JSON, for-of and full Math support remain limited in this worker. |
| FORM-19 | [Separate XFA template and datasets](../../src/Dnet.Pdf/XfaScripts.cs) with indexed edits, repeated rows and dependency replay. Preserve dynamic data or export an independent static form. | Repeated rows summed to 9. A forward reference recalculated to 10 after resolving its dependency. A separate XDP case stored 36 in both dynamic XML and static output. Ambiguous hybrid mappings and proprietary layout automation remain outside this path. |
| FORM-20 | [Signature and document timestamp requests](../../samples/DnetPdfLab/README.md) for a CAdES approval, attachment of a verified signature timestamp, DSS evidence and incremental archive renewal. | Chromium and WebKit produced two successive document seals with a disposable OpenSSL TSA. OpenSSL checked the signature and timestamps. qpdf checked the PDF. Offline pyHanko 0.38.2 accepted AdES-LTA with the test root and CRL and rejected a changed page box with HASH_FAILURE. These independent checks used disposable fixtures outside the automated suite. Requires an external TSA and appropriate trust and revocation material. No qualified-service or universal conformance claim. |
| FORM-21 | [PFX/P12 recipient opening](../../src/Dnet.Pdf/CertificateProtection.cs) and an [OS key provider CLI](../../tools/Dnet.Pdf.Recipient/Program.cs) for non-exportable RSA keys. Select by SHA-256 certificate fingerprint in CurrentUser/My. The CLI writes a new AES-256 password-protected copy. | Browser PFX round trip and CLI output checked with synthetic credentials. qpdf confirmed AESv3. A software provider denied private key export. Wrong passwords, unrelated keys and restricted access were rejected. A physical smart card remains untested. Requires provider support for RSA-OAEP SHA-256 and OS-managed authentication. No direct browser access to the card. |

Release results increased from 595 to 603 passing PDF and Docling [unit cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.FormInterpreter.cs) and from 32 to 34 passing [browser cases](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) across Chromium and WebKit, with no skips. The first browser run found an ambiguous search selector after adding timestamp panels. Selecting the search panel by name restored both cases without changing editor behavior. Seven packages and two isolated consumers passed `tools/check-pdf-packages.sh`. Generated API, forbidden API and third-party checks passed. Repeat the suites with the commands recorded in pass 28.

## Twenty-eighth pass on 18 December 2026

Base `f51f6f0`. Keep FORM-10–13 as the baseline. This pass extends the existing interpreter, dataset writer, signature slots, archive verifier and recipient handler. No new public .NET API or third-party dependency.

| ID | Change | Evidence and remaining scope |
| --- | --- | --- |
| FORM-14 | [Managed calculations](../../src/Dnet.Docling/PdfCalculationScript.cs) support top-level helpers with one return expression, isolated parameters, calls to earlier helpers and literal string replacement. | [Unit cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Reconstruction.cs) recalculated 51.50 to 76.50 after saving and reopening. The browser evaluated a helper in AcroForm calculation order. Recursion, host calls, duplicate parameters, wrong arity and side effects in helpers were rejected. Up to 16 helpers and eight arguments each share the work and depth limits. General ECMAScript remains outside the interpreter. |
| FORM-15 | [Hybrid XFA](../../src/Dnet.Pdf/HybridForm.cs) resolves qualified template and bound dataset paths, including mixed indexed names. Save calculated XML leaves without a matching AcroForm control. | Editing `invoice[0].units` to 9 wrote 45 to the visible amount and 4.5 to the XML-only tax. The saved form reopened with 45. Two controls for one bound leaf stayed read-only. Missing input controls, ambiguous repeated steps and conflicting values still block editing. |
| FORM-16 | [CAdES preparation and PAdES evidence review](../../samples/DnetPdfLab/Exports.cs) for a named approval. Verify certificate binding, reject CMS signingTime in CAdES mode and check an included signature timestamp. Support separate signer and timestamp roots. | OpenSSL verified the browser's signed ranges and CAdES certificate binding. qpdf checked the signed PDF. Chromium and WebKit verified the generated archive with a signature timestamp and two document seals. A missing document seal and an unrelated TSA root gave indeterminate results. A TSA-only root did not authorize a signer. The Lab assumes the selected roots cover the entire history. No archive renewal in the Lab or PAdES-LTA certification. |
| FORM-17 | [Recipient encryption](../../src/Dnet.Pdf/CertificateProtection.cs) in the Lab using Adobe.PubSec s5, AES-256 and one RSA-OAEP SHA-256 envelope per recipient. | Two synthetic recipients shared a permissions preset. A restricted copy and a mismatched private key were refused. The second recipient edited a field, re-encrypted and reopened it. OpenSSL independently decrypted the 24-byte CMS payload and confirmed permissions `-1`. Up to 32 RSA DER certificates. Opening requires full access and an unencrypted PKCS#8 DER key in a trusted local browser. Other CMS profiles, PFX and signed encrypted PDFs remain unsupported. |

Release results increased from 589 to 595 PDF and Docling unit tests and from 26 to 32 [AOT browser cases](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs). All passed on this checkout. Forbidden API and third-party checks passed. Repeat with `samples/DnetPdfLab/test.sh` and `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter 'FullyQualifiedName~PdfDocumentTests|FullyQualifiedName~DoclingTests'`. The additional OpenSSL, qpdf and two-seal checks used disposable fixtures outside the automated suite. See the [Lab guide](../../samples/DnetPdfLab/README.md#interactive-forms) for input formats, key handling and verification limits.

## Twenty-seventh pass on 18 December 2026

Base `2735805`. FORM-06–09 remain the baseline. This pass adds four capabilities to the Lab. It reuses the C# parser, widget writer, dynamic dataset writer, offline archive trust and Standard password handler. No new public .NET API or dependencies.

| ID | Change | Evidence and scope |
| --- | --- | --- |
| FORM-10 | [Managed form rules](../../src/Dnet.Docling/PdfCalculationScript.cs) evaluate commit-time range checks and `event.rc`, string searches and slices, and number and percentage displays. [Stage display text](../../src/Dnet.Pdf/InteractiveRules.cs) separately from field values. | Invalid amounts and rates blocked the batch without losing drafts. Saved appearances contained `$1,234.50` and `25.0%`. The inputs reopened as `1234.5` and `0.25`. Field rules stay opt-in. The interpreter does not run arbitrary JavaScript or keystroke handlers. |
| FORM-11 | [Synchronize hybrid forms](../../src/Dnet.Pdf/HybridForm.cs) with [validated XFA data](../../src/Dnet.Docling/PdfXfaWriter.cs). Add XDP import and indexed single-node references. | A fixed 300 × 300 page retained its geometry and stored the calculated 45 in the AcroForm and XML. An incompletely mapped hybrid stayed read-only. An XDP packet saved as an interactive PDF recalculated to 16. [Unit cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Reconstruction.cs) exercise indexed and relative lookups, cycles and wildcards. |
| FORM-12 | [Offline certificate review](../../src/Dnet.Pdf/SignatureReview.cs) uses a user-selected DER or PEM RSA CA, embedded DSS and up to 16 optional DER CRLs or OCSP responses. Show root and signer fingerprints separately from signed byte coverage. | Generated certificates exercised an unrelated root, a matching root without revocation evidence, a current signed CRL, revocation and conflicting lists. Revocation took priority. No online lookup, OS trust decision, qualified identity or PAdES certification. |
| FORM-13 | [Open and download password-protected PDFs](../../samples/DnetPdfLab/Exports.cs) in the worker. Use AES-256 R6 output, separate opening and owner credentials, and view, fill or unrestricted permissions. Require new credentials to download a decrypted edit. | A restricted opening password could not authorize edits. Owner access enabled editing and re-encryption. The unrestricted password reopened the revised value. qpdf checked AESv3 and the fill-only permission word `-3136`, decrypted the download and checked its syntax. The Lab reopened qpdf-generated R4, R5 and R6 fixtures. Encrypted signed documents and private recipient keys remain outside this workflow. |

All 26 Release AOT [browser tests](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) and 589 PDF and Docling unit tests passed. The browser cases use ephemeral keys and synthetic documents. Chromium and WebKit opened the qpdf fixtures. Forbidden API and third-party checks passed. Run `samples/DnetPdfLab/test.sh` and `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter 'FullyQualifiedName~PdfDocumentTests|FullyQualifiedName~DoclingTests'`. The [Lab guide](../../samples/DnetPdfLab/README.md#interactive-forms) describes the working copy, credentials, permissions and unsupported operations.

## Twenty-sixth pass on 18 December 2026

Base `df35f54`. This pass extends the existing Lab editor and managed rule interpreter. It keeps FORM-01 through FORM-05, the reference repair, appearance writer and performance thresholds as baselines. No new public library API.

| ID | Change | Evidence |
| --- | --- | --- |
| FORM-06 | [Protect field edits](../../src/Dnet.Pdf/InteractiveForm.cs) in the C# session and the page and panel controls. Respect inherited locks and allow masked password replacement. | Browser tests check a locked field, an empty password input before and after the edit, the replacement in the saved value, retention of the password flag and removal of the prior test value. Masking provides no encryption. |
| FORM-07 | [Prepare and check a detached CMS](../../src/Dnet.Pdf/InteractiveRules.cs) for a visible empty signature field using the existing signature writer. Open signed documents read-only and report available integrity and coverage results. | Both browsers rejected a signature for different content, accepted a matching test certificate, preserved the exact signed bytes and detected an altered signed file. OpenSSL independently signed the payload and verified the CMS extracted from the Lab download. qpdf accepted the synthetic signed copy. Certificate trust, revocation and countersigning remain outside this workflow. |
| FORM-08 | [Bind dynamic XFA](../../samples/DnetPdfLab/Exports.cs) to the current session by indexed field paths. Keep the rendered view separate from the downloadable packet revision. | Changing a quantity from 2 to 7 produced 35, retained the input byte prefix and reopened with both values. A hybrid fixture stayed read-only and downloaded byte-for-byte unchanged. |
| FORM-09 | [Reuse the bounded C# scalar interpreter](../../src/Dnet.Docling/PdfCalculationScript.cs) for opt-in AcroForm calculations. Stage results in calculation order and recognize two reviewed formatters by source digest. | Ordered price and sum calculations returned 15 and survived reopening. An unsupported host call aborted the batch with drafts intact. The private form contained five distinct fields with recognized formats and no active calculation targets. Both browsers formatted a 14-digit parcel identifier and a 10-digit phone number, saved and reopened the copies. qpdf, pypdf and PDFium checked structure, field preservation and changes on three pages. |

All 18 [Release AOT Lab cases](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) and 586 PDF and Docling unit tests passed. Reproduce with `samples/DnetPdfLab/test.sh` and `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter 'FullyQualifiedName~PdfDocumentTests|FullyQualifiedName~DoclingTests'`. Forbidden API and third-party checks passed. The [Lab guide](../../samples/DnetPdfLab/README.md#calculations-and-xfa) lists execution limits. Private documents, test keys and downloads are excluded from Git.

## Twenty-fifth pass on 18 December 2026

Base `b88c71b`. This pass adds interactive editing to DnetPdfLab. FORM-01 and FORM-02 remain the baseline for recovering stale references. The new editor consumes that working graph and does not repeat the repair or change the prior performance thresholds.

| ID | Change | Evidence |
| --- | --- | --- |
| FORM-03 | [Identify visible controls](../../src/Dnet.Pdf/InteractiveForm.cs) by terminal field identity. Apply a batch to the working graph, update the value and button states, and use the existing appearance writer for the affected page widgets. | The three-page private form exposed 63 distinct editable fields through 31, 14 and 37 controls. A temporary all-field test round-tripped all 82 controls with zero value mismatches. Equal names on separate objects remain independent. |
| FORM-04 | [Page overlays and panel](../../samples/DnetPdfLab/wwwroot/form.mjs) share drafts across zoom and navigation. Add discard, one history entry per batch, download with pending changes, and a contact form example. | [Browser tests](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) cover undo, redo, reopening a download, Unicode, text limits, protected fields, choice, combo, radio and checkbox states, a rotated page, repeated and duplicate names and narrow screens. |
| FORM-05 | Verify downloaded copies independently from the editor. | Chromium and WebKit changed a shared text value, a checkbox and the recovered field in copies of the private form. Reopening and editing again worked. qpdf accepted both downloads. pypdf found 1,154 root entries, 1,010 distinct names and 82 page controls, with updated values and normal appearances. PDFium rendered changes on the three affected pages. Private test artifacts are excluded from Git. |

All 12 Release AOT Lab cases and 257 PDF unit tests passed. Run `samples/DnetPdfLab/test.sh` and `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~PdfDocumentTests`. The [Lab guide](../../samples/DnetPdfLab/README.md#interactive-forms) describes supported controls and limits. No PDF scripts or automatic calculations are executed.

## Twenty-fourth pass on 18 December 2026

Base `2a8557e`. The user requested editing and saving the three-page private form from OPEN-02. Before this change, the first full save failed in `Reachable`. Keep the prior opening tests, writer checks for discarded pages, and performance baselines unchanged.

| ID | Change | Evidence |
| --- | --- | --- |
| FORM-01 | [Repair AcroForm references](../../src/Dnet.Pdf/FormReferences.cs) in the unsigned working copy. A unique active annotation owner corrects a stale page pointer. Detached widgets lose only obsolete page pointers. Recover an unlisted standalone field only when its name and placement are unambiguous. Resolve a null appearance font reference through the matching default font. | Removed 897 stale page pointers, restored one field and one font reference. All 1,153 original top-level entries remained in order. With the recovered field the output has 1,154 entries and 1,010 distinct names. All 29 calculation-order references and 82 visible widgets remain. The full copy contains only three pages. |
| FORM-02 | Track indirect owners for incremental updates. [Regression tests](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.FormReferences.cs) cover all five save modes, nested fields, duplicate names, missing fonts, unrelated links, filling and a repeat save. Extend the [Lab test](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) to rotate, download and reopen. | The full rewrite was byte-stable on a second save. A separate fill of the recovered field round-tripped the new value in the field tree and its page widget. A test exposed unintended reconstruction of an explicitly empty field array. Empty trees remain excluded, as do XFA and signed or certified documents. |

The full, rotated, compact and incremental copies passed qpdf. Independent checks with pypdf compared the hierarchy, values, field options, widget rectangles, appearances and calculation order. At 108 dpi each page of the unedited full copy matched the input pixel for pixel in both PDFium and Poppler. The original, test copies and page images stay outside Git. The previous pass documents the optional local fixture. The 1,868 unit tests, eight standard Lab cases and two additional Chromium and WebKit runs on the private input passed.

## Twenty-third pass on 18 December 2026

Base `fcbc5eb`. A private three-page form reproduced two independent opening failures. This case extends PERF-08 to an index encoded with a PNG predictor. The previous performance measurements and thresholds remain unchanged.

| ID | Failure and fix | Verification |
| --- | --- | --- |
| OPEN-01 | Older object streams contained different versions of the same fields. The editor rejected duplicates and the general reader could pick a stale copy by file order. The complete base cross-reference stream now selects the container and slot, including Flate streams with PNG row prediction. | Synthetic tests select either the earlier or later copy, round-trip the selected page and reject a forged slot or untrusted index pointer. The private form opened with three pages and 31, 14 and 37 annotations. |
| OPEN-02 | The Lab constructed a preview by saving a full copy. Orphan widgets pointed outside the page tree, so the writer refused that copy. The standard viewer now reads the loaded revision directly. | Chromium and WebKit opened all three pages and their thumbnails, then downloaded an exact byte-for-byte copy. The full rewrite guard still rejects links to removed pages. |

The default Lab suite builds a synthetic form in memory. To repeat the local check with a three-page form, run `DNET_PDF_FORM_FIXTURE="/path/to/form.pdf" samples/DnetPdfLab/test.sh`. Keep private inputs and page images outside version control. All 1,862 unit tests, eight Lab cases and six Web SDK cases passed. Streamed output matched the full preview on all 257 public pages.

## Twenty-second pass on 18 December 2026

Base `567cba8`. Two requested metrics justify this pass. Four first pages took longer than PDFium and the SDK lacked a browser memory baseline. The [previous report](first-page-20261218.json) remains frozen. The [new report](rendering-20261218.json) includes the old and new executable hashes, 448 timed native launches, warm measurements and 126 browser worker traces. See [reproduction](production.md#single-page-rendering-and-native-comparison). Keep these results as the next baseline. Revisit only with a new metric or a reproduced regression.

| ID | Change | Evidence and scope |
| --- | --- | --- |
| PERF-06 | Process two-edge scanlines directly, reuse glyph transforms, skip initial white fills on opaque white and simplify normal alpha composition. Encode neutral opaque vector bands as lossless grayscale. | The three IRS forms use single-channel PNG. All seven first pages retained their previously recorded RGBA hashes. Near-neutral color and complex pages keep RGBA. A compiler speed preference alone left both P583 and RFC 9110 slower than PDFium and was discarded. |
| PERF-07 | Fuse short AC codes with JPEG amplitudes, use hardware vector operations on native hosts and box-filter eligible baseline gray scans before expansion to RGBA. | P583 took 29.9% less time with all changes combined. Odd edges match full decode, progressive and color inputs retain their existing paths. |
| PERF-08 | Resolve simple complete cross-reference streams on demand. Check object offsets and packed slots. Keep the general index for other layouts. | RFC 9110 improved 23.5% overall. The compact and classic 2 MiB attachment probes each read at most 128 KiB. Added checks for a free trailer slot and a forged object slot. |
| PERF-09 | Share one immutable revision inside the SDK worker, transfer owned results and reclaim temporary buffers on cache misses under pressure. Add an opt-in viewer that walks the page tree without an editable graph. | The viewer opened all seven documents. The editor continued to reject the three signed forms. Viewer writes, role escalation and mutation of returned buffers are tested in both browsers. |
| PERF-10 | Bound the PNG cache by both recency and total bytes. Add per-document [native checks](../../tools/e2e/pdf/benchmark.py) and a [worker memory probe](../../tools/e2e/pdf-sdk/memory.mjs). | Two cached entries caused a new 200% render after a last-page visit. Berkshire editing grew from 23.125 to 23.5625 MiB in Chromium. Four entries within the same 4 MiB budget lowered this to 22.0625 MiB. Every revision clears the cache. |

### Paired native comparison

macOS arm64, .NET 10.0.9, PDFium 153.0.7999.0, Poppler 26.11.0. Each input used 16 fresh processes per engine with equal rotation. Results include startup, opening, rendering page one at 72 dpi and saving the PNG. File caches can warm. Dnet and PDFium use filter zero and default deflate. PDFium always emits RGBA. The comparison includes the advantage of encoding fewer channels on neutral pages. No attribution to individual changes is implied.

| Target | Previous ms | Current ms | PDFium ms | Time saved vs previous | Faster than PDFium in paired launches |
| --- | ---: | ---: | ---: | ---: | ---: |
| IRS 1120 | 21.05 | 17.62 | 20.91 | 16.3% | 16/16 |
| IRS W-9 | 21.175 | 16.67 | 19.88 | 21.3% | 16/16 |
| IRS 583 | 43.07 | 30.185 | 33.255 | 29.9% | 15/16 |
| RFC 9110 | 17.26 | 13.21 | 13.45 | 23.5% | 14/16 |

All seven elapsed medians passed against PDFium and Poppler. RFC 9110 has a narrow 0.24 ms margin. The median of document medians was 15.84 ms and 13.84 MiB peak RSS, compared with 18.555 ms and 13.86 MiB previously, 19.88 ms and 14.045 MiB for PDFium and 88.825 ms and 15.70 MiB for Poppler. IRS 1120 still used more resident memory than PDFium (15.39 vs 15.085 MiB). The median RGB error against PDFium remained 4.843 on a 0–255 scale. This workload does not establish a general engine ranking.

### WebAssembly linear memory

Median peak capacity in MiB across three independent workers per browser, file and mode. Each trace samples startup, load and seven renders at 100% and 200% including a trip to the last page. Candidate values agreed between Chromium 149 and WebKit 26.5. Capacity includes unused space. JS buffers, decoded browser images, GPU memory and process RSS are outside the measurement.

| Document | Previous Chromium editor | Previous WebKit editor | Current editor | Read-only viewer |
| --- | ---: | ---: | ---: | ---: |
| IRS 583 | 67.125 | 66.625 | 36.125 | 35.375 |
| RFC 9110 | 50.125 | 49.25 | 39.875 | 23.8125 |
| W3C table | 20.875 | 20.875 | 20.5 | 20.5625 |
| Berkshire 2023 | 23.125 | 23.125 | 22.0625 | 22.125 |
| **Median of comparable files** | **36.625** | **36.1875** | **29.09375** | **22.96875** |
| IRS 1120 | Rejected | Rejected | Rejected | 21.8125 |
| IRS 941 | Rejected | Rejected | Rejected | 22.6875 |
| IRS W-9 | Rejected | Rejected | Rejected | 21.3125 |

The four comparable files kept identical PNG digests for every view. The SDK module grew from 6,935,980 to 6,950,211 bytes and its ZIP from 2,931,893 to 2,938,168 bytes. Read-only display does not validate signatures. Collection can add latency on misses. No browser speed comparison was made.

Verification passed for all 257 streamed pages versus full preview, 1,859 unit tests including 248 PDF cases, 14 Chromium and WebKit cases, 94 qpdf checks, 239 PDFium thumbnail comparisons after compaction, the quality suite and both isolated package consumers. Generated API, forbidden API and third-party checks passed. Windows and Acrobat Pro on Windows remain separate release checks.

## Twenty-first pass on 18 December 2026

Base commit `e1efb8b`. The requested comparison extends PRO-05 to one-page rendering, managed allocation and native process RSS. Keep the original three-launch figures below. [Recorded measurements](first-page-20261218.json) include all 343 timed launches, seven source digests, the reference and candidate hashes, output geometry and the warm .NET measurements. [Reproduction](production.md#single-page-rendering-and-native-comparison) requires the same fixtures, DPI, compression, launch rotation and host. Count each change once. Reopen an item only for a failing case or an explicit metric with a recorded baseline.

| ID | Change | Evidence and scope |
| --- | --- | --- |
| PERF-01 | [Read a single page](../../src/Dnet.Pdf.Rendering/PdfPreview.cs) from a seekable input. Resolve a simple classic index or packed objects on demand, apply revisions and retain only display information. Reuse short tokens and inflate buffers per reader. | All 257 pages matched the current full preview in decoded RGBA at 72 dpi. A 2 MiB attachment required at most 128 KiB of reads for the selected page. Input limit 1 GiB, physical read limit 128 MiB. The general indexer still scans some inputs. |
| PERF-02 | [Stream PNG strips](../../src/Dnet.Docling.Rendering/DisplayPng.cs), reuse contour and raster scratch, cull outlines by their control points and bin small edge sets by subscan. Direct rectangular clip coverage avoids clearing a full mask per widget. | IRS publication 583 page 6 hit the reconstruction work limit before clip optimization. It now renders within the existing limit. Fractional split edges match the general rasterizer. Vector pages use up to 24 bands. Images, groups and rotation can require a full raster. |
| PERF-03 | Decode binary images directly and downsample eligible single-use baseline JPEGs in bands with the existing alpha and edge rules. | On the illustrated guide, NativeAOT peaked at 19.67 MiB against 22.12 MiB for PDFium. It still took 44.08 ms against 34.12 ms. Progressive JPEGs retain the full decoder. |
| PERF-04 | [Web SDK](../../src/Dnet.Pdf.Web/Exports.cs) uses the editor page count, renders on demand and caches at most one encoded PNG of up to 4 MiB across participants. Each new revision invalidates it. | SDK WASM decreased from 6,961,018 to 6,935,980 bytes. ZIP decreased from 2,938,129 to 2,931,893 bytes. Authoring WASM measured 10,270,310 bytes within the 11 MiB budget. These are distribution sizes. Browser peak memory was not measured. |
| PERF-05 | Add a [NativeAOT consumer](../../tools/e2e/pdf-render/Program.cs), a separate native PDFium control, full pixel checks and a strict two-metric comparison. | The seven-document medians passed against both native references. No PDFium or Poppler dependency enters Dnet. The optional C comparator uses the same local PDFium library as Python and matches its RGB output with the same bitmap format. |

### First-page comparison with native references

macOS arm64, .NET 10.0.9, PDFium 153.0.7999.0, Poppler 26.11.0. For each file, take the median of seven fresh processes per engine with each launch position used once. Then take the median over the seven files. Times include startup, opening, rendering page one at 72 dpi and writing a PNG. The disk cache can warm. Each Dnet result matched the original Dnet dimensions and decoded RGBA. RGB error relative to PDFium remained 4.843 on the 0–255 scale.

| Consumer | Median ms | Median peak RSS MiB |
| --- | ---: | ---: |
| Previous Dnet snapshot, Release JIT | 219.80 | 83.92 |
| Current Dnet snapshot, Release JIT | 191.60 | 81.92 |
| Dnet single page, Release JIT | 151.63 | 68.25 |
| Dnet single page, NativeAOT | 18.25 | 13.86 |
| PDFium native | 19.77 | 13.98 |
| PDFium via Python with RGBA | 56.26 | 38.70 |
| Poppler pdftoppm | 90.37 | 15.72 |

NativeAOT used less time on three of seven files and less RSS on six of seven against native PDFium. The 0.12 MiB median gap is small enough to vary by host. Poppler took more time and memory on each input. A native executable changes startup and runtime costs. The single-page JIT path alone reduced median time by 31.0% and peak RSS by 18.7% relative to the previous JIT snapshot. The one-page W3C file was 3.30 ms slower with single-page JIT.

| Input | Dnet NativeAOT ms / MiB | PDFium native ms / MiB | Poppler ms / MiB |
| --- | ---: | ---: | ---: |
| IRS 1120 | 21.28 / 15.41 | 20.60 / 15.09 | 93.71 / 17.64 |
| IRS 941 | 18.25 / 14.14 | 19.77 / 14.50 | 86.15 / 16.41 |
| IRS W-9 | 22.20 / 13.86 | 20.65 / 13.98 | 102.09 / 15.72 |
| IRS 583 | 44.08 / 19.67 | 34.12 / 22.12 | 118.93 / 22.27 |
| W3C table | 10.06 / 12.39 | 11.57 / 12.48 | 48.45 / 15.05 |
| RFC 9110 | 17.93 / 12.72 | 13.90 / 12.91 | 74.59 / 15.66 |
| Berkshire letter | 16.74 / 12.97 | 17.46 / 13.05 | 90.37 / 14.75 |

In the warmed .NET process, reopening the input for a full preview and PNG array took 25.692 ms and allocated 14,645,952 bytes at the median. Direct output to a null stream took 11.4685 ms and allocated 2,227,256 bytes, reductions of 55.4% and 84.8%. RFC 9110 alone fell from 209.0205 to 10.4953 ms and from 206,832,152 to 1,244,696 allocated bytes. Use the same sink and process model when comparing future builds. Warm allocations and peak RSS measure different things.

### Verification

[Eight new tests](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.RenderingPerformance.cs) brought PdfDocumentTests to 241. The full Release suite passed 1,852 tests. Both isolated package consumers, reproducible builds, 120 generated API files, forbidden API and third-party checks passed. The quality run passed 94 qpdf checks, 239 compact-save thumbnail comparisons, Office checks and 28 visual cases at 72 and 144 dpi with both direct paths checked against the preview. All twelve browser cases passed across the Web SDK, authoring and DnetPdfLab. The strategic checks passed on macOS. Windows and Acrobat Pro remain separate from this benchmark.

## Twentieth pass on 18 December 2026

Base commit `596ad7c`. Three strategic capabilities delivered and one partially verified. The note writer, single-user history, rich flow, form appearances, renderer and previous desktop probe remain controls. Count the new coordination, reusable documents, standalone distribution and evidence checks once. Preserve the earlier rendering, memory and authoring budgets. Reopen a passing case only with a failing fixture, a changed requirement or an agreed metric and baseline.

| ID | New behavior | Acceptance evidence and limits |
| --- | --- | --- |
| PRO-13 | [Shared review](../../src/Dnet.Pdf/Collaboration.cs) binds an author and role to each revocable participant. It serializes concurrent edits, tracks numbered discussions, closes and reopens threads, detects stale revisions and deduplicates retries. | Eight simultaneous editors at revision zero produced one rotation. A pre-existing note retained its position through replacement and four discussion actions. An oversized save left the PDF and revision unchanged. Hosts provide authentication, networking and persistence. Default limits are 64 MiB per file and 4,096 changes. Thread state lives in memory and replies persist in the PDF. |
| PRO-14 | [Reusable templates](../../src/Dnet.Pdf/BusinessTemplates.cs) generate invoices with decimal rounding, numbered contracts with single-pass substitutions, repeating report headers and editable paginated forms. | Tests check line and tax half cents, unknown and nested values, 120 report rows and 15 independent form fields across two pages. External readers recovered the EUR 36.30 total, parties, all four report pages and selected field values. English captions, A4 geometry and fixed Latin-1 form fields. Signature lines are visual. |
| PRO-15 | [Web SDK](../../src/Dnet.Pdf.Web/README.md) distributes two independent panels, typed module entry points, a worker and a compiled engine. Both panels can share a document through separate transferable participant ports. | Four Chromium and WebKit cases ran from the extracted ZIP on a subpath. They covered separate navigation, replacement, retries, conflicts, roles, cross-frame review, escaped input, rotation, download and disposal. ZIP size 2,938,129 bytes. WASM size 6,961,018 bytes. Local browser sessions, raster display and a subset of editing operations. |
| PRO-16 | [Interoperability evidence](production.md#interoperability-evidence) binds PDF hashes, selected source fingerprints, validator versions and measurements. The Windows job now includes the strategic corpus. The separate desktop kit includes a self-contained verifier, font and probe. | **Partial.** macOS arm64 passed qpdf, pypdf, PDFium and Poppler on seven synthetic files, twelve pages and 24 page-resolution pairs. veraPDF 1.30.4 accepted the UA-2 sample. Strict mode rejected missing Windows and Acrobat Pro results. The Windows x64 ZIP was cross-compiled and checked for integrity. Native execution, a licensed Pro save and any external certification remain outstanding. |

### Evidence for this pass

- [Eight new unit tests](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Strategic.cs) brought PdfDocumentTests to 233. The full Release suite passed 1,844 tests. The generated API check covered 120 files. Forbidden API and third-party checks passed. [Package verification](../../tools/check-pdf-packages.sh) reproduced the packages and exercised review threads in both isolated consumers.
- [Browser SDK tests](../../tools/e2e/pdf-sdk/run.sh) run against the same archive retained by CI. Two authoring and six Lab browser controls also passed. The authoring module stayed at 10,253,583 bytes. The SDK is delivered separately.
- [Extended quality](../../tools/e2e/pdf/run-quality.sh) kept the 94 existing qpdf checks, 28 comparisons per renderer on 11 documents, 14 form combinations and 239 matching compact thumbnails. The added [strategic corpus](../../tools/e2e/pdf/check_strategic.py) measured a maximum mean absolute RGB error of 8.040 at 72 dpi and 3.812 at 144 dpi on a dense grid. These are first baselines for this sample. Its limits are 8.5 and 6 respectively. All other new samples use 2 at both resolutions. Earlier limits are unchanged.
- [Negative controls](../../tools/e2e/pdf/test_evidence.py) reject mismatched platforms, source changes, missing samples, missing measurements, excessive errors and altered files. The [release guide](production.md#interoperability-evidence) explains how to add the two missing desktop results without repeating accepted work. No registry publication or remote run.

## Nineteenth pass on 18 December 2026

Base commit `cf97ac1`. Six medium priorities from the PRO list. This pass counts only the new behavior below. The earlier TSV layer, linearization writer, page render cache, Lab undo stack, UA-1 checks and existing corpus remain controls. Keep the PRO-05 cold rendering baseline unchanged. Reopen an accepted case only with a failing document or test, a changed requirement or an agreed metric and target.

| ID | New behavior | Acceptance evidence and limits |
| --- | --- | --- |
| PRO-07 | [Local OCR](../../src/Dnet.Pdf.Rendering/README.md#local-ocr) coordinates asynchronous recognition, languages, fallback fonts, confidence filtering, progress and cancellation. The Lab adds selectable languages, an additional local trained model and a Unicode fallback face. | Chromium and WebKit ran Tesseract.js locally in bilingual mode and with a separately loaded Spanish model. The latter exposed the need to pass installed model names during worker initialization. The custom model test checks font embedding. A deterministic TSV provider verified Greek and Spanish extraction, noise rejection and cancellation. Native .NET callers supply the recognizer. Language accuracy depends on the models and input. |
| PRO-08 | [Progressive transfer](../../src/Dnet.Pdf.Rendering/Progressive.cs) emits a provisional page from the first section before consuming the remainder. The Lab reads the prefix separately. | First-page pixels matched the full render after 16,794 of 37,136 bytes from Dnet and 10,264 of 22,566 bytes from qpdf. Tests include rotation, an image, incomplete input, the byte limit and cancellation. Nonlinearized PDFs, unsupported cross-references, forms and interactive first pages wait for full opening. The complete snapshot still requires buffering. |
| PRO-09 | [Virtual viewer](../../src/Dnet.Pdf.Rendering/PdfVirtualViewer.cs) materializes display pages on demand, yields visible pages before neighbors and accounts for cache hits, evictions and raster bytes. The Lab uses this path above 64 pages and supports direct jumps from thumbnails. | .NET and both AOT browsers indexed 2,000 pages. Requesting the final two 100 × 100 pages rendered twice, then hit the cache while retaining 80,000 raster bytes. Unit cases check LRU eviction, different scales, cancellation and reset. The byte limit excludes source indexes, scratch buffers and objects retained by callers. Search and export still use whole-document models. |
| PRO-10 | [Comparison](../../src/Dnet.Pdf.Rendering/PdfComparison.cs) reports text, recovered structure, geometry, changed pixel counts and bounds, optional PNG maps and missing pages. The Lab displays excerpts and paginated results. | A 20 × 20 fill changed exactly 400 pixels and fell below a tolerance of 20. Separate cases covered an outline-only change, replacement text, missing pages and cancellation. Browser tests compared a rotated and duplicated report against its original. Pages pair by index. Only the documented structural fields are compared. Lab maps use 36 dpi and a 4 MiB total limit. |
| PRO-11 | [PdfHistory](../../src/Dnet.Pdf/PdfHistory.cs) provides isolated, labeled, bounded snapshots with direct restoration, undo, redo and branching. The Lab exposes the existing local versions through a timeline. | A failed edit, nested navigation and an oversized snapshot left the selected version unchanged. Checks cover expiry, branching and byte isolation. Both browsers jumped to the original and back before opening another document. History is session-local and can contain sensitive earlier data. |
| PRO-12 | [PDF/UA-2](../../src/Dnet.Pdf/README.md#pdfua-2-text) adds PDF 2.0 text generation, structure namespaces, revision 2024 XMP, profile inspection, independent report parsing and a CLI option. | veraPDF 1.30.4 reported 1,728 passing rules on a two-page candidate. The integration candidate also passed qpdf, PDFium text extraction and veraPDF. Changing the revision to 2023 failed both inspection and veraPDF. Other tests cover the version, namespace and navigation order. Scope is positioned left-to-right H1 and P text. Semantic review and assistive-technology testing remain manual. |

### Evidence for this pass

- [Twelve unit cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.ProMedium.cs) brought the PDF document suite to 225. The full Release unit suite passed 1,836 tests. The generated API check covered 120 files. Forbidden API and third-party checks passed.
- The [extended quality run](../../tools/e2e/pdf/run-quality.sh) logged 94 qpdf checks, 28 comparisons per renderer on 11 documents, 14 form and resolution combinations, 239 matching compact-copy thumbnails and the existing Office, signature and print checks. Follow the [production instructions](production.md) with `DNET_PDF_BUSINESS=true`, `DNET_PDF_OFFICE=true` and the independent validators enabled.
- [Browser authoring](../../tools/e2e/pdf-wasm/run.sh) and the [Lab](../../samples/DnetPdfLab/test.sh) passed two authoring and six Lab tests across Chromium and WebKit with local OCR assets. PdfAuthoring measured 10,253,583 bytes uncompressed, 41,311 bytes above the previous pass and within the existing 11 MiB limit. The invalid-file control caught a missing header guard in the new worker path. Restoring it before invoking WASM kept the previous document usable without console errors.
- [Package checks](../../tools/check-pdf-packages.sh) verified two clean builds, the browser modules byte for byte, and both isolated package consumers including history and virtual rendering. No publication, Windows or Acrobat Pro run.

## Eighteenth pass on 18 December 2026

Base commit `9fa7554`. Six additions under PRO-01 through PRO-06. These cases extend the public API, editor and evidence set without changing the prior acceptance criteria. Keep further input families or performance goals separate. Reopen these cases with a reproducible regression or an agreed change to a named metric. See [reproduction commands](production.md#business-documents-office-interoperability-and-comparative-rendering).

| ID | Delivered behavior | Evidence and remaining boundary |
| --- | --- | --- |
| PRO-01 | [On-page editing](../../samples/DnetPdfLab/README.md) with object selection, dragging, arrow keys, resizing, insertion, removal, temporary render, cancellation and history. | Chromium and WebKit changed a line, cancelled a proof, added and removed a shape, resized an imported image, downloaded and reopened the edited PDF. Unit tests cover duplicate lines, stale selections, rotation and shared resources. Only supported isolated Courier, image and RGB fill streams are selectable. Removal is unsuitable for redaction. |
| PRO-02 | [Declarative authoring](../../src/Dnet.Pdf/Composition.cs) using sections, data iteration, headings, runs, weighted rows, paginated tables, pictures and breaks. | A two-page report exercised callbacks, repeating page numbers and an image. The existing paginator owns the layout. Custom measurement and general nested layout constraints are outside this API. |
| PRO-03 | [HTML input](../../src/Dnet.Pdf/HtmlFlow.cs) with local type, class, ID and inline styles, supplied font aliases, embedded pictures, page breaks, table spans, headers and weighted flex rows. | Tests check font selection, size, color, cell position, headers, missing resources, malformed nesting, hidden content and script exclusion. PDFium verified both pages and text. Both AOT browser engines exercised HTML. Requires balanced markup and a documented CSS subset. |
| PRO-04 | [Editable Office export](../../src/Dnet.Pdf.Rendering/README.md#editable-office-exports) from PdfPreview and the Lab. Word and PowerPoint receive native tables and pictures. Excel receives literal text and cell grids per page. | The first DOCX placed the picture ahead of the title. Inserting pictures by vertical position preserves text order. python-docx, openpyxl and python-pptx changed a cell from 42 to 43 and reopened it. LibreOffice produced two pages for each original export. PDFium recovered the title, rows and literal formula-like text from all three. Layout inference can lose formatting or expose clipped content. Microsoft Office desktop was not tested. |
| PRO-05 | [Cold process comparison](../../tools/e2e/pdf/benchmark.py) against PDFium and Poppler with time, peak RSS, PNG size, pixel dimensions and mean RGB error. | 63 invocations across seven inputs. Results below include runtime startup. They describe first-page rendering on one machine. No change to release budgets. |
| PRO-06 | [Seven additional public fixtures](../../tools/e2e/pdf/ProductionChecks.cs) with pinned hashes. Three business forms, a bookkeeping guide, an accessible table, a technical standard and a shareholder letter. | 257 of 257 pages had visible content. All 18 pages of the three protected files stayed in read-only documents. Four compact copies passed qpdf, reopened and matched the original PDFium thumbnails on 239 of 239 pages at a 256-pixel long edge. Public inputs alone cannot establish private enterprise coverage. |

### First-page measurements

macOS arm64, .NET 10, Python 3.12.14, PDFium 153.0.7999.0 and Poppler 26.11.0. Each column gives the median across seven documents after taking the median of three process launches per document. All output dimensions matched. RGB error uses the 0–255 channel range. PDFium defines the reference.

| Engine and host | Elapsed ms | Peak RSS MiB | PNG bytes | RGB mean absolute error |
| --- | ---: | ---: | ---: | ---: |
| Dnet.Pdf.Rendering on .NET | 229.66 | 83.55 | 114756 | 4.843 |
| PDFium via Python | 55.15 | 39.91 | 147232 | 0 |
| Poppler pdftoppm | 93.47 | 15.70 | 135675 | 5.201 |

The 194-page technical document took Dnet 723.65 ms and 154.52 MiB for the first page. The shareholder letter had the largest Dnet error at 8.608. The measurements include different host and file encoding costs. Use the per-file JSON for future comparisons and keep warmed processing and browser performance separate.

### Evidence for this pass

- [Nine new cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Pro.cs) brought the PDF document suite to 213. All 1,824 repository unit tests passed in Release. The API generator, forbidden API scan and third-party inventory passed.
- The [quality run](../../tools/e2e/pdf/run-quality.sh) retained the 93 existing qpdf checks, 28 comparisons per renderer on 11 documents and 14 form and resolution combinations. The optional profile, signature, business and Office checks passed.
- Chromium and WebKit passed the two authoring and four Lab cases. The PdfAuthoring module measured 10,212,272 bytes uncompressed against the existing 11 MiB limit. Two clean package builds and both isolated consumers passed. Windows and Acrobat Pro were not exercised. No package was published.

## Seventeenth pass on 18 December 2026

Base commit `2311c0f`. Four extensions requested beyond CAP-01, CAP-03, CAP-05 and CAP-09. Earlier acceptance cases and budgets stay unchanged. These IDs track additional scope independently. Reopen a passing case only with a failing input, a new requirement or an agreed measurement. See the [usage and safety notes](../../src/Dnet.Pdf/README.md).

| ID | New behavior | Evidence and boundary |
| --- | --- | --- |
| EXT-01 | Opposed floats with independent clearance, weighted columns, per-column alignment, horizontal and vertical spans, repeated header bands and continuation of tall body rows. | Two different image heights, a two-page grid with merged cells and a 28-line cell spanning columns and pages. All 28 labels occur once. Overlap, hidden text and spans across the header fail. Vertically joined rows must fit together. Layout recovery still cannot infer arbitrary merged regions. |
| EXT-02 | Row editing for compressed combined and separate XFA packets, nested relative dataRef leaves and persistence of host calculations without input changes. Browser scripts can navigate ancestors, neighboring instances, child collections, siblings and counts. | Both packet layouts recalculated 28 and 45, preserved the separate configuration stream and reopened. A script-only update persisted 50. Chromium and WebKit checked indexed, wildcard and relative resolution. Script approval, timeout and cancellation remain in force. Only fields from the supplied snapshot are available. No unrestricted host access, general XFA DOM writes or arbitrary lifecycle emulation. |
| EXT-03 | Linearization keeps AcroForm field trees, widget appearances and XFA packet streams. Form objects precede the hint table. | qpdf initially calculated one first-page object where the hint table counted four. Classifying the form graph as a catalog dependency removed the mismatch. qpdf checked all three new web fixtures. pypdf verified updates and hierarchical field values, PDFium matched rendered pages and the dynamic XFA reopened and changed a bound value. Invalid packet arrays, unlisted or duplicate widgets and signature fields are refused. Preserving active packets does not certify their behavior in Acrobat. |
| EXT-04 | Page-only salvage rebuilds a damaged catalog, index and tree from complete objects. It restores inherited boxes, follows surviving Kids order, handles an incomplete final stream and reports omissions. | PDFium reproduced all three pages of a report pixel for pixel after catalog and index loss. Separate fixtures checked a stale count, a broken root reference, a missing subtree, a prior indirect length and dropped leaves. Orphan recovery requires the physical-order option. Only classic single revisions with generation zero are supported. Annotations, forms and catalog features are discarded. Review for exposed underlying or abandoned content. |

### Evidence for this pass

- The [15 new unit cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Capabilities.cs) brought the PDF document suite to 204 passes. All 1,815 repository unit tests passed in Release. The generated reference, forbidden API scan and third-party inventory passed.
- The [quality run](../../tools/e2e/pdf/run-quality.sh) logged 93 qpdf checks, 28 comparisons per renderer on 11 documents and 14 form and resolution combinations. [Independent pixel comparisons](../../tools/e2e/pdf/check.py) and [field checks](../../tools/e2e/pdf/check_edits.py) run on generated fixtures. The optional profile and signature checks passed.
- Both browser suites passed on Chromium and WebKit. PdfAuthoring measured 10,124,198 bytes uncompressed against the existing 11 MiB limit. Two clean builds and two isolated package consumers passed. Windows and Acrobat Pro were not exercised. No package was published.

## Sixteenth pass on 18 December 2026

Base commit `eba0c3d`. Nine requested extensions under CAP-01 through CAP-09. The acceptance column defines the tested scope. Reopen a passing case with a reproducible failure or changed requirement. Keep further extensions separate. The [editor](../../src/Dnet.Pdf/README.md), [rendering guide](../../src/Dnet.Pdf.Rendering/README.md) and [integration guide](production.md) describe the public entry points.

| ID | Implemented | Acceptance evidence and remaining boundary |
| --- | --- | --- |
| CAP-01 | Mixed pagination with floating RGB pictures, wrapping cells, repeated headers and optional recovery through `ReflowLayout`. | A 20-row table spans pages. Text beside an image returns to full width. The recovered document keeps the image and last row. Equal-width rectangular cells, one picture per paragraph and white alpha compositing. No arbitrary overlapping floats or merged cells. |
| CAP-02 | `EditLarge` rewrites a whole seekable unsigned PDF using a 32 KiB transfer buffer. | A 130 MiB stream survived a new page, text and metadata. The test reopens both pages, checks the stream tail and bounds thread allocations below 8 MiB. Cancellation, alias rejection and editor lifetime checked. Input and output capped at 1 GiB each. Indexing and new data still bounded. No large encrypted rewrites. |
| CAP-03 | Indexed parent selection, relative dataRef field aliases and calculated leaf rows in `ReplaceRows`. | Replacing section 2 recalculates rounded line costs and a two-level aggregate from 15 to 40. An invalid index preserves the saved bytes. Requires a single uncompressed XDP stream, implicitly bound parents and supported formulas. |
| CAP-04 | R6 viewer permissions, AES-256 Adobe.PubSec s5 recipient writing and opening with local CMS, signer and optional TSA pins. | qpdf checked print restrictions. OpenSSL reopened an unrestricted recipient and copy-only editing failed. pyHanko decrypted with two keys and rejected a third. Real CAdES and RFC 3161 pins passed and a wrong pin failed. See the [permission flags](https://docs.pyhanko.eu/en/v0.24.0/api-docs/pyhanko.pdf_utils.crypt.html). Caller supplies authenticated recipients, key access, roots and revocation evidence. Desktop crypto only tested. |
| CAP-05 | Compact sharing of encoded images, optional JPEG and JPEG 2000 downsampling to JPEG with independent soft masks, linearized nested outlines and labels. | Both photographic fixtures resized to 8 px on the long side. Three images sharing two masks retained two distinct resources. qpdf checked linearization. Transcoding is lossy and limited to supported RGB8 streams. Forms, layers and structure trees remain outside linearization. |
| CAP-06 | Ink, polygon outlines, convex tilted highlights and custom RGB stamps with normal appearances. | Incremental save retained four annotations. PDFium checked a colored pixel for each before and after repair. Existing XFDF exchange still covers horizontal markup. |
| CAP-07 | Ordered TrueType fallback, bidirectional shaping and logical ActualText for synchronous OCR and TSV sessions. | Mixed English, Hebrew and digits used two embedded faces. Greek and Hebrew TSV rows round-tripped. A provider supplies recognition models, languages and word order. Font coverage and shaping remain script-dependent. |
| CAP-08 | `ValidateProfile` combines local findings with mandatory independent reports against a hashed snapshot. | veraPDF 1.30.4 passed A-2a, A-2b and UA-1 samples and rejected a damaged UA sample. Kura 1.4.1 checked two X-4 candidates and negative controls. Wrong profile, incomplete XML, contradictory counts and mutated input failed. CLI statuses 0, 1 and 2 verified. Only these four profiles are wired. Semantic accessibility and press approval require human review. |
| CAP-09 | `RecoverMissingTrailer` scans complete classic objects and `MergeDossiers` rebases outline trees, preserves displayed labels and copies attachment payloads. | False catalog text inside an attachment was skipped. Duplicate catalogs, trailing objects and conflicting filenames failed. The merged hierarchy points to the right pages. Generation zero and direct lengths required for trailer recovery. Merge retains the restrictions of MergeWith. |

### Verification

- Release build with zero warnings and errors. 1,800 unit cases passed, including 189 PDF document cases and [12 new cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Extensions.cs). Generated API reference checked. Two clean package builds and both isolated consumers passed.
- The [quality run](../../tools/e2e/pdf/run-quality.sh) logged 88 qpdf checks, four public inputs, ten signed and nine encrypted controls. Eleven documents produced 28 comparisons each for PdfPreview, PDFium, Poppler and Quartz. Fourteen form and resolution combinations passed. The optional local layout fixture stayed outside the repository.
- Chromium and WebKit passed both the [authoring export](../../tools/e2e/pdf-wasm/Exports.cs) and DnetPdfLab. The final uncompressed module measured 10,073,012 bytes against the unchanged 11 MiB limit. No Windows or Acrobat Pro run, registry publication or new release version.

## Fifteenth pass on 17 December 2026

Base commit `c7a7d42`. Five production tasks, two newly observed reader defects, nine additional unit cases and no new public API. The shared version stays at `0.1.0-preview.1`. Reproduce the checks using the [integration guide](production.md).

| ID | Production change | Acceptance evidence and boundary |
| --- | --- | --- |
| PROD-01 | Include the two PDF packages and their missing dependencies in [shared publication](../../.github/workflows/publish-nuget.yml). | The job checks digests from the same CI run and selects nine package and symbol pairs in dependency order. A local rehearsal excluded an unrelated image extension and rejected a modified archive. No tag, upload, hosted workflow or registry publication was performed. |
| PROD-02 | Add [interop and authoring checks](../../.github/workflows/build-test.yml) to the reusable CI workflow. | The local default run used qpdf, OpenSSL, PDFium, pypdf and Poppler. Quartz ran on macOS. The Lab and authoring module ran in Chromium and WebKit. CI collects JSON measurements. Desktop Acrobat, private files and optional validators remain separate. |
| PROD-03 | Test the [actual packages](../../tools/check-pdf-packages.sh) outside the repository. | Two clean builds matched, excluding NuGet-generated relationship and part IDs. Six package identities, dependency edges, notices, XML, symbols and worker checked. The core-only application verified the optional worker and absence of rendering assemblies. The rendering-only reference restored the full graph and produced a searchable invoice and PNG. Negative probes rejected a wrong dependency and missing symbols. |
| PROD-04 | Add [public inputs and measurable limits](../../tools/e2e/pdf/ProductionChecks.cs). | Four SHA-256-pinned historical IRS documents, ten pages. All pages rendered nonuniform thumbnails. Three forms rejected changes. The publication round-tripped. A corrupted cache entry failed. Ten signed fixtures refused edits. Nine encrypted fixtures reopened with owner credentials and survived compact save. These checks cover named samples and operations only. |
| PROD-05 | Document standalone installation, streaming, preview, worker deployment and release gates. | [Executable example](../../tools/e2e/pdf-consumer/Program.cs), both package READMEs and the [publication guide](../nuget-publishing.md) now reference the integration path. No new dependency on Python or external validators in either library. |

### Regression evidence

- The first public form failed on a forward `/Prev` in a linearized cross-reference stream. The reader now checks both index positions and consistent catalog references before applying later revisions. The IRS inputs include a zero placeholder and the qpdf-generated control omits it. A separate hybrid control caught premature termination when the supplemental stream lacked a catalog. The reader continues to the table in that case.
- Schedule 1 split a marked-content dictionary across two page streams. A first attempt to concatenate the bytes merged adjacent operators in 47 existing tests. The tokenizer now preserves operator and comment boundaries while allowing split dictionaries and literal strings. All 47 existing checks passed unchanged. The [nine regression cases](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Production.cs) include four intentionally damaged indexes.

### Baseline and release evidence

Release on macOS arm64 with .NET 10.0.9. The 36,504-byte three-page fixture uses five warm-ups and seven timed batches. The limits are broad enough for CI variance. Managed bytes are allocations on the calling thread. They exclude native allocations and do not measure peak memory. Reopen only on a failed check or an agreed change to the workload or limit.

| Workload | Median ms (min–max) | Managed bytes per operation | Limits (ms, bytes) |
| --- | ---: | ---: | ---: |
| Open | 0.484 (0.408–0.702) | 166,248 | 5 / 256,000 |
| Save to array | 0.113 (0.087–0.218) | 177,352 | 3 / 240,000 |
| Save to null stream | 0.082 (0.077–0.156) | 9,728 | 3 / 16,384 |
| Open preview and render thumbnail | 6.968 (5.336–11.606) | 965,256 | 90 / 1,600,000 |

- The Release solution build completed with zero warnings and errors. 1,788 unit tests passed, including 177 PDF tests, up from 1,779 and 168. The shared Docling corpus checked 191 documents and 11 references without failures. The generated API check covered 120 files. Five sample launcher tests and the forbidden API and third-party checks passed.
- The AOT authoring module measured 10,002,922 bytes against an 11 MiB limit. Both browsers passed the seven-sample 250 ms median gate and the existing 128 KiB sparse-read ceiling. Both Lab tests also passed.
- The extended local run used qpdf on 84 normal outputs and the encrypted control. The eleven-document visual run recorded 112 comparisons across PdfPreview, PDFium, Poppler and Quartz. Fourteen form and resolution combinations each passed Poppler, PDFium default and PDFium LCD checks. No external desktop save was supplied. veraPDF passed 2b, 2a and UA-1 samples, Kura accepted both X-4 samples and pyHanko accepted the archive fixture and rejected the edited control.
- Windows and Acrobat Pro execution remain external. Hosted Linux CI and NuGet.org publishing were not exercised. A fresh public corpus cache requires HTTPS access to the named IRS files. No customer PDF was committed.

## Fourteenth pass on 17 December 2026

Base commit `f79411f`. The previous priority table listed five high and seven medium items. It contained no low-priority rows. This pass defines six lower-priority workflows from gaps in the public API and the Lab. Count eleven new methods across the six workflows. The rotation defect below is a separate regression case. No Windows or Acrobat Pro run is claimed.

| Phase and prior boundary | New acceptance evidence | Remaining boundary |
| --- | --- | --- |
| 03. Bookmarks were flat and write-only in the editor. | `SetOutline` and `ReadOutline` round-trip three levels, including a closed branch. Destinations follow moved pages. Tests cover a named local GoTo destination and a cycle. PDFium checked depth and target page. pypdf checked visible counts of 3 and −1. | Local page destinations only. Writing uses fit-page destinations and replaces styles and actions. Linearization still accepts flat fit-page bookmarks only. |
| 03. Only physical page numbers were exposed. | `SetPageLabels` and `PageLabels` support numbered ranges with prefixes, Roman numerals, repeated letters and unnumbered covers. The transition from Z to AA and BB is covered. pypdf read i, ii, A-7 and A-8 from the exported file. | Set after assembly. Clear labels before changing the page list. Limits are 3,999 for Roman and 13,312 for letter sequences. Logical labels do not print. |
| 03. The editor could add files or drop the entire index. | `Attachments`, `ReadAttachment` and `RemoveAttachment` list, decode and selectively remove entries. Tests cover hierarchical names, different display names and keys, compressed data, rejection under a small decode budget and incremental save. An independent reader found exactly the requested retained payload. | Embedded-files name tree only, up to 1,000 entries. The decode budget is at most 16 MiB. Removing an entry cannot erase other references or older revisions. |
| 01. Document info editing was limited to a title setter. | `ReadProperties` and `SetProperties` handle title, author, subject, keywords and creator. Info and XMP agree for escaped Unicode. Tests cover clearing properties, malformed text, Info-only output and preservation of unrelated profile data. | XMP up to 1 MiB. Updates replace multilingual variants and author sequences for these keys. Other metadata can remain. Validate conformance again after edits. |
| 04. Stamps required manual page coordinates. | `WithPageMarks` creates a copy with a diagonal watermark, sequential Bates labels or both. PDFium checked numbers DOC-0098 through DOC-0101 on cropped pages at four rotations. Poppler renders were reviewed. Range selection, cancellation and insufficient space are covered. | Standard Courier and printable Latin-1. Marks are editable, may overlap existing text and provide no redaction or tamper resistance. |
| 05. The Lab navigated one page at a time. | `PdfPreview.Thumbnail` renders one proportional preview. DnetPdfLab requests six at a time from the worker. The Lab also exposes PNG export, watermarks and Bates numbering. Browser tests cover keyboard dismissal, page selection, download, undo and a seven-page mobile example. | Thumbnails share the preview cache. The Lab retains its 32 MiB upload limit. PNG exports use the current rendering scale. |

### Rotation regression and controls

The first crop test failed at 90°, 180° and 270°. The general image rotation path applied shear passes after a quarter turn, leaving two transparent columns and one transparent row. At 120 × 240 that removed 598 pixels. The document renderer now remaps RGBA samples directly for right angles. A six-color 3 × 2 fixture checks all positions and alpha values at each turn. No shared image transform or smoothing setting changed.

- [Unit tests](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Utilities.cs), [Lab tests](../../tests/Dnet.NetWasm.BrowserTests/DnetPdfLabTests.cs) and [AOT authoring tests](../../tests/Dnet.NetWasm.BrowserTests/PdfAuthoringTests.cs) are the regression gates for this pass.
- For independent checks, use [Reproduction](#reproduction) with a new `DNET_PDF_EDIT_SAMPLES` directory. The [interop harness](../../tools/e2e/pdf/Program.cs) exports a four-page synthetic `dossier.pdf`. Run `python3 tools/e2e/pdf/check_edits.py <directory>` with pypdf. [PDFium checks](../../tools/e2e/pdf/check.py) run through the harness. The [pypdf page label implementation](https://raw.githubusercontent.com/py-pdf/pypdf/main/pypdf/_page_labels.py) served as a reference for the letter sequences.
- The isolated Release build completed with zero warnings and errors. 1,779 unit tests passed, including 168 PDF tests, up from 1,764 and 153. Both Chromium and WebKit passed the Lab and AOT authoring tests. Five launcher tests, 120 generated API files, forbidden API checks and third-party checks passed.
- qpdf checked 83 normal outputs plus the password-protected sample. The 112 existing artwork and 45 form checks passed separately. veraPDF, Kura and pyHanko retained their previous results. Built the PDF packages and Dnet.Docling.Rendering together.

## Thirteenth pass on 17 December 2026

Base commit `57b0a2d`. Seven medium priorities. Seven new public methods, four layout properties and extensions of existing review and linearization methods. The shared parser, shaper, renderer, form writer and existing print checks are dependencies. Count the following acceptance cases once. Earlier passes remain regression controls.

| Phase and prior boundary | New acceptance evidence | Remaining boundary |
| --- | --- | --- |
| 07. Indexed XFA edits could not resize a group inside a session. | `ReplaceRows` replaces a whole repeating group, reindexes it, recalculates and persists bound totals. One row became three with total 15, then one with total 6 after reopening. A sibling containing an ampersand survived. Bad field names and an invalid count left the view unchanged. Reset restored the original. | One uncompressed XDP stream, named root and direct repeat with scalar fields and implicit bindings. Row replacement rewrites the snapshot. Scripts can remain in dynamic output. |
| 04. Text recovery discarded page boundaries and running matter. | `PreservePageBreaks` maps changes of source page to `PageBreakBefore`. `Header` and `Footer` use the final page count. Tests cover two columns, invalid margin height and the two source pages. PDFium read both numbered footers and headings. | Text reflow can create additional pages. Single-line margins use the chosen face. Tables still become rows of text. Pictures and arbitrary floating objects are outside this path. |
| 06. XFDF used one yellow rectangle. | `AddTextMarkup` writes grouped highlights, underlines and strikeouts with explicit appearances. XFDF retained two quads, RGB and opacity for each type. PDFium verified the filled areas, empty gap and shorter second line. Non-horizontal quads and invalid opacity failed. | Up to 512 axis-aligned rectangles per mark. Custom appearances, actions, ink and arbitrary paths are outside this exchange format. |
| 09. Lossless compaction could not reduce resolution and linearization rejected outlines. | `OptimizeImages(128)` reduced the seeded 512 × 256 RGB example to 128 × 64. File size fell from 415,429 to 20,120 bytes. An odd-sized gradient checked partial block averages. Repeating the operation resized zero images. qpdf first reported an incorrect outline object count. A contiguous group and an explicit outline hint resolved it. PDFium followed both destinations. | Opt-in lossy averaging of plain and Flate 8-bit RGB or gray samples. Masks, other codecs and predictors are skipped. Linearization supports flat fit-page bookmarks. Nested outlines, forms, tags and layers remain excluded. |
| 13. Recognition output was limited to Latin-1. | `SearchableUnicodeDocument` and `BeginUnicodeOcr` share a TrueType face across pages. Greek and Cyrillic survive extraction. PDFium compared the recognized and image-only pages byte for byte after rendering. A missing glyph fails explicitly. | Provider supplies language models, order and boxes. One embeddable face must cover the text. Mixed-direction selection and other scripts need their own fixtures. |
| 12. Generic findings lacked a profile-specific archival or accessible check. | `InspectProfile` checks the generator conventions for 2a, 2b, UA-1 and X-4. Tests detect the wrong profile, missing intent, bad page parents, missing Unicode map and unembedded font. veraPDF accepted three positive samples and rejected a UA-1 file with the display-title preference removed. Kura accepted both X-4 samples. | A structural screen on reopened output. Flat parent trees, selected resources and uncompressed metadata. No conformance certificate or semantic reading-order assessment. |
| 01. Opening a full snapshot stopped at 128 MiB. | `ExtractPages` indexes seekable input through a 32 KiB window. A two-page fixture with a virtual 192 MiB first stream required at most 64 KiB of reads in .NET to extract the second page. The first page failed before allocating its payload. Tests cover stream origin, cancellation, independence, latest revision and page order. | Up to 1 GiB of seekable input. Index reads and selected streams have separate 128 MiB budgets. The index remains in memory. This does not lift the full editing or output limit. The browser test uses a synthetic stream. |

### Checks for this pass

- [Unit fixtures](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Medium.cs) and [browser fixtures](../../tools/e2e/pdf-wasm/Exports.cs) exercise the new APIs. Run `dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~PdfDocumentTests` and `tools/e2e/pdf-wasm/run.sh`.
- Use the [interop harness](../../tools/e2e/pdf/Program.cs) with the dependencies in [Reproduction](#reproduction). qpdf checked 82 outputs plus the password-protected sample, including four explicit linearization checks. The [qpdf outline hint implementation](https://raw.githubusercontent.com/qpdf/qpdf/main/libqpdf/QPDF_linearization.cc) was the interoperability reference. [PDFium checks](../../tools/e2e/pdf/check.py) inspect pixels, text, dimensions and bookmark destinations. Keep the 112 visual and 45 form comparisons separate from these new cases.
- Release build with zero warnings and errors. 1,764 unit tests passed, including 153 PDF cases, up from 1,752 and 141. Chromium and WebKit passed the AOT authoring module and lab tests. The 112 artwork comparisons and 45 clipped appearance checks passed. Five launcher tests, 120 generated API files, forbidden API checks and third-party checks passed. Built both PDF packages and their matching Docling dependencies. No new Acrobat Pro or Windows execution is claimed.

## Twelfth pass on 17 December 2026

Base commit `60babe7`. This pass tracks five requested capabilities. Count the six new public operations below and the extension of `ReplaceOccurrences` once. The existing Docling security handler, certificate and evidence checks, shaping, page assembly and compositing are shared dependencies. The previous visual runs remain regression controls. No new Windows or Acrobat Pro evidence is claimed.

| Phase and previous boundary | Implemented and checked | Remaining boundary |
| --- | --- | --- |
| 10. The editor could write encrypted files but could not open them. | `OpenEncrypted` authenticates a password and rebuilds an editable, unencrypted base. qpdf generated Standard revisions 2, 3, 4, 5 and 6 including packed objects. All five survived an edit, incremental save and independent structural check. The restricted R4 user was rejected, the owner succeeded. The R6 tests cover both passwords, wrong credentials, form values, unchanged input and re-encryption. | Requires platform crypto. The caller must explicitly re-encrypt. Signed inputs, public-key encryption, missing permissions and unsupported crypt filters are excluded. The legacy formats were used only as test inputs. |
| 08. Text replacements stopped at a show operator and fixed word edits could distort long values. | `ReplaceOccurrences` joins consecutive Tj and TJ operands while preserving numeric adjustments. `RewriteParagraph` replaces one or more positioned blocks within a caller-supplied area. Measured wrapping kept the Greek text, the lower line and the blue vector rule. Overflow and overlap with other text fail. | In-place edits require supported WinAnsi fonts and one stream. Paragraph reconstruction uses a single style, a bounded horizontal region and supplied TrueType fonts. No automatic movement of neighboring blocks or arbitrary table reflow. |
| 10. Masked exports always flattened all pages. | `RedactWords` removes intersecting whole words and writes a new graph with caller fonts. Tests cover four rotations, old attachments, foreign matches and cancellation. The vector sample contains no image, previous revision or selected text. PDFium checked the mask and blue rule. A two-page image case rasterized only page 1, using zero-based indices. | Complex pages use the raster path and are reported. This covers reviewed regions only. Check repeated text, scans, coordinates, font substitutions and rendered output independently. Original files and prior copies remain outside this operation. |
| 03. Append rejected colliding field names, separate font resources, a second tag tree or a second layer configuration. | `MergeWith` groups incoming fields under a prefix, rewrites default font references, reindexes flat tag parent trees and combines default-on layer lists. A nested field edit left the other customer unchanged. pypdf followed each parent and layer reference back to the correct page. | Both tagged sources need matching languages and supported page-level MCIDs. Arbitrary structure maps, alternate layer configurations, XFA, calculations and incoming field actions remain unsupported. Catalog metadata and name trees stay outside the page import. |
| 11. The signing callback alone did not establish the identity of the new signer or create a visible approval. | `AppendVerifiedSignature` checks the expected leaf SHA-256, full coverage, certificate path and positive revocation evidence before releasing bytes. `ReviewSignatures` exposes named revisions and timestamps. OpenSSL issued a local CA, signing and TSA credentials, CRL and CMS. Missing evidence, a mismatched fingerprint and a changed appearance failed the relevant checks. The archived signature and two seals were reported in order. Only the final seal covered the whole file. | Desktop .NET with explicit trust anchors and offline evidence. The caller controls key custody and trust policy. A visible caption and a local test CA do not establish qualified identity or public trust. Prior signatures need their own review. |

### Independent controls

- The isolated build had zero warnings and errors. 1,752 unit tests passed, including 141 PDF cases, up from 1,740 and 129 respectively. Both Chromium and WebKit exercised the AOT paragraph edit, vector removal and merge. The lab tests, five launcher checks, 120 generated API files, forbidden API and third-party checks passed. Both NuGet packages built and the worker matched the browser output.
- qpdf checked 76 normal outputs plus the password-protected sample. PDFium and pypdf independently checked the new fixtures. The existing 112 artwork comparisons and 45 clipped-text comparisons stayed exact within each renderer configuration. The veraPDF, pyHanko and Kura runs retained their existing results. The local approval caption was also inspected in PDFium.
- To reproduce, run the [interop harness](../../tools/e2e/pdf/Program.cs) with the dependencies and environment in [Reproduction](#reproduction). Set `DNET_PDF_EDIT_SAMPLES` to a new directory before the run. The harness exports only the synthetic edit and merge examples and, when supported by OpenSSL, the public signed sample. Run `python3 tools/e2e/pdf/check_edits.py <directory>` with pypdf to verify their structure. The fixture and unit cases are in [PdfDocumentTests.Editing.cs](../../tests/Dnet.NetWasm.UnitTests/PdfDocumentTests.Editing.cs).

## Eleventh pass on 17 December 2026

Base commit `7804a7c`. New scope covers the measured default PDFium form discrepancy from pass ten and a separate Windows desktop probe. Keep the existing Reader save, the original text generator, default thresholds and the four-renderer artwork suite as independent controls.

### Form text smoothing

`WithClippedFormText(trueType)` creates an interactive copy with regenerated normal appearances. Each text value clips a local color fill using `7 Tr`. Field values, text operators and Unicode mappings remain available. The static export uses the same streams. A font is mandatory because the managed preview lacks usable clipping outlines for an unembedded standard face. A preliminary fixture also exposed that matching blank fields can pass a pixel comparison. The suite now checks foreground coverage inside eight value areas, whitespace handling, extraction and a subsequent edit.

| Source and path | PDFium default MAE at 72 / 144 dpi, out of 255 |
| --- | --- |
| Standard text, unchanged control | 1.1424 / 0.7109 |
| Embedded Liberation Sans, ordinary text | 1.1258 / 0.7058 |
| Reader save, unchanged control | 1.2227 / 0.7559 |
| Clipped text, Latin, Greek and regenerated Reader save | 0 / 0 |

All 45 live/static comparisons for the new path were exact within each renderer configuration. The three pairs ran at 72, 96, 120, 144 and 216 dpi in PDFium 153.0.7999.0 default and LCD modes and Poppler. This compares two outputs regenerated from the same field values. It does not assert pixel identity with a previous font, a viewer's custom widget appearance or another engine. Regeneration can replace custom artwork and change glyph weight. The original drawing path remains the default. The 112 existing artwork comparisons passed separately.

### Windows and Acrobat Pro evidence

- The Windows x64 self-contained verifier was cross-published from macOS. The [manual Windows job](../../.github/workflows/pdf-windows.yml) runs the form measurements on a hosted Windows runner and retains a JSON report, sample pair and desktop probe. Its automated job does not run Acrobat.
- The separate `pro-windows.pdf` sample records [Adobe viewer and platform properties](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/jsapiref/JS_API_AcroJS.html) in a read-only field after the page-open and Approve actions. The verifier requires APPROVED in the saved field and exported appearance, the Pro viewer identifier, WIN and a numeric viewer version. These are self-reported properties. An edited PDF is not proof of the environment.
- Negative controls rejected the untouched probe and the actual macOS Reader save. The generated event code passed a synthetic ordering check. Both **native Windows execution and an observed licensed Pro session remain pending**. The build host had neither a Windows installation nor Acrobat Pro, and the repository reported no registered Windows runners. No workflow was dispatched or external files published.

Run the following checks from the repository root with the dependencies in [desktop validation](#desktop-validation). Each report needs a fresh output path. The historical Reader save is optional for the first command.

```sh
python3 tools/e2e/pdf/check_forms.py --report forms.json
dotnet run --project tools/e2e/pdf -c Release -- --desktop artifacts/pdf/probe
```

In Acrobat Pro on Windows open the generated `pro-windows.pdf`, check READY, activate Approve and save a separate `pro-saved.pdf` showing APPROVED. Record the observed product version and Windows build alongside the report. Validate the save separately from the native runner job.

```sh
python3 tools/e2e/pdf/check_forms.py --pro-win artifacts/pdf/probe/pro-saved.pdf --report pro-win.json
dotnet run --project tools/e2e/pdf -c Release -- --verify-pro-win artifacts/pdf/probe/pro-saved.pdf artifacts/pdf/probe/approved.pdf
```

### Release checks for this pass

The isolated suite passed 1,740 unit tests including 129 PDF cases. The lab and authoring AOT suites passed in Chromium and WebKit. All five launcher checks, 120 generated API files, forbidden API and third-party checks passed.

## Tenth pass on 17 December 2026

Base commit `c4bf274`. Two new checks address the ninth pass boundaries in phases 04 and 07. The previous 112 comparisons and browser event protocols remain unchanged.

### Forms without normal appearances

- **Reproduction.** The service order has 10 fields and 11 page widgets, zero `/AP` entries and `/NeedAppearances true`. The previous static path skipped all 11. The opt-out copy keeps the page heading and labels as a negative control.
- **Change.** `WithFormAppearances` supplies normal appearances on a private interactive copy. Static, display, print and sheet operations use the same generator on relevant pages. It reads inherited values and styles and writes clipped text, choice labels, selected rows, check and radio states, captions and quarter-turn content. A caller-supplied TrueType face covers Unicode. Missing button states can be supplied independently of the existing artwork. A second default repair produced identical bytes.
- **Controls.** Tests cover a selected button without an off state, rollover and down preservation, opt-in regeneration, cancellation, an unselected page that needs a font, omission of password and file-picker text, printing without script execution, absence of the static form tree and an unchanged source. Chromium and WebKit compare direct output with explicit repair and check Unicode after an incremental edit.
- **Scope.** Repair targets unsigned, page-linked AcroForm widgets. It does not derive XFA layout, create signature artwork, reproduce arbitrary rich text or icon styles, or infer unknown radio export mappings. Custom visual formatting may be lost with explicit regeneration. Field highlighting, focus, editing fonts and dropdown arrows remain viewer choices.

### Desktop validation

Tested locally with Adobe Acrobat Reader 26.003.22210 on macOS using synthetic files. Reader displayed the customer name including Greek text, Madrid for export value MAD, two lines, Print and Archive selected, the Paid check, the Desk radio option, four comb cells, status, button and rotated batch. Comparing the interactive and static examples exposed a square radio outline, now drawn as a circle and rechecked in Reader. At 100% the separate curves input and display copy matched in the 458 × 275 pixel page capture with zero differing RGB channels.

The scripted sample starts with DRAFT. A named function called on page open set READY. Activating Approve set APPROVED. Reader saved an incremental revision. Dnet.Pdf read both revisions and exported a static copy containing APPROVED and no DRAFT. The saved sample SHA-256 was `d704b4505360b8581c0e207b104e968c02a2a7fbc9509c7fff45ca5410bfac7a`. The hash identifies this run only. Desktop actions ran inside Reader. This test does not extend the worker's field permissions or establish Acrobat Pro, privileged automation or Windows compatibility.

| Interactive vs static, 72 / 144 dpi | Poppler | PDFium LCD | PDFium default mean absolute channel error out of 255 |
| --- | --- | --- | --- |
| Repaired order | exact / exact | exact / exact | 1.1424 / 0.7109 |
| Reader save | exact / exact | exact / exact | 1.2227 / 0.7559 |

PDFium's default form and page drawing differ in text antialiasing. Keep the two rendering modes separate. The default check requires an error below 2 at each scale. LCD and Poppler require exact matches. The independent pypdf checks inspect values, button states, font embedding and appearance streams. qpdf checks file structure.

Run from the repository root with .NET, qpdf, pdftoppm, pypdf, pypdfium2 and Pillow. Use a fresh folder for each desktop run. Preserve the Reader save before regenerating fixtures.

```sh
python3 tools/e2e/pdf/check_forms.py
dotnet run --project tools/e2e/pdf -c Release -- --desktop artifacts/pdf/desktop-forms
```

Open `interactive.pdf`, `unicode.pdf`, `static.pdf` and the curves pair in Reader. Open the generated `events.pdf`, check READY, activate Approve, verify APPROVED and save the file. The optional argument below checks that saved revision and compares its static export. The final command retains the export at a new path.

```sh
python3 tools/e2e/pdf/check_forms.py artifacts/pdf/desktop-forms/events.pdf
dotnet run --project tools/e2e/pdf -c Release -- --verify-reader artifacts/pdf/desktop-forms/events.pdf artifacts/pdf/desktop-forms/approved.pdf
```

### Release checks for this pass

The isolated solution build produced zero warnings and errors. All 1,736 unit tests passed, including 125 PDF cases. Both the lab and authoring AOT suites passed in Chromium and WebKit. The 112 earlier visual comparisons passed unchanged. The five launcher tests, 120 generated API files, forbidden API and third-party checks passed. Both NuGet packages built and the worker matched the browser output. The interop run passed qpdf, veraPDF, pyHanko and Kura checks including the negative controls.

## Ninth pass on 17 December 2026

Base commit `b5ad02c`. New cases cover a document function called from a widget in phase 07 and viewer-specific annotations and mixed stream filters in phase 04. Keep the eighth-pass static output, single-event protocol and edit-area checks as separate controls.

### Phase 07 — ordered Acrobat events

- **Previous limit.** With one worker per request, definitions from a named opening script could not be called by later handlers. The earlier API did not dispatch page or widget actions.
- **New case.** `BeginAcrobatSequence` prepares an explicit sequence for `evaluateAcrobatSequence`. A named ASCIIHex script defines a function, a page-open event updates a lexical variable, two releases on the same nested widget invoke the function and a page-close action reads a counter stored on the document. The application allows only the `number` field, one page extraction helper and one save helper. The resulting copies are `A17-1-1.pdf`, `A17-1-2.pdf` and `batch.pdf`. Chromium and WebKit repeat the sequence in a fresh worker and verify identical commands. Rejecting the final source prevents the worker from starting.
- **Controls.** Tests cover the primary widget action and additional MouseUp action, fully qualified names, page indices, the event order, missing or surplus response groups, private field omission and refusal of password and file fields. C# still requires a host policy on the whole set of proposals before releasing bytes. Consumed page and widget triggers are removed from the saved copy while the source retains its scripts.
- **Boundary.** The host chooses each event and reviews all scripts together. Shared state lasts one bounded synchronous sequence. Field values are read-only and selected explicitly. The bridge does not install Acrobat, synthesize user interactions, run persistent folder scripts or grant direct access to files, devices or the network. The browser checks run the Dnet host. Desktop Adobe Acrobat remains untested.

### Phase 04 — display copies and renderer comparisons

| Reproducible case | Before | Verified result |
| --- | --- | --- |
| `tools/e2e/docling/fixtures/annotated.pdf` | Static reconstruction drops a note without an appearance. PDFium changed 692 channels at 72 dpi and 2,445 at 144 dpi. Poppler changed 831 and 2,964. Quartz recorded no change. | `CopyForViewing` retains passive annotations and display properties. Both scales match the original within each engine. |
| Fixed-zoom, fixed-rotation stamp and quad-based highlight | The static path rejects the stamp and cannot draw the highlight without an appearance stream. | The display copy retains flags, quads and the stamp appearance. The widget and markup tests also verify removal of action dictionaries. |
| Imposed page with mixed filters | Combining streams was limited to plain or Flate content. | The shared bounded decoder joins an ASCIIHex/Flate clip with a RunLength path. The source and imposed sheet match, and the AOT preview verifies a painted pixel. |

The local run covered **11 documents, 14 pages, 2 resolutions and 4 renderers**. All 112 original/output comparisons were pixel-identical within their respective renderer. Each engine checked 28 page and scale combinations. The engines were Dnet PdfPreview, PDFium 153.0.7999.0, Poppler 26.11.0 and macOS Quartz Core Graphics. Inputs included the repository report and note, three complex graphics pages, an independently generated two-page ReportLab document, a cropped and rotated three-page table, an embedded font, the private digital reference, fixed annotations and the filtered sheet. A visual inspection of Poppler output confirmed the note icon, highlight, stamp, clipped curve and bar chart.

These results measure preservation inside each engine. Different engines may choose different fonts, hide annotations or approximate effects in the same way on both inputs. Quartz uses Core Graphics page drawing without Preview's UI. Missing widget appearances, popup and reply behavior, links, arbitrary interactive annotations and other readers still require separate evidence. Use `CopyForViewing` when viewer-drawn markup matters. The static output remains intentional for existing consumers.

### Release checks

The isolated build completed with zero warnings and errors. The unit suite passed 1,728 tests including 117 PDF cases. Both browser suites passed on Chromium and WebKit. All five launcher checks, 120 generated API files, forbidden API and third-party checks passed. Both NuGet packages built. The packaged worker matched the browser module byte for byte. qpdf checked 64 interop outputs plus the encrypted PDF. The veraPDF, pyHanko and Kura checks stayed green.

Reopen these cases only with a new source, renderer, resolution or failing event sequence. Record both the expected outcome and a reproducible baseline before changing implementation.

## Eighth pass on 17 December 2026

Base commit `fd5d007`. This pass covers document-level operation requests in phase 07 and the remaining loss of original paint data in phase 04. Previous field actions and all three reconstruction paths stay as regression controls. New inputs are generated by `CompositionFixtures` and contain no user data.

| Phase | New behavior and acceptance evidence | Remaining boundary |
| --- | --- | --- |
| 07 Document automation | `BeginAcrobatAutomation` gathers one explicit lifecycle event, including named open scripts and ordered JavaScript chains. A reviewed worker can propose saving, extracting, printing or exporting XFDF. The host can bind names of existing folder helpers to those four methods. Chromium and WebKit ran a complete four-command batch in AOT and checked the three PDF page counts and the XFDF field value. Tests reject absent approval, unbalanced scopes, bad targets, unknown operations, paths, malformed ranges, duplicate JSON keys, action cycles and late denial. A job releases a complete authorized batch once. | Host approval of the source and independent approval of each typed command are both required in the browser integration. No automatic dispatch, persistent script globals or general Acrobat runtime. The host handles files and printers. The worker is for reviewed scripts. A saved interactive copy can still carry other actions. |
| 04 Native page artwork | `RebuildArtwork` preserves page streams and resources. `ComposeSheets` reuses native forms for repeated page placements. PDFium compares every channel at 72, 144 and 288 dpi for three pages with text and Bézier clipping, nonlinear radial shading, a Coons patch, tiles, mesh, alpha, blending and knockout. A separate directly authored two-up reference matches the imposed sheet exactly. Changing DRAFT to FINAL preserves every pixel outside the edited area. Screen and print tests distinguish a transformed, selected widget appearance and a print-only stamp. | Static output drops interaction and structure. Missing appearances cannot be synthesized. View-dependent flags and some multi-stream filters are unsupported. Preserved resources can include hidden data. Exact comparisons refer to these fixtures and PDFium settings. Viewer-specific rendering, fonts and other output devices need separate evidence. |
| 04 Editable image masks | `RebuildComposition` keeps an independent soft mask at its own resolution. A 5×1 mask over a 1×1 RGB image previously collapsed to the first sample. The rendered interior of the transformed image now matches every source channel at all three scales. | Combining two alpha sources still uses one sample grid. Reconstructed meshes, curves and color conversions retain the seventh-pass limits. |

### Regression measurements

- PDFium on the same local digital page at 72 dpi measured 5.086/255 for supplied fonts, 1.214/255 for recovered fonts, 1.004/255 for reconstructed marks and **zero differing channels** for native artwork. The native output retained 348 words from 73 blocks with a maximum measured edge delta of 0.00000 pt. The harness asserts exact equality for this path.
- At the second sheet position, duplicating the first raster in memory differed from native PDF drawing by one level in 2, 10 and 7 channels at the three resolutions. The differences were in the translated text clip. `curves-reference.pdf` paints the source operators directly at both positions, independently of the sheet implementation. Compare every sheet pixel to that reference and the first placement to the original page. No numeric tolerance was added.
- Release built with zero warnings and errors. The isolated suite passed 1,716 unit tests including 105 PDF cases. Both AOT suites passed in Chromium and WebKit, along with five launcher tests. The generated API check covered 120 files. Forbidden API and third-party checks passed. Both NuGet packages built and the packaged worker matched the browser build byte for byte. qpdf checked 64 outputs plus the encrypted PDF. The veraPDF, pyHanko and Kura checks stayed green.
- Keep the previously accepted field sequence, typography, print and signature checks closed unless a new fixture fails or a new metric is selected. Reopen exact rendering only with a source PDF, viewer, scale, expected output and measured difference. For automation, record the event, reviewed source, host policy and expected outputs.

## Seventh pass on 17 December 2026

Base commit `f129f1e`. Only phase 04 paint ordering and phase 07 Acrobat field behavior were reopened. The previous font and raster reconstructions remain measurable controls. New synthetic inputs live in `tools/e2e/pdf/CompositionFixtures.cs` and contain no user data.

| Phase | Acceptance evidence | Limits |
| --- | --- | --- |
| 04 Native composition | `RebuildComposition` recreates marks in paint order. PDFium checked a foreground rectangle over both original and revised text, a clipped gradient, a stroke, an alpha mask and a Multiply knockout group at 72 and 144 dpi. Eight sampled RGB triples match the reference exactly at each scale. A second page checks two vector tiles, an even-odd hole, a mesh and a rotated soft-masked image within two channel levels. Managed tests also check vertical origins 18 pt apart and reject a replacement with an incorrect cell count. | Static output depends on the managed reader. Curves can become segments, mesh patches are tessellated, gradients use 256 RGB samples and image masks can be resampled. Editing text that defines a clipping path is rejected. Original font permissions still apply. |
| 07 Acrobat field actions | `BeginAcroFormScripts` processes text-field commit, validation, ordered calculation and display formatting on a private copy. Chromium and WebKit executed the fixture scripts through the opt-in worker. The invoice stores 1506.00 and displays $1,506.00. Tests cover a rejected transaction, read-only totals, cross-field reads, relative XFA lookup, preset message replies, range and decimal rejection. Password and file fields, unrelated actions and action chains are rejected before the first script request. | This is a field host. Privileged viewer commands, document-level JavaScript, persistent script state, arbitrary writes to other fields and full Acrobat formatting and UI behavior are excluded. The host can see the full scalar snapshot. Use only with reviewed scripts and trusted documents. A completed copy may retain unrelated actions. |

### Regression measurements

- PDFium compared all three reconstructions to the same local PDF in one run at 72 dpi. Mean absolute channel differences were 5.086/255 for supplied fonts, 1.214/255 for source fonts with a raster underlay and 1.004/255 for native composition. The last change reduced this error by 17.3% on that file. All three kept 348 words across 73 source blocks. The latter two retained the same 0.00007 pt maximum edge delta.
- The previous method explicitly rejects the translucent outlined text fixture. The new path must retain that stroke, keep the overlay in front of replacement text and introduce no page image on the vector-only sample. The invoice total is a read-only field, so verify its saved value through form metadata and its formatted appearance separately. Preserve these controls and reopen a case only for a failing fixture or a new metric with a recorded baseline.
- Release built with zero warnings and errors. The final unit run passed 1,697 tests including 86 PDF tests. The lab and authoring AOT scenarios passed on Chromium and WebKit, as did the five launcher tests. Both packages built and the embedded worker matches the tested module byte for byte. The generated API check, forbidden API check and third-party inventory passed. qpdf checked 53 outputs plus the password-protected file. The previous veraPDF, pyHanko and Kura checks remained green.

## Sixth pass on 17 December 2026

Base commit `45327a1`. Only phase 04 visual fidelity and phase 07 external JavaScript were reopened. The previous reconstruction and managed evaluator remain available as controls. The print and signature paths are unchanged.

| Phase | New behavior and evidence | Remaining boundary |
| --- | --- | --- |
| 04 Source typography | `PdfPreview.RebuildWithSourceFonts` retains eligible static TrueType subsets, glyph IDs, original advances, transforms and Unicode. The synthetic bold sample matches PDFium pixels at 72 and 144 dpi. Replacing the second word changes the extracted text and its pixels while the first word keeps identical ink. Clearing the caller's input buffer leaves the preview usable. | Source font reuse requires trusted input and permission to embed. Edits and unsupported words use supplied faces. Rasterized artwork, overlapping elements, vertical text and complex compositing still limit exact reconstruction. This is not a redaction operation. |
| 07 External JavaScript | `BeginXdpScripts` and `BeginXfaScripts` provide bounded request/response batches. The optional browser module runs approved JavaScript in a temporary worker. Two repeated rows, a forward dependency, change and validation events, a class, destructuring, a regular expression and an array reduction yield 38.50 in Chromium and WebKit. Tests cover refusal by default, missing DOM globals, timeout, cancellation, frame disposal, cyclic dependencies, mixed FormCalc, failed validation and a bound revision. | Use only trusted scripts. The host sees all field values. Scripts must be synchronous and repeatable. Only scalar field events and a subset of XFA node access are supported. The adapter does not implement the Acrobat host or isolate hostile code with a memory quota. Dynamic saves retain scripts and history. |

### Regression measurements

- The local one-page PDF has 73 blocks and 348 words. At 72 dpi the same PDFium run measured mean absolute channel differences of 5.086/255 for supplied faces and 1.214/255 for original faces, a 76.1% reduction. All 348 words survived. Maximum word edge drift decreased from 0.00443 to 0.00007 pt. This is a result for one file. No private input or output was added to the repository.
- The two-word synthetic case is a required pixel comparison independent of local files. The optional local check measures both paths against the original. Reopen these cases for a failing assertion, a new document with a measured discrepancy or a deliberate change in the target metric. Preserve the same resolution, reader and comparison area.
- An isolated Release build of the base plus the PDF changes passed with zero warnings and errors. All 1,688 unit tests passed, including 77 PDF tests. The lab and authoring AOT scenarios passed on Chromium and WebKit. Five launcher tests, the 120-file API check, forbidden API check and third-party inventory passed. The package includes `browser/xfa-worker.mjs`. qpdf checked 46 outputs plus the password-protected file. PDFium, pyHanko, the three prior veraPDF profiles and the two Kura X-4 checks with negative controls passed.

## Fifth pass on 17 December 2026

Base commit `04b995b`. This pass covers only the three previously identified gaps. No earlier passing fixture was replaced. The regression conditions below define when to reopen each case.

| Phase | Acceptance evidence | Limits |
| --- | --- | --- |
| 04 Reconstruct existing pages | RebuildLayout recovers positioned, selectable words, table cells, orientation, clipping and colors with an image underlay. An edited numeric cell at its original coordinates, a rotated page and a red background sample passed PDFium. ReflowLayout rebuilds paragraphs and repaginates table rows in reading order. | Substituted faces and flattened background graphics can change appearance. Overlapping artwork, vertical text, complex text compositing, form behavior and signatures are outside the fixed editor. Logical reflow excludes images and repeating margins. |
| 07 JavaScript calculations | The C# evaluator handles local variables, arithmetic, conditions, counted loops, row lookup, formatting and bounded string and math methods. Indexed values recalculate through FormCalc after a revision. Exact-source handlers permit application-defined functions. The browser test invokes a precompiled JavaScript function with a scalar from the managed evaluator. | The supported script language is finite. Arbitrary embedded JavaScript, the Acrobat object model and arbitrary host calls are excluded. Application handlers are trusted code. Dynamic saves retain the script packet. |
| 12 External PDF/X-4 check | BentoPDF Kura 1.4.1 checked the unchanged raster and vector outputs at level x4. Both passed with zero findings. Removing the rendition attribute in equal-length negative controls produced XMP_NONCONFORMING in both. The wrapper checks the engine verdict, exit code and SHA-256 before and after each run. | These are independent file-specific preflight results. They provide no accredited certification for the library, other files, color accuracy, resolution or the target press. |

### Recorded failures and measurements

- Kura first rejected the raster fixture because the shared XMP writer omitted `xmpMM:RenditionClass`. The writer now emits the default rendition and InspectPrint flags a missing or blank value. The automated test intentionally changes the property name without shifting cross-reference offsets.
- A local one-page fixture exposed a missing U+A78F glyph in the replacement face. Rebuild and reflow can now trace a standalone source outline into a bounded Type 3 glyph with a Unicode map. A synthetic fixture preserves this regression without storing any private document. The local input yielded 73 blocks and all 348 words round-tripped. The greatest difference between corresponding word box edges was 0.00443 pt against a 0.1 pt tolerance. PDFium measured a full-page mean absolute channel difference of 5.086/255 at 72 dpi. This visual measurement is a baseline.
- An isolated Release build of the base plus this patch passed with zero warnings and errors. All 1,683 unit tests passed including 72 PDF document tests. The lab and authoring scenarios were exercised on Chromium and WebKit. The five launcher tests, generated API check, forbidden API check and third-party inventory passed. qpdf checked 42 outputs plus the password-protected file, including the two optional local layout copies. PDFium checked text, geometry and pixels. The three prior veraPDF profiles and offline pyHanko signature checks remained green.

## Fourth pass on 17 December 2026

Base commit `5708bdf`. This pass extends 04, 07 and 12 only. Earlier fixtures remain regression checks. New cases live in `PdfDocumentTests.Advanced.cs`, the standalone AOT authoring module and the temporary interop corpus.

| Phase | New acceptance cases | Remaining boundary |
| --- | --- | --- |
| 04 Layout | FlowRichText composes mixed faces, point sizes and CMYK colors with grapheme fallback, positioned combining marks, embedded fonts and logical line text. Two columns, a clear gutter, heading grouping, a 3+2 line split and short body paragraphs are checked. | Newly authored paragraphs only. Contextual shaping runs within a piece. Full script coverage, arbitrary page reconstruction, floating objects and automatic hyphenation remain outside this composer. Widows and orphans are best effort for oversized groups. |
| 07 Forms | OpenXdpSession accepts combined or separate XML packets. OpenXfaSession reopens a dynamic PDF. Two edits change the total from 10 to 18 to 15. A rejected batch preserves the view. Reset, bound incremental output, repeat counts, local expressions, visibility, choice codes, line breaks, three-page continuation and Unicode captions and values have fixtures. | The bounded evaluator accepts recognized expressions only. Unsupported scripts fail during import. The dynamic revision retains previous values and original packets. Only existing unambiguous dataset leaves can be updated. Multi-page field fragments become page content in the static view. A caller-supplied embeddable face is required outside printable Latin-1. |
| 12 Standards | PdfPressDocument authors native CMYK print pages with selectable text, images, vector fills, Separation tints, transparency and overprint. InspectPrint checks selected structure on reopening. A damaged ICC signature is flagged. pyHanko parsed both outputs and compared the ICC payload to the supplied printer file. PDFium checked text, boxes and rendered ink. | The native path creates new artwork. PrintCopy still flattens existing PDFs. No dedicated ISO 15930-7 preflight was installed. No claim is made for arbitrary conversions, ink limits, image resolution, plate output or certification. |

### Evidence and regression policy

- A page with 14 lines of notes expands to three sheets and contracts back to one after replacement. The static export omits the XFA packet. The dynamic export reopens and recalculates. Dedicated tests reject an unhandled script and a DTD. The browser test uses a synthetic lookup table. The desktop print test uses the local CMYK printer profile.
- The column test measures actual dark pixels in both columns and an empty gutter. DeviceCMYK black can render above zero in RGB. The grouping fixture requires space for a complete three-line body when two lines are required on both sides of a break.
- The existing invalid-bleed regression caught a lost guard while sharing the two print paths' input checks. Restoring its original validation order preserved the contract. Do not reopen these cases without a failing document or an explicit change to the acceptance criteria.
- The Release build passed with zero warnings and errors in an isolated export of the base plus this change. All 1,665 unit tests passed, including 54 PDF document tests. Chromium and WebKit exercised the lab and the dedicated authoring module. Five launcher tests passed. qpdf accepted 38 generated files plus the password-protected copy. PDFium checked rendered content and pyHanko inspected the CMYK fixtures. The existing veraPDF PDF/A-2a, PDF/A-2b and PDF/UA-1 checks passed separately. API regeneration and checks, forbidden API checks and the third-party inventory passed.

## Third pass on 17 December 2026

Base commit `0ad1559`. This pass supplies the baseline for all other phases. Previous passes are retained for comparison. Each row identifies the added scope and a boundary for future work. Do not reopen a tested case without new evidence.

| Phase | Added and verified | Remaining scope |
| --- | --- | --- |
| 01 Objects | Index generation numbers across updates. Reject a mismatch between the revision table and the object header. | Ambiguous trailers and missing object bodies cannot be recovered reliably. |
| 02 Save | PreserveReferences keeps object and generation numbers in references, headers and xrefs. qpdf accepts the rewrite and a subsequent edit. PDFium reads the change. | Full and Compact still renumber intentionally. Only incremental saves retain physical offsets. |
| 03 Pages | Prune nested widget siblings and rebuild simple MCID parent trees in selection order. Allow a complete layer configuration into a layer-free target. | Nested structure roles, partial layer imports and merging unrelated form resource dictionaries remain restricted. |
| 04 Layout | FlowText paginates embedded TrueType paragraphs using the shared Docling shaper. Mixed Hebrew, digits and English survive extraction and rendering. | One face per flow. Unsupported clusters are rejected. This is not arbitrary rich-text reflow. |
| 05 Lab | Navigation can be bound and disposed independently. The AOT scenario exercises zoom, web optimization, recognition, downloading and undo. | Lab editing commands remain application-specific. OCR assets are optional. |
| 06 Review | XFDF exchange preserves text, authors, same-page replies and single rectangular highlights. Tests reject a reference cycle and DTDs. | Custom geometry, styles, actions and other annotation types are excluded. |
| 07 Forms | ImportXdp and ConvertXfa lay out repeating rows, apply indexed edits, recompute totals and export a static AcroForm with a field map. A fixture edits 3 to 10 and verifies the new sum of 17. | The supported Docling subset is used. Calculations freeze during conversion. Arbitrary scripts do not run. Review multiline appearances. |
| 08 Content | Match text split across literal and hex strings in a TJ array. Tests preserve the numeric adjustment and unrelated arrays. | Matches do not cross separate operators or text objects. |
| 09 Optimize | SaveLinearized produces both cross-reference sections and hint tables in C#. qpdf --check-linearization passed single-page, multipage and shared-resource cases. Compact additionally compares differently compressed simple images with a 32 MiB decoded comparison budget. | Linearization rejects complex catalog dependencies. No lossy compression is performed. |
| 10 Protection | FindPhrase returns whole-word regions for contiguous phrases on one page. Checked that matching stops at page boundaries. OCR copies can be searched and reviewed before masking. | A match is a suggestion. The operator must verify coverage. The masked export deliberately discards all original text and objects. |
| 11 Signatures | CAdES approval with an embedded signature timestamp, DSS, CRL, document timestamp and renewal. pyHanko 0.38.2 returned AdES-LTA OK offline with CRLs required, a verified evidence-record timestamp and a trusted signature timestamp. Altering the signed amount returned HASH_FAILURE. Missing revocation evidence is rejected. | Local test CA only. The caller supplies certificates, TSA, trust policy, evidence renewal and signing keys. No qualified identity, public trust list or blanket conformity claim. |
| 12 Standards | PrintCopy converts rendered sRGB to a caller-supplied CMYK press profile, embeds it and writes PDF/X-4 metadata, TrimBox and BleedBox. qpdf and PDFium verified the structure, page count, trim, bleed and rendered ink. The three prior veraPDF profiles still pass. | No dedicated PDF/X preflight was available. The raster copy loses spot colors, overprint, text and structure. Confirm the press profile, artwork and resolution before production. |
| 13 OCR | Spanish and English Tesseract.js run in a local browser worker. The managed TSV bridge checks confidence, page order, word limits and coordinates. Chromium and WebKit downloaded searchable raster copies. | Recognition is provided by optional lab dependencies. The PDF packages stay managed. The new text layer accepts printable Latin-1. Verify recognition quality on the target scans. |
| 14 Interoperability | 1,655 unit tests including 44 PDF document tests, two AOT browser scenarios, five launcher tests and 33 generated files checked by qpdf plus the encrypted copy. Full Release build passed with zero warnings and errors. API, third-party and forbidden-API checks passed. | Results cover these test documents and environments. |

### Evidence behind changes

- The first nonzero-generation hand-built input lacked page resources. qpdf reported a repair. The fixture now supplies the required dictionary and both outputs pass without repair.
- Document timestamps alone passed the older byte-coverage check. The new independent AdES validation reported SIG_CONSTRAINTS_FAILURE for an absent CMS signature timestamp. AppendTimestampedSignature adds the RFC 3161 attribute without changing the signed attributes. A second check reported NO_POE until the harness included the complete certificate set in the sealed DSS. Trust is still supplied separately. SealArchive requires a verified signature timestamp. The negative control corrupts a byte of the signed text.
- The same allocation workload now measures 177,352 bytes per Save() and 9,728 per Save(Stream.Null). The published lab WASM is 7,071,596 bytes before HTTP compression. Optional OCR assets occupy about 13 MiB on disk and load on demand. These observations do not reopen earlier performance work.

## Second pass on 17 December 2026

Base commit `1df9e4d`. Each row records a new acceptance case. The first-pass evidence below remains the baseline. A passing case stays closed unless a reproducible failure, changed requirement or explicitly selected measurement justifies reopening it. Remaining boundaries are separate work.

| Phase | New evidence | Remaining boundary |
| --- | --- | --- |
| 01 Objects | Escaped names, duplicate aliases, nonzero generations and mismatched references are exercised. RebuildIndex restores an unsigned classic file missing its final startxref and EOF. qpdf and PDFium reopen the result. | Multiple revisions with nonzero generations, lost objects and ambiguous trailers are rejected. |
| 02 Save | PreserveNumbers round-trips sparse IDs with a free list. qpdf accepts a rewrite after page removal. | Rewritten generations normalize to zero. A rewritten file has new physical offsets. |
| 03 Pages | Selected form widgets and their resources follow their pages. Merging matching flat Dnet.Pdf forms works. Duplicate names fail before mutation. | Nested fields, incompatible form resources, tags, layers and XFA imports are rejected. |
| 04 Layout | Aligned, justified, bold and colored boxed paragraphs check fit before painting. Weighted cells wrap across pages with repeated headings. Tagged exports use actual TrueType advances. | No automatic bidirectional shaping or general rich-text reflow. |
| 05 Lab | Reusable PdfViewer, wrapped page search, substring replacement, undo and redo with a shared limit of 12 snapshots and 32 MiB. Browser checks include keyboard redo, branching and mobile width. | Viewer state and rendering are reusable. The toolbar remains specific to the sample. |
| 06 Review | Reply targets survive an incremental round trip. Parent removal is blocked until replies are removed. | XFDF exchange covers field values only. Annotation interchange is separate. |
| 07 Forms | Checkbox appearances, choice widgets, selected-page XFDF fill, duplicate field and DTD rejection. qpdf accepts the subset revision. | Flat scalar values only. No XFA designer or script execution. |
| 08 Content | Bounded substring replacement within WinAnsi Type 1 and TrueType strings including TJ arrays and quote operators. Tests preserve kerning offsets, other arrays and unrelated pages. | No cross-string replacement, reflow or removal of historical copies. |
| 09 Optimize | Three equal RGB payloads, two at 64 × 64 and one at 32 × 128, save over 12,000 bytes. Decoded page pixels match on all three pages. qpdf linearized input rewrites successfully. | Sharing requires matching parameters and exact Flate bytes. The writer does not produce linearized output. |
| 10 Protection | FindWords suggests review boxes. MaskedDocument rasterizes all pages. Pixel checks cover 0, 90, 180 and 270 degrees and compare an untouched page. | Discovery is limited to extracted words. Visual review is required. Text, structure and signatures are discarded. |
| 11 Signatures | Two detached approvals and a subsequent RFC 3161 document timestamp preserve earlier prefixes. OpenSSL checks the local TSA token. Docling checks integrity and coverage. All ten signed corpus documents remain read-only in ordinary editing. | Test keys are ephemeral. Issuance, trust, revocation policies and end-to-end PAdES-LTA conformance remain external. |
| 12 Standards | veraPDF 1.30.4 passes three generated fixtures, raster PDF/A-2b, tagged PDF/A-2a and PDF/UA-1. PDFium recovers accented, Greek and euro text in the two embedded-font copies. | These are file-specific machine checks. Review font permissions, language, reading order and visual semantics. No general conversion to PDF/UA or PDF/X. |
| 13 OCR | SearchableDocument preserves blank results and honors cancellation. A locally trained template recognizer reads scaled scan digits and reports identical glyph templates as ambiguous. | Separated, high-contrast symbols in known typefaces only. General recognition still needs a provider. |
| 14 Interoperability | 21 generated files passed qpdf plus the encrypted copy with a reader password. PDFium checked repair, linearized input rewrite, masks, tagged text, page counts, OCR and the timestamped document. | Controlled corpus. No extrapolation to arbitrary PDFs or public trust stores. |

The Release solution built with zero warnings and errors. All 1,644 unit tests passed, including 33 PdfDocumentTests. Chromium and WebKit passed the AOT lab scenario. All five launcher tests passed. The generated API check covered 120 files and the forbidden API scan passed. The published lab WASM measured 6,951,417 bytes before HTTP compression. PDFium independently located each of the five original digits and confirmed that the corresponding center pixels in the reviewed copy are black.

The initial corpus inventory counted eleven PDFs. Ten are signed and the eleventh is an unsigned report. The test now checks the signed set for write protection and separately rewrites the report. The same allocation workload still reports 177,344 bytes for Save() and 9,720 for Save(Stream.Null). No further optimization pass was opened for that measurement.

## First-pass scope at `1df9e4d`

| Phase | Acceptance case | Baseline status |
| --- | --- | --- |
| 01 Objects | Inspect catalog, pages, revisions and inherited geometry | Partial. Bounded reads from byte spans and seekable streams, object keys, references, encoded streams and inherited boxes. Reuses Docling. No general repair, nonzero generations or escaped dictionary keys. |
| 02 Save | Reopen full and incremental output, preserve the original prefix | Partial. Full and incremental round trips. Reject signed inputs and linearized append. No preservation of physical object numbering on rewrite. |
| 03 Pages | Merge, split, move, rotate and crop with shared resources | Partial. Assembly, duplication, internal links, flat bookmarks, attachments and bounds. Reject forms, tags, layers and dangling page destinations when importing. |
| 04 Layout | Paginate a report, repeat table headings and page numbers | Partial. Latin-1 Courier reports with wrapping and repeated headers. No rich layout or auto-sized cells. |
| 05 Lab | Run C# in a browser and download edited pages | Partial. AOT worker and six-sample launcher on port 8770. One undo. No reusable viewer component yet. |
| 06 Review | Persist and reopen standard annotations | Partial. Notes, highlights with explicit appearances, links and removal. No threaded review or XFDF. |
| 07 Forms | Create a form and fill it | Partial. Create text widgets, fill with existing Docling revision writer and flatten visible pages to images. No general designer or new XFA engine. |
| 08 Content | Edit page marks and save a new document | Partial. Draw selectable text, images, clear page marks and replace complete WinAnsi Type 1 Tj operands. No general paragraph reflow. |
| 09 Optimize | Reduce repeated streams and measure sizes | Partial. Flate when smaller, exact repeated page command sharing, reachable-object rewrite and shared resources within an import. No linearization. |
| 10 Protection | Encrypt output and remove sensitive content from an exported copy | Partial. AES-256 R6 output on .NET and single-page raster mask. No automatic discovery of sensitive material. |
| 11 Signatures | Verify detached signature byte coverage | Partial. Detached CMS callback with one invisible field. No timestamp issuance, multiple signatures or PAdES certification. |
| 12 Standards | Report specific document issues without certifying conformance | Partial. Generate tagged headings and paragraphs with MCIDs, a parent tree, language and XMP. Check geometry, title, language, tags, XMP, actions and output intent. No PDF/A, UA or X certification. |
| 13 OCR | Consume local recognition results on a scan | Partial. Grayscale and threshold input, provider bounds, one-page searchable export. Provider must supply recognition. |
| 14 Interoperability | Compare independent readers, AOT, resources and failure paths | Partial. qpdf, PDFium, OpenSSL, .NET and two browser engines on controlled inputs. No market-wide compatibility claim. |

## Design inputs

[Ben Bowen's TinyFFR notes](https://benbowen.blog/post/advanced-csharp-used-to-make-tinyffr) and [TinyFFR](https://github.com/Egodystonic/TinyFFR) suggest spans, bounded reuse and caching. Keep ownership explicit. Do not retain native pointers or pin the WASM heap. Validate any speed claim against the same input and build.

## First measured run

- P01–P04 and P06–P13. Nine PdfDocumentTests passed. The mixed sample keeps an external PDF fixture and a generated report separate.
- P05. Upload initially depended on a file chooser click. Set the default operation to open and test upload directly. A malformed header caused a managed exception diagnostic in both browsers. Reject it before the worker. Chromium and WebKit then passed the full edit, undo, download, reopen, invalid input and mobile checks.
- P14. The three-page 36,504-byte report allocated 177,336 managed bytes per byte-array save and 9,712 when streamed to Stream.Null. Five warmups and 30 measured saves on .NET 10. Stream.Null excludes destination storage and I/O. Compare allocation only. This is a baseline, not a before/after speedup.
- qpdf read the report, object-stream revision, compact copy, filled form, masked image, search layer, encrypted and signed copies. PDFium checked rotation, search text and mask pixels. OpenSSL supplied temporary detached CMS. Docling verified integrity and whole-file coverage. No key or certificate is saved in this repository.

## Verification on 17 December 2026

| Change | Evidence | Reopen only when |
| --- | --- | --- |
| P01–P03 input and assembly | Stream origin, bounds, cancellation, incremental prefix, geometry, binary attachments and remapped destinations pass. | Another reference format or a failing fixture is available. |
| P04–P05 reports and preview | Repeating headers and page counts pass. The preview previously inherited the converter's empty-text failure. A blank page now renders as white and extracting it still reports no content. | A supported visible page differs, or the document layout specification changes. |
| P06–P09 editing | The compact writer shares identical commands after comparing the bytes. A test replaces one copy and verifies that the other keeps its original text. Flate, notes, highlights, fields, multiple-page flattening and cancellation pass. | New font encodings, field types or measurable output targets are selected. |
| P10–P13 protection and access | The provider fixture supplies recognition results. PDFium checks searchability and rendered mask pixels. qpdf reads the tagged document and Docling recovers the heading, paragraphs and parents. | New independent evidence or a defined compliance profile is available. |
| P14 integration | 1,626 unit tests passed, including 15 PdfDocumentTests. Chromium and WebKit passed the AOT edit and download flow. All four launcher tests passed. A standalone package consumer rendered a rotated page at 842 × 595. | Any check fails or the supported runtime changes. |

The full Release solution built with zero warnings and errors. After adding blank-page handling the affected projects were rebuilt and retested. The final lab WASM measured 6,916,231 bytes before HTTP compression. The same allocation workload measured 177,344 bytes for Save() and 9,720 for Save(Stream.Null). This small difference against the first run is recorded without reopening the metric. The comparison excludes stream destination storage and is not a browser heap benchmark.

## Reproduction

Run from the root with the repository SDK, browser test dependencies, qpdf and OpenSSL 3 with CMS and timestamp support. Run `npm ci` before publishing for the OCR scenario. Use an OpenSSL build with `cms -no_signing_time` for CAdES issuance. Set `DNET_PYHANKO` to an absolute Python interpreter with pyHanko 0.38.2 for the independent offline AdES check. Set `DNET_CMYK_ICC` to the absolute path of a CMYK printer profile for the print test. When both ICC and pyHanko are configured the harness checks native and raster print resources. Optionally point `DNET_PDFX_PREFLIGHT` to a trusted local executable that accepts one absolute PDF path and exits nonzero on any PDF/X-4 failure. Set `DNET_VERAPDF` to an absolute veraPDF CLI path with Java available to enable all three external profile checks. Without this variable the harness generates the files and skips profile validation. Pass an absolute Python interpreter with pypdfium2 to enable the additional independent reader. Omit the argument for the qpdf and OpenSSL checks alone.

```sh
dotnet build DnetNetWasm.slnx -c Release
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
samples/DnetPdfLab/test.sh
tools/e2e/pdf-wasm/run.sh
python3 -B tools/e2e/test_run_samples.py
dotnet run --project tools/e2e/pdf -c Release -- "$(command -v python3)"
dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release -- --check
```

For the multi-renderer comparison, run `python3 tools/e2e/pdf/check_visual.py` from the root with ReportLab, pypdfium2, qpdf, Poppler's `pdftoppm` and the repository SDK. On macOS it also compiles a temporary Core Graphics comparator with `swiftc`. Use a working Fontconfig configuration for Poppler. Ten documents are reproducible without private data. Set `DNET_PDF_LAYOUT_FIXTURE` to an optional trusted digital PDF to include it in the same temporary run. The script compares every page at 72 and 144 dpi, fails on missing engines or changed channels and deletes its temporary copies. Run it on bounded documents suitable for full-page rendering.

For the dedicated print check, set `DNET_KURA` to an absolute Kura CLI path and `DNET_PDFX_PREFLIGHT` to `$PWD/tools/e2e/pdf/check_pdfx.py`. The [Kura CLI](https://github.com/alam00000/bentopdf-kura) is an external test tool. Version 1.4.1 was used locally. Set `DNET_CMYK_ICC` as above. The wrapper invokes `--check --level x4` without conversion. Optionally set `DNET_PDFX_REPORT_DIR` to an absolute output directory to keep the two generated press examples and JSON evidence. Each run replaces those four files. The ordinary harness skips this check when no preflight is configured.

Set `DNET_PDF_LAYOUT_FIXTURE` to the absolute path of a local digital PDF to run the optional word and geometry comparison and measure all four output paths in PDFium at 72 dpi. The native-artwork path also requires pixel equality, so use a static reference with reproducible fonts and appearances. Its copies are generated in the harness temporary directory and removed on exit. The press report option only saves the two generated press examples. The position comparison requires extractable words and a stable one-to-one mapping.

The optional desktop harness creates temporary signing and timestamp certificates and deletes the temporary directory on exit. Test-only credentials never protect user files. The browser build has no qpdf, OpenSSL, Python or external OCR dependency. The packages need the matching Dnet.Docling build because the PDF object index is shared internally.
