# Dnet.Docling

Convert documents and prepare retrieval chunks locally on .NET 10 and NetWasm AOT. The converter uses the .NET base class library. It makes no network requests and requires no Python runtime, OCR, ML models or native document parser. The optional browser sample adds separate tools for image conversion, PDF display and reference comparisons.

## PDF rendering

Reference the optional [Dnet.Docling.Rendering](../Dnet.Docling.Rendering/README.md) project for page rasters, region rendering and bounded caching on .NET and NetWasm.

```csharp
using Dnet.Docling;

var document = DocumentConverter.Convert(bytes, "document.pdf");
var image = document.RenderPage(1, scale: 2);
byte[] png = image.ToPng();
```

The converter uses PDF widths when supplied, then Base 14 metrics for known standard faces and aliases. The numeric width and symbol data comes from PDF.js 6.5.438 (Mozilla Foundation, Apache-2.0, see PDFjs-LICENSE.txt). For missing outlines use `DocumentConverter.ConvertPdfWithFonts` with a dictionary of local TrueType font bytes by face name. Vertical cells survive extended JSON. Explicit reversed-character spans keep visual order in positioned words and logical order in the extracted block.

## Convert and export

Reference `src/Dnet.Docling/Dnet.Docling.csproj`. Pass the original bytes and file name. The extension selects the reader.

```csharp
using Dnet.Docling;

var doc = DocumentConverter.Convert(bytes, "informe.docx");
string markdown = doc.ToMarkdown(embedImages: true);
string officeMarkdown = doc.ToDoclingMarkdown();
string html = doc.ToHtml();
string text = doc.ToPlainText();
string json = doc.ToJson();
string archive = doc.ToJson(includeExtensions: true);
foreach (var table in doc.Blocks.Where(b => b.Kind == BlockKind.Table))
    Console.WriteLine(table.ToCsv());

var chunks = doc.Chunk(new ChunkOptions { MaxUnits = 200, Overlap = 20 });
foreach (var chunk in chunks)
    Console.WriteLine($"{chunk.Id} {string.Join(" / ", chunk.Headings)} {chunk.PageNumber}\n{chunk.Text}");
```

Use `doc.WriteJson(destination, includeExtensions: true)` to write UTF-8 directly to a writable stream. The writer flushes batches at structural boundaries and leaves the stream open. Discard partial output on error. The 64 MiB limit applies to the complete JSON document. A single large image or string can exceed the batch size. Conversion still holds the document model in memory.

Blocks are ordered. `ParentIndex`, `ImageIndex` and chunk block indices start at zero. Physical page numbers start at one. Where available, `Source` identifies the package part, sheet or section. PDF rectangles are estimated from the top left of the unrotated visible page. The reader intersects the inherited or local `CropBox` with the `MediaBox` and uses that origin for text, words and pictures. Apply display rotation when drawing these rectangles on a rotated page. Pictures refer to `Images` by index. Only embedded raster resources are decoded. External links remain references.

For positioned PDF text the reader measures each character code before expanding Unicode ligatures. Simple fonts use `FirstChar` and `Widths`. Composite fonts use their encoding CMap to select a CID, then read the descendant font's `W` and `DW` or vertical `W2` and `DW2` metrics. An explicit `ToUnicode` mapping takes precedence for extracted text. The reader handles embedded CID ranges and one- to four-byte codes, Identity-H/V and 180 [Adobe CMaps](https://github.com/adobe-type-tools/cmap-resources) for Japan1, GB1, CNS1, Korea1 and KR. Unicode encodings can supply text directly. For legacy encodings and Identity fonts with a recognized Adobe collection, the [CID mappings](https://github.com/adobe-type-tools/mapping-resources-pdf) supply missing text. The conversion loads compressed tables locally on demand. See the [Adobe notices](Adobe-CMaps-LICENSE.txt). Word bounds account for spacing, horizontal scaling, text rise, kerning adjustments and rotation. The reader estimates vertical extents and falls back to half the font size when it has no usable horizontal metrics.

PDF outlines are available in `document.Bookmarks` in depth-first order. Each entry has a title and a one-based nesting level. Direct destinations, local `GoTo` actions and named destinations resolve to physical page numbers. Optional `Left` and `Top` offsets use the same coordinates as text boxes. Entries with external actions or unresolved targets have a null `PageNumber`. The reader never runs actions. The older `bookmark.N` metadata keys remain available. Extended JSON preserves the typed entries in `dnet.bookmarks`.

The JSON reader and writer cover a subset of the DoclingDocument 1.12 structure. They handle reference trees, headings, ordinary text, tables, picture placeholders, pages and multiple provenance entries with page rectangles and character spans. The writer emits both `table_cells` and `grid`. Use the extended export for local round trips with metadata, source labels, embedded images, word boxes and styles, page rotation, simple shapes and original table markup. The additional `dnet` keys are specific to this library. Arbitrary groups, annotations and upstream extensions may be lost.

## Password-protected PDFs

Use a supplied user or owner password to open a protected file. Pass an empty string when the file uses an empty user password. An ordinary `Convert` call on a supported protected file raises `PdfPasswordRequiredException`. Its `Revision` property identifies the security handler revision. An incorrect password raises `UnauthorizedAccessException`. When a user password allows viewing but forbids extraction, the protected reader raises `System.Security.SecurityException`.

```csharp
var report = DocumentConverter.ConvertProtectedPdf(bytes, "report.pdf", password);
var streamed = await DocumentConverter.ConvertProtectedPdfAsync(
    input, "report.pdf", password, cancellationToken: token);
```

