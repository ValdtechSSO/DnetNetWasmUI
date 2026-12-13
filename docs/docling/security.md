# Dnet.Docling stability and security ledger

The 2026-12-13 review starts from `08cb2a8`. Look up the input, failure and control here before starting work. Keep each closed entry closed unless a regression is reproduced or the scope is explicitly extended. Record the new evidence, target and revision before reopening. Running tests leaves the entries closed. The [WASM performance ledger](performance.md) and its thresholds are unchanged.

## Closed checks

| ID | Boundary | Change | Regression evidence |
| --- | --- | --- | --- |
| S01 | Package directory | Reject duplicate ordinal names, absolute paths, empty interior segments, dot segments, backslashes, colons and NUL. Keep explicit directory entries and legitimate relative relationship targets. | Seven invalid names in `Package_rejects_duplicate_or_ambiguous_names`, directory and relative relationship fixtures. |
| S02 | Package payload | Check the length and CRC-32 of each consumed XML or binary part before returning it. | Corrupted central-directory checksums on well-formed DOCX XML and PNG payloads, then successful reads on the same stream. A damaged XLSX followed by its intact copy in the Lab. |
| S03 | XML tree | Keep the 750,000 reader event limit and depth 80. Bound attributes separately at 750,000 per part and 1,024 per element. | 1,024 attributes accepted and 1,025 rejected. The public DOCX with SHA-256 prefix `0c6dfd05` has 396,545 attributes in its main part. A shared node and attribute counter rejected it and was discarded. |
| S04 | Markdown | Charge every piece against 32 Mi UTF-16 code units before returning it, including separators, heading markers and Base64 data URLs. | `Markdown_checks_the_final_block_including_separators_and_heading_markers` exceeds the limit by one code unit in both heading modes. |
| S05 | Table and benchmark CSV | Quote and prefix formula-like table values with an apostrophe in the Lab. Keep ordinary signed decimals numeric. Guard benchmark filenames. Preserve the library's raw CSV contract. | Browser downloads check expressions, quotes, full-width signs, signed decimals and alternate separators. `Raw_csv_preserves_formula_like_text` checks the library. |
| S06 | Image ZIP | Generate a flat numbered name and select an extension from the image type. Limit the archive to 10,000 images and 64 MiB of source bytes. | Both browsers inspect the downloaded ZIP's full entry name. |
| S07 | Worker lifecycle | Check file, vocabulary and batch limits before reading. Stop an opening conversion, drop partial batches, handle worker and message errors and discard stale previews. | Cancel an upload and reopen in the same tab. Convert a batch containing a damaged DOCX, then download a fresh ZIP. Check export controls and the strict content security policy in both browsers. |

## Verification

Run the following checks from the repository root with the pinned public corpus already cached. Use the same input manifest on both revisions.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release
bash samples/Dnet.NetWasm.DoclingLab/test.sh
bash tools/e2e/docling/run.sh
python3 tools/e2e/docling-quality/public.py artifacts/docling/validation/corpus --full
bash tools/check-docling-package.sh --version 1.1.0
```

Ten package cases failed before S01–S03 and passed after the changes. The Release suite passed 981 tests, including 529 Docling cases. The public corpus passed 1,000 conversions with the same per-document counts of pages, images, tables, blocks and chunks and the same warning codes as the reference run. The 100 documents with compatibility warnings remain covered by the [acceptance matrix](acceptance.md). Structural counts do not measure pixel or text equality.

The AOT Lab passed in Chromium and WebKit. All six scale checks passed against the existing memory thresholds and output fingerprints. The separate AOT smoke test, public API check, forbidden API check, third-party checks, reproducible package build and local consumer passed. Validation used a copy of the branch with only the Docling changes applied to keep unrelated working-tree edits out of the results.

## Scope

- ZIP checks cover names and the data actually read. Skipped payloads remain unverified. CRC-32 detects corruption and provides no proof of origin.
- CSV import rules differ across spreadsheet applications. Import untrusted columns as text. Saving and reopening can change the protection applied by the Lab. See [OWASP guidance on CSV injection](https://owasp.org/www-community/attacks/CSV_Injection).
- Worker cancellation discards the active opening operation. It does not impose a deadline on synchronous library calls. Input and output limits do not bound total process memory. This review covers the listed cases and provides no independent security certification.