The reader supports selected [Standard security handlers](https://pdf-issues.pdfa.org/32000-2-2020/clause07.html) with AES-256 (R5 and R6), AES-128 (R4) and legacy RC4 (R2 through R4). It uses PDFDocEncoding for older passwords and UTF-8 for R5 and R6. Supply the original password text. Full Unicode password preparation and explicit per-stream crypt filters are unsupported. Selected incremental updates must retain the encryption dictionary and first file identifier.

The byte-array method preserves the caller's data. The stream method buffers the remaining input and leaves it open. The reader clears the private parsing buffer after use. Passwords are excluded from document metadata and exports. **Exported data is unencrypted**, including the text, chunks, images and extended JSON. Callers remain responsible for their own password strings and output files.

### Certificate recipients

`DocumentConverter.ConvertCertificatePdf(bytes, fileName, unwrap)` accepts Adobe.PubSec s5 with AESV3 and a common document-open filter. The caller supplies a trusted local CMS provider. It receives each recipient envelope and returns null for an unmatched recipient or a fresh 24-byte buffer containing the decrypted seed and permissions. The converter clears that buffer, checks extraction rights and derives the AES-256 key. The provider owns private keys and certificate policy. Digital signature validation and certificate selection in the browser are outside this API.

## Inspect and edit

PDF drawings can be the only content on a page. A vector-only file yields page shapes, empty text and zero chunks. Use extended JSON to preserve the drawing.

PDF words can include a font name, effective size and RGB color. `page.Rotation` gives the clockwise display angle. The layout reader looks for aligned text columns and complete ruled grids, including multiline and empty cells. Closed grids can contain interrupted separators that form rectangular merged cells. Sparse text tables accept right-aligned numeric cells. Two-column layouts require two populated numeric rows before an empty amount is inferred. Up to eight column regions can be detected. Complex layouts can still give the wrong reading order or cell boundaries.

### Tagged PDFs and reading order

On each physical page, mapped text and pictures follow the order of the structure tree's `K` children. MCID numbers identify content within a page or form stream. The reader resolves explicit marked-content references, named properties, role aliases and number-tree entries from `ParentTree` for elements with no page reference. Adjacent spans of one paragraph and parts of a list item share a block. Heading levels come from H1–H6 or, for a generic H, the section depth. Text tagged as an artifact and decorative image placements stay in `page.ArtifactWords` and `page.ArtifactPictures` for painting. They are excluded from Markdown, search and chunks. These resources can still appear in extended JSON.

`document.Structure` lists the source nodes in depth-first order. Follow `block.Structure.Parent` for the enclosing elements, independent of the heading-based `block.ParentIndex`. A node has a role, zero-based index and optional title, language and alternative text. Inline spans belong to their enclosing block. The structure is retained by edits and by `ToJson(true)`. The standard JSON export retains block order and headings. `ReadPdfPages` exposes the same parent chains on individual blocks.

When a page mixes tagged and untagged material, the reader reserves geometric slots for unclaimed blocks and fills tagged slots in logical order. Unmapped pages keep the column and table heuristics. Duplicate claims for an MCID fall back to layout. Broken links and cycles are skipped. The traversal stops at 64 levels and 100,000 visits. The reader does not interpret object references to annotations or reorder physical pages. Tagged tables still use geometric cell detection. Logical text from `ActualText` can differ from the words used for painting.

### PDF forms and signatures

Local AcroForm values use `form.` followed by the field path in `Metadata`. Fields flagged as passwords are omitted from this extraction. Visible text, annotations and original document resources can still contain sensitive information.

The page renderer prefers a widget’s normal appearance. For missing appearances and for text or choice fields requesting regeneration through `NeedAppearances`, it can draw a static representation using inherited field values, resources, alignment, font and color. It supports multiline wrapping, fixed character cells, combo labels, visible list rows and selections, check marks, radio marks and button captions. Generated text stays in `ArtifactWords` and is clipped to the field. Borders, auto-sizing and list highlights are approximate. For a custom TrueType face, pass the font dictionary as the fourth argument of `ConvertPdfWithFields`. New field appearances use the font's horizontal advances, [GPOS](https://learn.microsoft.com/en-us/typography/opentype/spec/gpos) pair adjustments for both glyphs and mark-to-base, mark-to-ligature and mark-to-mark anchors. For contiguous letters in one font the reader selects the longest matching GSUB ligature up to eight BMP characters. Combining accents on the final component can use its own anchor. Anchor coordinates use design units and skip device and variation corrections. The reader wraps at grapheme boundaries, orders simple mixed-direction runs and selects Arabic isolated, initial, medial and final forms. It prefers GSUB single substitutions with a presentation-form fallback. Additional handling covers GSUB clig ligatures, selected extended Arabic letters, directional marks, numeric separators, currency symbols and percentages in bidirectional text, pre-base Indic vowel signs and format 3 chained contextual substitutions in GSUB calt with single-glyph replacements. This subset does not implement full Unicode bidi, script-specific positioning or arbitrary OpenType programs. Page text keeps its original PDF positioning.

Use `PdfFields` to enumerate editable names and export values. Pass all changes for the current snapshot together. An unknown or locked field, an invalid choice or an overlong value raises `ArgumentException`.

```csharp
var original = DocumentConverter.Convert(bytes, "order.pdf");
var field = original.PdfFields.First(f => f.Kind == "text");
var changes = new Dictionary<string, string> { [field.Name] = "Ana" };
var edited = DocumentConverter.ConvertPdfWithFields(bytes, "order.pdf", changes);
var copy = DocumentConverter.WritePdfFields(bytes, changes);
```

`ConvertPdfWithFields` creates a fresh view of an unencrypted PDF. The original bytes remain unchanged. Editing supports text, multiline, single selection, editable combos, checkboxes and radio groups. The reader limits values to 4,096 UTF-16 code units and also checks the PDF maximum length. It skips password, file upload, signature and read-only controls. Use the original PDF to make further edits, since JSON does not contain a live form.

**The saved copy retains previous field values.** `WritePdfFields` appends an incremental revision to a copy of the input. It keeps existing resources and requests text appearance regeneration from the viewer. Some viewers may require a suitable font or may render a different appearance. Supplied preview fonts are never written to the file. The writer supports unsigned, unencrypted AcroForms with zero-generation objects. It can also update unsigned, unencrypted standalone XFA forms with existing, unambiguous dataset leaves in a single XML stream or a separate datasets packet. The update includes bound calculated fields. Signed documents, hybrid XFA forms, failed validation and unresolved calculations prevent saving. Never use an incremental save for redaction.

For hybrid XFA documents, matching dataset paths supply missing text and choice values. A standalone template with `NeedsRendering` and empty AcroForm fields can produce a simplified paginated view. Look for `xfa.present` and `xfa.layout` in metadata. Supported layouts include positioned fields, vertical flow, horizontal wrapping, simple rows and explicit page breaks. The reader recognizes labels, captions, named dataset paths, repeated subforms, choices and checkboxes. Some unsupported layouts retain the original placeholder pages. Standalone text and numeric fields can recalculate after edits using a bounded subset of FormCalc. For example, `Sum(row[*].amount)` adds the amounts in a repeated group and `Round(total * 1.21, 2)` rounds a derived value to two places. Other supported operations include arithmetic, parentheses, indexed references, `Avg`, `Min`, `Max`, `Count` and `Abs`. Empty numeric inputs count as zero. Decimal input uses a period. Calculated fields are read-only.

The [FormCalc](https://experienceleague.adobe.com/en/docs/experience-manager-cloud-service/content/forms/html5-forms/scripting-support) evaluator supports local `var` declarations and updates, comparisons, logical operators, `If`, `if/elseif/else/endif`, `for` with `upto`, `downto` and `step`, and `while`. Only the active branch reads field values. A loop index can select a repeated row.

```text
var total = 0
for i = 0 upto Count(row[*].amount) - 1 do
  total = total + row[i].amount
endfor
$ = If(total gt 100, Round(total * 0.9, 2), total)
```

Additional functions include `Ceil`, `Floor`, `Mod`, `Within`, `OneOf`, `Choose`, `Concat`, `Len`, `Upper`, `Lower`, `Ltrim`, `Rtrim`, `Left`, `Right`, `Substr` and `Space`. Each loop permits up to 1,024 iterations within the shared evaluation budget. Local `func name(parameters) do ... endfunc` definitions share the execution budget. See the [Adobe FormCalc reference](https://helpx.adobe.com/pdf/aem-forms/6-2/formcalc-reference.pdf) for the source language.

The supported date functions are `Date2Num`, `IsoDate2Num` and `Num2Date`. Gregorian day 1 is 1900-01-01. Numeric pictures include `YYYY-MM-DD` (default), `YYYYMMDD`, `DD/MM/YYYY`, `MM/DD/YYYY`, `DD.MM.YYYY` and `YYYY/MM/DD`. Financial expressions support selected arguments for `Pmt`, `FV`, `PV`, `NPV`, `Rate`, `Term` and `CTerm`.

Relative SOM references search the closest enclosing scope before the form root. Explicit `parent` and `$form` paths stay in their specified scope. Aggregates accept multiple indexed wildcards such as `Sum($form.order.group[*].row[*].gross)`. A `$record` path resolves only a uniquely bound control, reflecting its current value. The evaluator exposes no general XML access. `Exists` tests for a node, `Ref` reads a single value and `HasValue` tests for nonblank content. The path syntax supports `.rawValue`, descendant steps such as `Sum($form.order..qty[*])` and relative indexes such as `row[-1].qty`. A scalar descendant reference must have exactly one match. Local initialize scripts can supply empty values or set the current field’s `$.presence`, `$.access` and `$.mandatory` properties. Read-only fields reject edits. An empty mandatory field can raise a warning or block saving. `At` finds a substring using a one-based index and `Stuff` replaces a text range. For a conversion, value handlers run in initialize, enter, change, exit and ready order. Only edited controls receive enter, change and exit. Calculations then resolve dependencies. Property rules and validation see the resulting values. Final access and mandatory states apply once. Failed validation sets `xfa.invalid.<path>`. A local `validate` element with `nullTest="warning"` or `nullTest="error"` can flag an empty field.

Table cells can contain repeating, top-to-bottom subforms and inner grids. Columns are laid out independently from the same origin. The next row starts below the longest column on the last page. Repeated intact vertical groups move as units. For a group taller than the content area, the generated view increases the height of that page and sets `xfa.expanded-page=true`. Width and margins stay fixed. A resulting height over 14,400 pt or an internal forced page break prevents this layout. Shared page, work and field limits still apply.

The local FormCalc interpreter also accepts `UnitType` and `UnitValue` for numeric measurements in inches, centimetres, millimetres, points and millipoints. Field-level `docReady` runs after `ready` in the supported event sequence.

A second layout pass reuses the calculated values and rebuilds captions, field positions and page breaks. The metadata then includes `xfa.reflow`. Supported presence rules include `ready` and `initialize` on fields and named, non-repeating child subforms. Hidden controls collapse. Invisible controls reserve their layout rectangle. A multiline text edit without an explicit height estimates line count from the content width and font size, respecting `minH`, `maxH` and the page area. In vertical flow, a multiline field taller than the page can continue on subsequent pages. The caption appears once. Editing and write-back continue to use a single value. An explicit height, a height cap, horizontal layout or a keep-together constraint can prevent splitting.

The reader recognizes single local JavaScript assignments such as `this.rawValue = Number(qty.rawValue) + Number(extra.rawValue);` and `this.presence = total.rawValue >= 6 ? "visible" : "hidden";`. It translates the accepted tokens into the bounded evaluator. Numeric operations use decimal arithmetic. There is no JavaScript runtime. Unsupported calculations stay unresolved. General SOM navigation, arbitrary cross-field writes and the full XFA event lifecycle remain unsupported.

Metadata stores successful results under `xfa.calculated.<path>`. Unsupported expressions, cycles, invalid inputs and exhausted limits mark `xfa.unresolved.<path>`. The original value remains visible and cannot feed another calculation. The evaluator limits expressions to 2,048 characters and the document to 2,048 formulas and 100,000 evaluation steps. Host calls, form actions and external data connections are disabled.

`PdfUpdateCount` reports the number of incremental updates applied. For conventional four-number byte ranges the reader checks that the gap matches the signature's actual hexadecimal contents. Metadata describes the original input, including when previewing changes.

| Metadata key | Meaning |
| --- | --- |
| `signature.<name>.coverage` | `whole-file`, `partial`, `invalid` or `limit`. Later bytes can change the document even with a verified partial signature. |
| `signature.<name>.coveredEnd` | Exclusive end offset of the signed byte ranges. |
| `signature.<name>.coveredByTimestamp` | Name of a verified document timestamp that covers the earlier verified signature and ends at the end of the file. The timestamp requires a trusted path and good revocation status. This link alone says nothing about the earlier signer’s trust. |
| `signature.<name>.sha256` | Digest of the two covered byte ranges. |
| `signature.<name>.integrity` | `verified` for a matching supported CMS signature, `invalid` for failed integrity, `unsupported` for unsupported formats or limits, `unchecked` when the range could not be checked. |
| `signature.<name>.certificateSha256` | SHA-256 fingerprint of the embedded signer certificate after a successful check. |
| `signature.<name>.chain` | Available after successful integrity verification with `ConvertPdfWithTrust`. Values are `trusted`, `untrusted`, `time-invalid`, `usage-invalid` and `unavailable`. With `ConvertPdfWithEvidence`, a path can also return `revoked` or `revocation-unknown`. |
| `signature.<name>.revocation` | `good`, `revoked` or `unknown` when checking revocation evidence. |
| `signature.<name>.timestamp` | Integrity of a document or signature time stamp. A failed nested stamp leaves the original signature result intact. |
| `signature.<name>.timestampUtc` | Signed generation time after checking the token and imprint. Check authority trust separately. |
| `signature.<name>.timestampChain`, `timestampRevocation`, `timestampCertificateSha256` | Separate evidence for the nested timestamp authority. A document timestamp uses the primary path, revocation and fingerprint keys. |

The supported subset is detached DER [CMS](https://www.rfc-editor.org/rfc/rfc5652.html) with one issuer-and-serial signer, SHA-256, SHA-384 or SHA-512 and [RSASSA-PKCS1-v1_5 or RSASSA-PSS](https://www.rfc-editor.org/rfc/rfc8017.html) with a 2,048–4,096 bit modulus and exponent 65,537. For [PSS identifiers](https://www.rfc-editor.org/rfc/rfc4055.html) the managed verifier requires matching SHA-2 and MGF1 digests, a digest-length salt and the default trailer. The public key uses rsaEncryption. Both signed attributes and direct content signatures are supported. Integrity does not establish signer identity. Default conversion skips certificate path validation. On .NET platforms with X509Chain, supply one to 32 DER CA certificates (4 MiB total) from an independent trusted source to opt in.

```csharp
var root = File.ReadAllBytes("organization-root.der");
var verified = DocumentConverter.ConvertPdfWithTrust(bytes, "receipt.pdf", [root]);
var metadata = verified.Metadata;
bool covered = metadata.GetValueOrDefault("signature.approval.coverage") == "whole-file";
bool intact = metadata.GetValueOrDefault("signature.approval.integrity") == "verified";
bool trustedPath = metadata.GetValueOrDefault("signature.approval.chain") == "trusted";
```

The [custom trust store](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509chainpolicy.customtruststore?view=net-10.0) contains only the supplied roots. Other CMS certificates can serve as intermediates. The policy disables certificate downloads and uses the caller's verification time or current UTC time. A trusted path can accompany partial coverage. Check all three results separately. Default path validation skips revocation. The reader does not enforce modification permissions or validate a full PAdES profile. Treat metadata loaded from exported JSON as unverified. Run verification on the original PDF.

#### Time stamps and local revocation evidence

The reader checks [RFC 3161](https://www.rfc-editor.org/rfc/rfc3161.html) document timestamps (`ETSI.RFC3161`) against the PDF byte ranges and signature timestamps against the signature octets. Supported tokens use RSA and SHA-2 signatures and imprints. The [RFC 5816](https://www.rfc-editor.org/rfc/rfc5816.html) certificate binding may be ESSCertIDv2 (SHA-256, SHA-384 or SHA-512), legacy ESSCertID (SHA-1 identifier) or both. When both are present the reader checks each against the signer. For a legacy list of additional IDs it requires the complete ordered intermediate chain in the token, binds each by hash, issuer and serial, and checks that the actual trust path matches. The caller supplies the root independently. An optional ESS issuer and serial must match the signer. A timestamp's explicit directoryName must match the TSA certificate subject. Other TSA name forms, token extensions and ESS policy lists are unsupported. The .NET path check requires an exclusive critical timestamping EKU and checks the TSA path at the signed time. A timestamp later than the verification time fails that path check. It never silently changes the verification time used for the PDF signer.

```csharp
var issuerList = File.ReadAllBytes("issuer.crl");
var rootList = File.ReadAllBytes("root.crl");
var checkedPdf = DocumentConverter.ConvertPdfWithEvidence(
    bytes, "receipt.pdf", [root], [issuerList, rootList]);
var status = checkedPdf.Metadata.GetValueOrDefault("signature.approval.revocation");
```

Supply up to 32 DER [certificate revocation lists](https://www.rfc-editor.org/rfc/rfc5280.html) totalling at most 8 MiB. The reader requires signed complete v2 base lists with RSA PKCS#1 v1.5 or PSS signatures with SHA-2 and a validity window covering the verification time for every certificate below the root. A direct list with a critical issuing distribution point must share an exact full-name URI with the certificate's distribution points. Only all-reasons lists without certificate-type restrictions qualify. A current complete CRL can be combined with a current numbered delta signed by the same key with the same issuing distribution point. A removal clears only certificateHold. A standalone delta cannot establish good status. In the managed archive path, a named indirect signer must be present in DSS, hold CRL-signing usage, chain directly to the same parent and have direct revocation evidence. This supports URI distribution points with a single directoryName CRL issuer. Entry issuer names carry forward. See [RFC 5280 sections 5 and 6.3](https://www.rfc-editor.org/rfc/rfc5280.html#section-6.3). URIs are compared locally and never fetched. A revocation in any applicable list takes precedence. Missing, stale, malformed or unsupported evidence cannot establish good status. The same array can mix CRLs with DER [OCSP responses](https://www.rfc-editor.org/rfc/rfc6960.html). An issuer-signed response may include up to 128 statuses. The reader checks the RSA signature with SHA-2 and requires a SHA-2 CertID matching the issuer and serial. The responder may use a name or the RFC 6960 SHA-1 public-key identifier. The latter only identifies the key. Both thisUpdate and nextUpdate must bound the check time. Delegated OCSP responders, SHA-1 CertIDs and online requests are unsupported.

```csharp
var archive = DocumentConverter.ConvertPdfWithEmbeddedEvidence(
    bytes, "archive.pdf", [root], additionalEvidence: [issuerList], verificationTime: DateTimeOffset.UtcNow);
```

This opt-in path reads the global PDF DSS arrays `/Certs`, `/CRLs` and `/OCSPs` and candidate streams from up to 64 `/VRI` dictionaries, with a shared budget of 64 array entries and 8 MiB of decoded streams. A verified detached signature may report `signature.<name>.vri` for a matching padded Contents identifier. This legacy lookup uses SHA-1 independently of the ESS certificate identifiers. Evidence still requires independent issuer, signature and freshness checks. A VRI match does not establish trust or prove that a later revision is sealed. Only caller-supplied roots establish trust. Appending bytes after a document timestamp invalidates its coverage link. These checks do not perform archival renewal or establish [PAdES LT or LTA conformance](https://www.etsi.org/deliver/etsi_en/319100_319199/31914201/01.03.01_60/en_31914201v010301p.pdf).

#### Checking archived PDF revisions

```csharp
var report = DocumentConverter.ValidatePdfArchive(bytes, "approval", [root],
    verificationTime: DateTimeOffset.UtcNow);
foreach (var proof in report.Proofs)
    Console.WriteLine($"{proof.Kind} {proof.Digest} {proof.SecureThrough:O}");
```

Supply the exact field path, explicit DER CA roots and an optional verification time. `ValidatePdfArchive` uses the same restricted C# path builder on .NET and NetWasm. The other opt-in conversion APIs continue to use platform X509Chain. No certificate download, OS root lookup or browser trust store is involved in this archive check.

`ValidatePdfArchiveWithPolicy` accepts a `PdfArchivePolicy` with historical `PdfArchiveAnchor` entries. Supply one DER root per entry and select signature or timestamp use. Each interval includes its start and excludes its end. Multiple intervals for one root are allowed. The signer uses its authenticated signature timestamp or, without one, the first document seal. Each timestamp authority uses its own token time. An optional positive `MaxEvidenceAge` further limits the age of CRL and OCSP thisUpdate values at each evidence check. An otherwise applicable revocation still takes precedence. Callers must establish trust history independently.

The managed builder accepts up to 32 explicit DER anchors (4 MiB total, 128 KiB per certificate), v3 certificates signed with RSA PKCS#1 v1.5 or PSS and SHA-2, exact DER issuer names and paths up to 12 issuer steps. It checks signatures, validity, CA constraints, key usages, path lengths, subject and authority key identifiers when present, and the exclusive critical timestamp EKU on TSA end certificates. A CA whose only extended key usage is timestamping is restricted to timestamp paths even if the extension is noncritical. Unsupported critical extensions, name constraints, policy mappings and other extended key usages are outside the profile. See [RFC 5280](https://www.rfc-editor.org/rfc/rfc5280.html) for the broader certificate validation model. Direct CRLs and issuer-signed [OCSP responses](https://www.rfc-editor.org/rfc/rfc6960.html) use the issuer key from the path. Each revision has a work limit of 1,024 issuer verifications and 64 MiB of signed data for those checks.

The supported detached CAdES profile requires a PDF signing date, a SHA-256 ESSCertIDv2 binding and no CMS signingTime attribute. Each document timestamp must seal a complete PDF revision. The reader reopens the signed prefix and each sealed prefix separately to check integrity, certificate paths and embedded revocation evidence as of that seal. When a verified signature timestamp precedes the first seal, the signer path uses the token time and the first seal must still carry evidence for both paths. The reader checks the latest timestamp again at the supplied verification time. Up to 16 subsequent seals and 128 MiB of cumulative input across passes are allowed. The normal PDF and evidence limits also apply.

`Stamps` lists candidate document timestamps. On successful evidence verification, `Proofs` includes the signer, any nested signature timestamp and the document timestamps. Each proof records the time through which the CMS protection must hold, its digest, RSA bit length, `SignatureAlgorithm` and, for timestamps, the imprint digest and policy OID. `CertificateDigest` is the strongest verified ESS signer identifier digest. Use `AcceptProof = proof => proof.CertificateDigest is "SHA256" or "SHA384" or "SHA512"` to require ESSCertIDv2 on every proof. Pass `acceptProof` to apply local algorithm expiry dates or restrict timestamp policies. The callback can only narrow acceptance and does not check algorithms on CA certificates or revocation objects.

| Status | Meaning |
| --- | --- |
| `evidence-verified` | All supported checks and any supplied proof policy passed. |
| `failed` | The validator identified a contradiction such as a bad signature, a timestamp from the future or trailing unsealed bytes. |
| `indeterminate` | Inspect `Reason` for unsupported data, incomplete trust, policy rejection, a damaged renewal or changes to document content. |

The comparison permits changes to the DSS and appended non-visual timestamp fields. Other changes to the signed object graph require separate review. This conservative comparison does not interpret all DocMDP or FieldMDP permissions. The report covers selected evidence checks from [ETSI EN 319 142-1](https://www.etsi.org/deliver/etsi_en/319100_319199/31914201/01.03.01_60/en_31914201v010301p.pdf) and [ETSI EN 319 102-1](https://www.etsi.org/deliver/etsi_en/319100_319199/31910201/01.04.01_60/en_31910201v010401p.pdf). It does not certify full PAdES-LTA conformance, manage trust lists or issue archive timestamps.

### PDF graphics

One-dimensional sampled Type 0 functions can store interleaved output channels. Gradients interpolate channels in the source space before supported ICC conversion and opacity compositing. Order 1 uses linear interpolation. Order 3 uses a four-point cubic approximation with repeated endpoints and linear fallback for fewer than three samples.

`page.Shapes` holds strokes, rectangles and filled paths. Dashed strokes become separate segments. Each page stroke can carry `shape.Stroke` with the original cap, join, miter limit, transformed pen radii and subpath boundaries. Paint all segments with the same order as one coverage mask to avoid darkening translucent corners. For a shape with `HasGradient`, sample `ColorAt(x,y)` in page coordinates. A null result means the point lies outside the gradient. Supported [PDF shadings](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/pdfreference1.3.pdf#page=237) include axial and radial gradients with exponential or stitched exponential functions, painted directly or through a shading pattern. Colored, non-overlapping tiling patterns can include clipped paths, holes, curves and stroke segments. Cells may have shifted bounds and signed steps. Within a cell the renderer composites overlapping marks using normal fill and stroke opacity. Extended JSON keeps their paint order and opacity. Mesh sampling covers free-form triangles (type 4), lattices (type 5), Coons patches (type 6) and tensor-product patches (type 7). Patches use an 8 × 8 subdivision with bilinear corner colors and linear interpolation within each triangle. Type 5 lattices use 8- or 16-bit coordinates and 8-bit components, with up to 32 triangles. Other meshes have a limit of 2,048 triangles per shading. Mesh functions remain unsupported. Uncolored stencil tiles can overlap within the renderer’s cell sampling limits. For a filled path, `shape.Path.Segments` contains the directed edges of its contours and `EvenOdd` selects the fill rule. Cubic curves are approximated with line segments. `block.ImageClips` holds the paths that intersect at each placement of an image. Apply all of them to display the image. Extracted image bytes still include cropped content. The reader limits geometry to 250,000 edges per document and 50,000 per path.

For reconstruction, merge shapes, positioned words and picture blocks by `Paint.Order` within each page. The order follows the original drawing operations, including nested forms. Several segments of a stroke share one order. `Paint.Opacity` is separate for strokes and fills. `Paint.Clip` identifies a one-based entry in `page.Clips`. Intersect the successive parent paths until the parent is zero. `image.SoftMask` supplies an optional grayscale opacity image, including a decoded one-bit stencil. Apply `InvertMask` before removing a preblended `MatteRgb` from the samples. For supported raw images a color key is compared to the original components before conversion and is stored in the PNG alpha channel. All these fields survive extended JSON export. Original image downloads exclude separate masks and clipping. Treat the underlying image and extracted text as potentially containing content hidden in the visible PDF.

For an image with `block.ImageTransform`, map normalized image coordinates `(u,v)` from the top left to the unrotated page at `(A*u+C*v+E, B*u+D*v+F)`. The box encloses the transformed corners. Use its visible intersection to bound the drawing area and the inverse transform to locate source samples. If the matrix is absent, use the whole box. The lab uses bilinear interpolation when `image.Interpolate` is true and filters shrinking axes during minification. Each soft mask has its own sample grid and interpolation flag. Extended JSON stores these values for ordinary images and images in mask groups.

`word.TextTransform` maps the unit square of a fallback word into the page when horizontal writing is rotated, reflected or sheared. The original axis-aligned `word.Box` remains available for search and selection. Embedded outlines already include the transform.

`word.RenderingMode` records the [PDF text rendering mode](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/pdfreference1.3.pdf#page=299). Modes 0 through 3 fill, stroke, fill and stroke, or leave the text invisible. Modes 4 through 7 also accumulate glyph paths until the end of the text object. The resulting clip affects subsequent marks. Invisible text remains extractable. Use `word.Stroke` for the outline color, width and opacity, and `glyph.Trace` for flattened edges. Extended JSON preserves the paint settings and clipping paths. Clipping requires available glyph outlines during PDF conversion.

`page.Groups` records PDF transparency groups. Draw the operations strictly between each group's `Paint.Order` and `EndOrder` into a temporary buffer and apply its opacity and blend mode once when that group closes. Isolated groups use a transparent backdrop. For non-isolated groups the parent backdrop participates in blending. The reader also clips form contents to their transformed bounding boxes. See the [DnetDocLab renderer](../../samples/DnetDocLab/PageRenderer.cs) for a C# implementation.

In a `Knockout` group, retain previous marks only outside the incoming object's geometric coverage. A group with `MaskMode` set defines a soft mask. Its opening order is the identifier used by `Paint.SoftMask`. Include `page.MaskWords` and `page.MaskPictures` in the paint sequence. These placements stay outside document blocks and chunks. For `Alpha`, use the group's accumulated opacity. For `Luminosity`, composite over `BackdropRgb` and compute the luminance. The extended JSON retains these mask definitions, including any text and resources they contain. Apply `MaskTransfer` after computing the mask sample. Its 256 entries support linear and cubic sampled functions, exponential and stitching functions and a bounded subset of calculator arithmetic. Unsupported or malformed functions use the identity mapping. A document can cache up to 512 tables, with a 1 MiB stream limit and an eight-level nesting limit.

The PDF reader converts supported [ICC](https://archive.color.org/specification/ICC.1-2022-05.pdf) v2 and v4 RGB matrix and gray profiles with XYZ connection space to sRGB. Named color spaces work with `cs`, `CS`, `sc`, `SC`, `scn` and `SCN`. Eight-bit PDF samples and indexed palettes use the same conversion. PNG predictors are reversed before color conversion. The reader processes up to 128 profiles and 4 MiB of decoded profile streams per document. Invalid or unsupported profiles fall back to device colors by channel count. JPEG bytes pass through unchanged.

The reader honors `DefaultGray`, `DefaultRGB` and `DefaultCMYK` in the active resources. Image opacity masks retain their original gray samples. For unmapped DeviceCMYK, the reader looks for an embedded four-channel destination profile in the catalog's PDF/X or PDF/A output intents. External profiles are never fetched. Without a usable profile, uncalibrated CMYK uses an approximate screen conversion [fitted to a synthetic color chart](../../docs/docling/acceptance.md#pdf-viewer-and-color-calibration). This changes the RGB values of unprofiled print colors in text, drawings and converted images, including indexed palettes. CMYK conversion supports lut8Type, lut16Type and lutAToBType with four input channels, a CLUT, three output channels and Lab or XYZ connection space. It interpolates the 16 grid corners.

For CMYK printer profiles, `ri` and the graphics state’s `RI` select the rendering intent. An image's `Intent` overrides that selection. The [PDF default](https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/pdfreference1.3.pdf#page=195) is relative colorimetric. The reader selects `A2B1` for relative and absolute colorimetric, `A2B0` for perceptual and `A2B2` for saturation. Missing or invalid optional tables fall back to `A2B0`. Absolute colorimetry scales the XYZ values using the media white point when available. Custom component ranges and full print simulation remain unsupported.

`word.Glyphs` provides positioned quadratic contours for words with complete embedded outlines. Use `GetPoint(i)` on each glyph to read the coordinates, on-curve flag and contour end. For multicolor Type 3 text, iterate `GetLayer(i)` from zero to `LayerCount - 1` and draw each layer with its `Rgb` and `EvenOdd` rule. The reader handles solid fills and approximates strokes as individual flat-ended segments. It preserves inherited ink, including stencils declared with `d1`. Nested fonts, images, forms, clipping and transparency inside character procedures are unsupported. The TrueType reader supports Unicode cmap formats 4 and 12 and CIDFontType2 with identity or explicit glyph maps. This includes translated and scaled composite glyphs.

For a single PDF code expanded to a sequence of two to eight BMP characters, the reader can match an exact OpenType GSUB ligature from liga or rlig, including extension lookups. The original Unicode sequence and PDF advance are preserved. This does not shape text across PDF codes.

For simple embedded TrueType and OpenType fonts, the reader uses Unicode character maps and falls back to Windows symbol and Macintosh Roman byte maps. A Windows symbol font may index a byte directly or at U+F000 plus the byte. The original code selects these outlines even when `ToUnicode` supplies different text for extraction.

The CFF1 reader supports Type1C, CIDFontType0C and OpenType fonts with a CFF table. It maps glyphs through Unicode, standard string IDs or CID charsets, follows local and global subroutines, skips hint masks and approximates Type 2 cubic curves with quadratic segments. See Adobe's [CFF specification](https://adobe-type-tools.github.io/font-tech-notes/pdfs/5176.CFF.pdf) and [Type 2 specification](https://adobe-type-tools.github.io/font-tech-notes/pdfs/5177.Type2.pdf).

For embedded OpenType [CFF2](https://learn.microsoft.com/en-us/typography/opentype/spec/cff2), the reader uses Unicode or identity glyph IDs, 32-bit indexes, FDSelect formats 0, 3 and 4, and the default instance of variable fonts. It resolves variation region lists for `vsindex` and `blend`. Use `FontAxes` to discover the design coordinates in the embedded [fvar table](https://learn.microsoft.com/en-us/typography/opentype/spec/fvar). The reader applies [avar version 1](https://learn.microsoft.com/en-us/typography/opentype/spec/avar) segment maps before evaluating variation regions. Nonstandard encodings, point-attached composites, unsupported charstring operators and invalid outlines may require the word-box fallback. Font data and glyph contours stay in memory and are excluded from JSON. Budget limits per document are 8 MiB of font streams, 250,000 decoded points and 500,000 glyph placements, with at most 200,000 placements on one page.

TrueType [gvar](https://learn.microsoft.com/en-us/typography/opentype/spec/gvar) variations use the same normalized axes. The reader decodes [packed points and deltas](https://learn.microsoft.com/en-us/typography/opentype/spec/otvarcommonformats), interpolates omitted points on each contour and applies component translations. It leaves phantom point metrics and hinting to the PDF's fixed positioning.

To preview an alternate TrueType or CFF2 weight, pass the font name and tag from the initial conversion. Only the outlines change. The PDF still controls advances, text boxes and reading order.

```csharp
var original = DocumentConverter.Convert(bytes, "brochure.pdf");
var settings = new Dictionary<(string Font, string Tag), double>();
foreach (var axis in original.FontAxes)
    if (axis.Tag == "wght") settings[(axis.Font, axis.Tag)] = axis.Maximum;
var heavier = DocumentConverter.ConvertPdf(bytes, "brochure.pdf", settings);
```

Axis values use the units of the font. Unspecified axes retain their defaults. The reader lists up to 256 font and tag pairs per document. Subsets sharing a font name use the same setting. Missing or invalid axis metadata leaves the default outlines available. The list excludes hidden axes. Only version 1 of `avar` is supported.

Each edit returns a new document and rebuilds the heading hierarchy. Keep a previous document for undo. Changing text or table rows clears stale word locations and detailed provenance while retaining the block's page and bounds. Export or chunk the updated document to use the corrections.

```csharp
var draft = DocumentConverter.Convert("Agenda\n\nNotes"u8.ToArray(), "meeting.txt");
var revised = draft.WithText(0, "Minutes", headingLevel: 1)
                   .WithText(1, "The team approved the schedule.");
Console.WriteLine(revised.ToMarkdown());
```

Use level zero for a paragraph or 1–6 for a heading. Omit the level to retain the role. `CellSpan(row, column)` returns the zero-based anchor row and column, height and width for a table position. Merged cells survive HTML and Docling JSON export. Pipe tables and CSV represent the underlying matrix. `WithTable(index, rows)` replaces the table including its header. Same-size edits preserve a merge unless a covered position receives a separate value. `MoveBlock(index, destination)` uses the final zero-based position.

## Readers

| Input | Supported content | Practical limits |
| --- | --- | --- |
| TXT, CSV, TSV | UTF-8 and BOM detection, multiline quoted fields, doubled quotes, empty cells | CSV uses a comma. TSV uses a tab. For invalid UTF-8, delimited printable Latin-1 input with no C1 controls can be read with a `latin1-input` warning. Verify accented text. |
| HTML, XHTML | Text, headings, lists, emphasis, links, tables, preformatted text and images | Lightweight tag reader. CSS, scripts and external resources are ignored. |
| Markdown | GFM tables with alignment, tasks, nested lists, quotes, references, email and URL autolinks, strikethrough, headings, character references, inline styles, indented and fenced code, footnotes, formulas and pictures | HTML policy and comparison profiles are described below. A list item includes its continuation lines. Nesting is bounded. |
| DOCX | Accepted revisions, inherited paragraph properties, field hyperlinks, table grid widths, outline levels, runs and links, multilevel lists with decimal, letter and Roman counters, bullets, notes, headers, footers, explicit and saved page breaks, section page sizes, picture anchors relative to pages, margins, columns and paragraphs and table spans | Merged cells occupy grid positions. Nested tables follow their parent and expose its ordinal and cell via `ContainingCell`. Paragraphs use estimated word boxes, section margins, indents, spacing and keep-next hints when page sizes are available. Saved breaks take precedence. Equal or explicit column widths, column breaks and widow control guide long paragraph splits. The reader measures new lines against each column. Square and top-and-bottom wrapping account for anchor distances. Tight and through wrapping use the anchor rectangle. Where both sides are allowed the preview selects the wider side. Split fragments use plain words. Tables measure wrapped cell content at the current column width, apply minimum or exact row heights and split between rows with repeated header bands. Fixed heights can clip preview lines without changing cell values. Oversized lines and indivisible vertical merges can overflow. |
| XLSX | Workbook order, shared and inline strings, sparse rows and columns, merged ranges, workbook and sheet names, shared formulas, booleans, cached formula values and cached chart series, selected built-in date, decimal and percentage formats and simple custom numeric formats | Missing numeric caches can use arithmetic, comparisons, ranges, cross-sheet references, IF, IFERROR, AND, OR, NOT, SUM, PRODUCT, MOD, MIN, MAX, COUNT, AVERAGE, MEDIAN, SUMSQ, VAR.S, VAR.P, STDEV.S, STDEV.P, ABS, INT, POWER, SQRT and numeric rounding. Selected date and elapsed-time styles are recognized. Unsupported formulas remain text. Cached bar and column charts expose `IsBarChart`. |
| PPTX | Nested group transforms, rotations, flips, vector outlines, connectors, slide relationships, titles, shape text, layout and master placeholder bounds, notes, tables, cached chart series and embedded pictures | Cached line, clustered bar and single-series pie charts use the chart frame and a default palette. Slides inherit solid backgrounds and selected non-placeholder vector decorations from masters and layouts. Simple slide backgrounds, rectangular fills and text colors use direct RGB or master theme colors. Custom paths with numeric viewports support lines, quadratic and cubic Béziers, elliptical arcs and closing segments. Selected built-in dimensions and ordered arithmetic and trigonometric shape guides are available. Animation and full typography remain unsupported. |
| Digital PDF | Linearized files, page tree, text operators, WinAnsi and mixed one- and two-byte ToUnicode maps, ligatures, page user units, chains of Flate, LZW, RunLength, ASCIIHex and ASCII85 filters, TIFF and PNG prediction, form XObjects, inline images, JPEG, selected packed raster images and masks, form fields, annotations and bookmarks | Approximate CMYK conversion without a printer profile. Columns, aligned tables, headings and repeated margins use heuristics. Password support is described above. Some filters, custom fonts and complex incremental updates are unsupported. |
| EPUB, ODT, ODS, ODP | EPUB spine, text, headings, sheet cells, repeated rows and columns, slides and local images | Unencrypted packages. Layout is simplified. |
| RTF, LaTeX, AsciiDoc | Common text escapes, groups, headings and selected structural commands | No TeX execution or full macro expansion. |
| EML, MSG | MIME multipart text or HTML, common transfer encodings, Outlook compound streams for plain or HTML bodies, subject and address metadata | No attachment traversal, compressed RTF-only MSG bodies or comprehensive charset support. |
| JSON | DoclingDocument subset and optional Dnet fields | Other JSON formats are rejected. |

### Office page previews

Word paragraphs and tables, Excel cells and slide text share font measurement. The shared line breaker keeps grapheme clusters together and avoids selected punctuation breaks in East Asian text. Word also uses it for long East Asian words and table cells. For example, to supply local font files and inspect conversion notices, use

```csharp
using var input = File.OpenRead("report.docx");
var fonts = new Dictionary<string,byte[]> { ["Roboto"] = File.ReadAllBytes("Roboto.ttf") };
var report = DocumentConverter.ConvertPackageWithFonts(input, "report.docx", fonts);
foreach (var code in report.CompatibilityWarnings) Console.WriteLine(code);
```

DOCX previews also read supported embedded TrueType fonts in `word/fonts` through the document font table, including obfuscated faces. Caller fonts with the same name take precedence. Word paragraph previews resolve font family, size, emphasis and color across formatting changes within a word. They resolve the major and minor theme fonts for Latin, East Asian and complex scripts. Empty theme slots can use supplemental faces for Japanese, Korean, simplified and traditional Chinese, Arabic, Hebrew, Devanagari and Thai. Tables also use the default Latin theme font. A local TrueType collection (TTC) exposes its supported faces by name. Append a zero-based index to the caller's key, for example `Cambria#1`, to bind a specific face to that family. The reader accepts up to 128 substitute faces across 32 files and 64 MiB. It prefers matching families, then metric alternatives such as Caladea for Cambria or Carlito for Calibri. When substituting Calibri for Cambria or vice versa, the preview estimates the average width difference from Latin text. Missing families can trigger `font-substitution`.

On pages with section geometry, the Word preview places first, even and default headers and footers, including inherited references. It resolves `PAGE`, `NUMPAGES`, `SECTION` and `SECTIONPAGES` after pagination. Multi-line headers and footers reduce the available body area when they extend into the margins. These paragraphs use the first text run's font, size and color, including inherited properties. Repeated text appears in `DocumentPage.ArtifactWords` and stays out of additional chunks. List counters honor `lvlRestart` and `isLgl`. Picture alignment includes inside and outside margins and percentage offsets.

When a paragraph spans pages or columns, Markdown and plain text retain its original spaces, tabs and line breaks across automatic layout boundaries. Extended JSON preserves these boundaries. Split fragments still use visible text for inline formatting and links.

The preview measures each referenced footnote before placing the corresponding line or table row group. A reference can move to the next page to keep its note clear of the body across all columns. Long notes continue on subsequent pages. Endnotes follow the body and remaining footnotes. A line too tall for an empty page produces `word-note-overflow` and remains available in extraction. Footnotes and endnotes use independent counters. Section properties can override the document format, starting number and `eachSect` restart. With `eachPage`, footnote labels follow the physical page that accepted the line or table row. Rejected layout attempts consume no numbers. A [custom mark](https://learn.microsoft.com/en-us/dotnet/api/documentformat.openxml.wordprocessing.footnoteendnotereferencetype.custommarkfollows?view=openxml-3.0.1) uses the supplied literal without advancing the counter. Paragraphs display automatic marks as superscripts and table cells show bracketed labels. Extracted references retain their source IDs.

The preview balances footnotes in equal-width columns using [the section's footnote column count](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-docx/3b729d9f-9d6b-422c-862d-ec98184a3038). An absent or zero count follows the body column count. Endnotes use the full text width. The preview accounts for a standard separator, the default tab following a note mark and paragraph line spacing. Left and start tab stops following a mark support dot, middle-dot, hyphen, underscore and heavy leaders. The preview estimates the separator dimensions and limits columns to 45.

Tight and through picture wrapping use the outer span of the [wrap polygon](https://learn.microsoft.com/en-us/dotnet/api/documentformat.openxml.drawing.wordprocessing.wrappolygon?view=openxml-3.0.1) intersecting each line. Unsupported contours use the bounding rectangle with `word-wrap-contour`. Word tables use individual cell edges, including diagonals, size, color, explicit nil and inherited table borders. Decorative border patterns use plain strokes.

Paragraphs use the font's [OpenType OS/2 metrics](https://learn.microsoft.com/en-us/typography/opentype/spec/os2) for independent superscript and subscript widths, heights and offsets. For line layout they use the typographic ascender, descender and line gap when the font requests them, otherwise the horizontal header metrics. Missing or unusable values fall back to proportional estimates. Proportional line spacing on measured fonts approximates a whole-point line grid. Explicit `w:position` offsets use signed half-points. The PDF form shaper supports bidirectional runs, contextual forms, ligatures, positioned outlines and selected GPOS mark-to-base and mark-to-mark anchors. Arabic letters can join across adjacent formatting runs. Complex script ordering and shaping remain approximate. The original logical text remains available for search. This path handles words up to 2,048 UTF-16 code units within a 200,000-unit document budget. Unsupported runs use fallback rendering. Font programs are neither installed nor written to JSON.

Extended JSON preserves short table rows and values repeated across merged cells using `dnet.row_lengths` and `dnet.covered_cells`. The standard grid stays rectangular.

Local fonts use Unicode character maps, horizontal advances and supported GPOS pair kerning. Without a matching glyph, the reader uses standard Helvetica, Times or Courier metrics and approximate advances for uncovered characters. The same font limits as PDF substitutes apply. The shared measurement budget allows 256 faces and 16 Mi measured characters. Substitution changes text positions and line breaks. It does not embed a font in the exported document.

`CompatibilityWarnings` is a sorted list of detected limitations. Extended JSON preserves them as `compatibility.*` metadata. Current codes include `latin1-input`, `embedded-font`, `font-substitution`, `text-clipped`, `word-wrap-contour`, `word-row-overflow`, `sheet-limit`, `sheet-paper`, `sheet-pagination`, `sheet-print-area`, `sheet-scale`, `sheet-chart-fit`, `sheet-rule`, `sheet-formula`, `slide-animation`, `slide-geometry`, `xfa-layout` and `xfa-script`. An empty list cannot establish full fidelity. Imported metadata is informational.

Excel previews can plot cached charts in one-cell and two-cell drawing anchors. Beyond the grid, the preview estimates row heights and column widths. Numeric `cellIs` and `expression` rules use same-sheet references relative to the first target, honoring absolute row and column markers. Matching rules supply RGB font and fill independently by priority until `stopIfTrue`. Two- and three-color scales support minimum, maximum, number, percent and percentile stops. The preview limits evaluation to 256 rules and 100,000 target comparisons per sheet. Wrapped text expands rows with automatic height before calculating drawing anchors. Vertical merges add missing space to the last visible automatic row, preserving hidden and explicitly sized rows. Three-level traffic lights, flags and arrows honor threshold inclusivity, reverse order and hidden values. Icons use approximate vector shapes. Fixed rows may clip preview lines. Extraction retains the complete cell value.

Slide paragraph previews resolve individual text properties through the first run, paragraph defaults, shape and placeholder list styles, then master text styles. They support selected scheme color mappings, tint and shade. Open custom paths close for fills only. Rounded rectangles, terminators, stars, polygons, plus signs, chevrons and vertical and bidirectional arrows use vector outlines. Fractional circle constants include `3cd4`, `3cd8`, `5cd8` and `7cd8`. Curve sampling and font widths are approximate.

The renderer estimates spacing for justified and distributed Word paragraphs and uses paragraph alignment and vertical text anchoring on slides. Slide outlines include bent connectors, ring holes, cubes and approximate clouds. The preview follows [DrawingML vertical overflow](https://c-rex.net/samples/ooxml/e1/part4/OOXML_P4_DOCX_bodyPr_topic_ID0EMGMKB.html) by default. Explicit clipping retains the full extracted paragraph. Shape autofit expands the text bounds. Normal autofit applies saved font and spacing reductions and can reduce the font further per paragraph down to six points if needed. The layout is bounded to 256 lines per paragraph. It does not reflow adjacent shapes or play animations.

Excel sheets without print margins or a print area use a compact grid. Print previews follow print order, manual breaks and percentage scales from 10% to 400%. A sheet-local `_xlnm.Print_Titles` range can repeat a contiguous row strip and column strip, including ranges that start inside the sheet. Merges stay together. A title boundary through a merge disables repetition on that axis. Repeated cells count toward the workbook preview budget. Only the first page supplies the table's positioned words. Later pages use `ArtifactWords` so CSV and text extraction retain a single table.

With `fitToPage`, the preview ignores manual breaks and searches for the largest whole percentage from 10% to 100% that meets `fitToWidth` and `fitToHeight`. A zero target leaves that axis free. If even 10% cannot meet the targets, the preview reports `sheet-scale`. With no explicit scale or fit mode, an oversized column can trigger a reduction to a whole percentage and a `sheet-auto-scale` warning. When a print setup omits the paper size, the preview uses Letter. Without a print setup element the preview retains its A4 fallback. Without a print area, an oversized merged group or a layout over budget can require the compact grid.

A sheet-local `_xlnm.Print_Area` selects individual cells, rectangular A1 ranges, full rows or full columns within the used grid. Comma-separated areas are paginated in order with a shared scale. The reader accepts quoted sheet names and doubled apostrophes. Print areas use default margins of 54 points when absent. Images of printed pages clip charts and merged cells to the selected region. A merge whose origin falls outside the selection omits its text. Same-sheet names, `OFFSET`, `INDEX` and ranges ending in `INDEX` can select cells dynamically. Dimensions can use `COUNT`, `COUNTA`, `ROWS` and `COLUMNS`. Whole-column counts scan stored cells within the evaluation budget. Unsupported expressions, other sheets and invalid or entirely empty addresses can suppress the sheet preview and report `sheet-print-area`. The usual page and cell budgets still apply. **Print areas do not restrict access to data.** CSV, JSON and text extraction retain the worksheet outside the selected areas.

Charts crossing a page break are clipped to each page body. Extended JSON preserves the individual clips and a single cached table per chart. Drawings do not create extra pages beyond the grid. A single-page chart extending outside the printable area may move or shrink with `sheet-chart-fit`. The Excel preview budget allows 20,000 grid cells shared across the workbook and 128 pages with dimensions up to 8,192 points per axis. Tables can still be extracted when preview limits are exceeded. Markdown and CSV can include hidden data.

### Markdown output policies

To match Python Docling's Office heading conventions, use ToDoclingMarkdown().
Word titles remain at level one and sections move down one level, capped at six.
Excel worksheet names stay in the model and are omitted from this export.
ToMarkdown() retains worksheet names and uses the original Word outline levels.

`ToHtml()` writes an article with escaped markup and restricted link schemes.
`ToHtml(true)` can embed local image bytes. DnetDocLab uses this export.
Neither option emits remote image sources. Markdown references, container
boundaries and HTML block markers survive `ToJson(true)` round trips.

Use `ToTrustedGfmHtml()` **only with trusted Markdown**. It emits a fragment,
preserves raw tags, event handlers, arbitrary links and image URLs and can
cause scripts or network requests when another application renders the result.
GFM tag filtering alone does not make HTML safe. The optional `filterTags` and
`extendedAutolinks` flags default to true. The [comparison tool](../../tools/e2e/docling-corpus/README.md)
reports both fixed configurations and the settings used in each specification chapter.
Use `ToTrustedCmarkGfmHtml()` for the cmark-gfm rendering conventions. This opt-in profile changes code language attributes, task inputs, directly nested strong emphasis, numeric entities, inline comments and some URL, email and XMPP autolinks. The same trust restrictions apply. The test corpus compares normalized HTML, so whitespace and serialization can still differ.

The named character data is generated from Python's HTML5 table. Conversion runs
in C# using the data embedded in the assembly.

### PDF image streams

Embedded images support selected 1, 2, 4, 8 and 16-bit streams, one-bit stencils and [Group 3](https://www.itu.int/rec/T-REC-T.4/en) and [Group 4](https://www.itu.int/rec/T-REC-T.6/en) fax data. The [JBIG2](https://www.itu.int/rec/T-REC-T.88/en) reader handles bounded stripes, including pages with a height supplied by the PDF image dictionary, and composites MMR and arithmetic generic regions, including adaptive templates. Text regions and symbol dictionaries can use arithmetic coding or standard Huffman tables independently. Horizontal and transposed strips, raw and MMR collective bitmaps, and arithmetic and MMR halftones are supported. Both refinement templates work with symbol dictionaries, aggregates, individual text instances and page or intermediate regions. Type 53 segments can supply custom Huffman tables. Compatible symbol dictionaries can reuse retained bitmap and refinement statistics. Limits include 4,096 rows per table, 65,536 range rows overall and 4 MiB of retained contexts.

[Type JPXDecode](https://www.itu.int/rec/T-REC-T.800) images retain their original JP2 or J2C bytes. Call `image.DecodeJpeg2000()` to obtain a separate PNG or null for unsupported data. The C# decoder supports tiled images, successive quality layers and LRCP, RLCP, RPCL, PCRL and CPRL progression with default precincts. It handles unsigned gray and RGB with uniform 1–16 bit precision (subject to coefficient limits), reversible 5/3 and irreversible 9/7 transforms, and sYCC with 4:4:4, 4:2:2 or 4:2:0 sampling. For raw codestreams with two horizontally subsampled planes it assumes sYCC. The decoder limits output to 12 million component samples, 4,096 tiles and 64 layers. It requires ordinary MQ coding, a zero grid origin and one tile part per tile. A trailing opacity channel can be indicated by JP2 CDEF or PDF SMaskInData. The decoder handles straight and premultiplied samples and supported restricted gray or RGB ICC profiles. Arbitrary channel remapping and tile-specific coding overrides remain unsupported.

Use `document.LogicalTables()` to join Word table fragments without repeating header rows, or join adjacent pages of the same tagged PDF table while preserving the original page blocks. Table attributes on tagged cells can define row and column spans.

PDF updates are accepted for validated chains of classic cross-reference sections, hybrid supplements and selected cross-reference streams with direct generation-zero objects or compressed entries in a new object stream in the same revision. Unsupported update chains fail instead of falling back to an older revision. A scan can yield embedded images but requires a separate OCR workflow for searchable text.

Standard Docling JSON import accepts both `$ref` and Python model dumps with `cref`. It follows nested groups, imports selected and unselected checkboxes, and keeps list markers. Extended JSON also records Word table fragment ordinals and repeated headers.

## Retrieval

`Chunk(maxWords, overlapWords)` retains the simple whitespace window API. The `Chunk(ChunkOptions)` overload groups prose by section, source and page, prefers sentence boundaries, skips repeated headers and footers, keeps fitting code together and repeats table headers when the budget allows. Oversized blocks can span windows. Each result includes a deterministic identifier for the same document, options and ordering, heading path, inclusive block range, unit count, source, page and available bounds. The identifier serves as a lookup key, without cryptographic guarantees.

Word counts use runs of non-whitespace characters. For a byte budget set `Tokenizer = new BpeTokenizer([])`. Pass an ordered collection of merged UTF-8 strings to add byte-pair merges. For the [cl100k_base](https://github.com/openai/tiktoken/blob/main/tiktoken_ext/openai_public.py) ordinary-text rules, load matching ranks and set `TokenCounter = tokenizer.CountCl100K`. For o200k_base use `TokenCounter = tokenizer.CountO200K` with that vocabulary. No vocabulary is bundled. Strings resembling special tokens count as ordinary text. Overlap retains whole words within prose where possible. A token budget too small for one Unicode scalar fails explicitly.

Set `ReservedUnits` to leave space for a prompt or special tokens. The available content budget is `MaxUnits - ReservedUnits`. For an existing tokenizer, pass a deterministic `Func<string,int>` in `TokenCounter` and leave `Tokenizer` unset. It must return a positive count for nonempty input. The callback runs on candidate prefixes as well as final chunks.

For a local vocabulary, supply one Base64 byte sequence and a unique nonnegative rank per line, separated by a space. The tokenizer supports up to 500,000 entries. JSON Lines output writes one record at a time to an open UTF-8 stream.

```csharp
using var ranks = File.OpenText("vocabulary.tiktoken");
var options = new ChunkOptions { MaxUnits = 512, Overlap = 32, Tokenizer = BpeTokenizer.FromRanks(ranks) };
using var output = File.Create("chunks.jsonl");
RetrievalExport.WriteJsonLines(output, doc.Chunk(options));
```

## Streams and limits

`DocumentConverter.ReadPdfPages(bytes)` indexes the input once and decodes each requested page on demand. Enumeration checks cancellation between pages. It supports unencrypted digital PDFs. Image indices restart on each page. The caller retains the byte array throughout enumeration. Full conversion is required for bookmarks and repeated-margin classification. For seekable streams, `DocumentConverter.ReadPdfPages(stream)` reads from the current position through a 32 KiB window and restores the position on disposal. The default stream limit is 128 MiB. Direct-length streams can be skipped during indexing. The object index, requested images, font data and decoded content still consume memory.

```csharp
foreach (var (page, blocks, pictures) in DocumentConverter.ReadPdfPages(bytes, cancellationToken: token))
    Console.WriteLine($"{page.Number} {blocks.Count} {pictures.Count}");

using var stream = File.OpenRead("report.docx");
var report = DocumentConverter.ConvertPackage(stream, "report.docx");
```

`ConvertPackage` opens a readable, seekable ZIP stream directly and restores its original position. It accepts DOCX, XLSX, PPTX, EPUB and OpenDocument. Package member names must be unique, relative and free of empty, dot or parent segments. Explicit directory entries with a trailing slash are allowed. The XML reader consumes each entry directly from the ZIP decompressor. Each part read, including media, must match its declared length and CRC-32. Unused payloads are skipped. A checksum cannot authenticate the file. The parsed tree and retained media still use memory. The expansion limits are 16 MiB per entry and 48 MiB per conversion.

`DocumentConverter.ReadTextBlocksAsync(reader)` streams plain text by paragraph, normalizing line breaks to LF. The default limit per paragraph is 1,048,576 UTF-16 code units. `ReadDelimitedRowsAsync(reader, delimiter: ',')` streams CSV rows and handles escaped quotes and embedded newlines across reads. Pass `'\t'` for TSV. Each row defaults to the same character limit as a paragraph and at most 250,000 columns. Both streaming APIs support cancellation.

`ConvertAsync(input, fileName, progress: progress, cancellationToken: token)` reports bytes read and checks cancellation during input. For a readable, seekable `MemoryStream` at offset zero, the default path reads Office, OpenDocument and EPUB archives by entry, PDF by byte range and TXT, TEXT, CSV and TSV by line. It leaves the stream at its end. Signed ranges may require reading the entire PDF. The converted model and individual text values still occupy memory. Other inputs, progress callbacks and cancellable reads use buffered conversion. A seekable stream with a known remaining length can use one input buffer. The streaming APIs leave the caller's input open.

The default input limit is 32 MiB. Pass `maxBytes` to `Convert` or `ConvertAsync` to choose a limit up to 128 MiB. ZIP packages allow 10,000 entries, 16 MiB per extracted part and 48 MiB total reads. Package XML rejects DTDs and limits depth to 80, reader events to 750,000 and attributes to 750,000 per part and 1,024 per element. Markdown exports allow 32 Mi UTF-16 code units including separators, heading markers and embedded image URLs. The PDF stream budget stays at 32 MiB. Chunk output is capped at 100,000 windows and 32 Mi UTF-16 code units. Invalid data, unsupported features and exceeded limits can raise exceptions. The guards cover common expansion paths and do not guarantee a fixed total memory footprint. Treat generated Markdown as untrusted input to any downstream renderer. `DocumentBlock.ToCsv()` preserves cell contents, including spreadsheet formulas. Import untrusted CSV as text. DnetDocLab applies a separate spreadsheet export policy.

## Verification

Run from the repository root with the repository SDK and Playwright installed.

```sh
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~Docling
tools/e2e/docling/run.sh
samples/DnetDocLab/test.sh
dotnet run --project tools/e2e/docling-perf -c Release
node tools/e2e/docling-corpus/check-reference.mjs
dotnet run --project tools/e2e/docling-corpus -c Release -- docs tools/e2e/docling-corpus/samples
tools/check-docling-package.sh
```

The corpus command also accepts local file and directory paths. Add a UTF-8 `name.ext.expected.md` beside an input to check expected Markdown after normalizing line endings. The package check compares two builds, runs an independent .NET 10 consumer and writes the package and symbols under `artifacts/packages`. Pass `--version 1.1.0` to check a local stable candidate without changing the repository version or publishing to NuGet.org.

See the [acceptance matrix](../../docs/docling/acceptance.md) and [DnetDocLab](../../samples/DnetDocLab/README.md).
