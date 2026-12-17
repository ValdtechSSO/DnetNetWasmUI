# Dnet.Pdf

Managed PDF editing and generation for .NET 10 and NetWasm AOT. Preview release. Dnet.Pdf reuses the version-matched Dnet.Docling object index. Rendering is optional. This package makes no network requests.

```csharp
using Dnet.Pdf;

var document = new PdfReport("Sales")
    .Paragraph("December report")
    .Table(["Product", "Units"], [["Support", "2"], ["License", "4"]])
    .Document;
document.SetLanguage("en");
document.AddNote(0, new PdfBox(40, 740, 20, 20), "Check units");
using var output = File.Create("sales.pdf");
document.Save(output);
```

```csharp
using Dnet.Pdf;

using var input = File.OpenRead("sales.pdf");
var document = PdfDocument.Open(input);
document.RotatePage(0, 90);
document.AddPage();
document.AddText(1, "Appendix", 40, 760, 16);
document.SetBookmarks([new("Sales", 0), new("Appendix", 1)]);
File.WriteAllBytes("new.pdf", document.Save(PdfSaveMode.Compact));
```

## Editing contract

- Each document has a single owner. Open takes a private snapshot. A stream must be seekable and is consumed from its current position. This is an in-memory object index. Maximum input and output are each 128 MiB. Object numbers are limited to 99,999 and the page count to 10,000. Individual decoders impose additional bounds.
- Indices are zero-based. Coordinates use unrotated PDF user units from the bottom left. CropBox hides content. Page rotation does not change drawing coordinates.
- Full output writes reachable objects with new object numbers. It retains referenced metadata, actions, attachments and other resources. Inspect object IDs again after opening a new file. Compact also shares byte-identical plain command streams and compresses eligible streams when this saves space. Neither mode is a general sanitizer.
- Incremental output preserves the original prefix, including previous values. It requires an existing non-linearized base revision. Save never changes the base. Reopen the returned file to append another revision. Always use an empty output distinct from the source and discard partial output on error.
- Open rejects encrypted inputs, nonzero object generations and escaped dictionary keys. Signed documents detected by the reader cannot be saved. Signature detection does not validate trust. Do not edit documents requiring preservation of signatures, archival conformance or accessibility guarantees.
- Assembly imports the selected page graph and its dependencies. Document-level metadata and name trees stay with the source. Direct links must target included pages. Form, layer and tagged imports are unsupported. Avoid importing pages with named destinations dependent on source catalog entries.
- Text drawing and reports use unembedded Courier and printable Latin-1. Report cells must fit a single line. ReplaceText matches complete Tj strings with explicit WinAnsi Type 1 fonts in plain or Flate streams. It does not interpret arbitrary character maps, change text flow or remove old revisions. For shaped Unicode vector pages, generate a file with Dnet.Image.Pdf and import compatible pages.
- FillFields delegates to the existing incremental Docling writer. Previous values remain in the file. The optional Dnet.Pdf.Rendering package can export a raster-only copy.
- TaggedText supplies basic heading and paragraph structure, language and XMP. Inspect returns observations for selected conditions. Neither operation certifies PDF/A or PDF/UA.

## Protection and signing

SaveEncrypted writes AES-256 R6 output with separate printable ASCII user and owner credentials. All user operations are allowed. Use a platform providing .NET cryptography. Credentials are supplied as managed strings and should never be logged. Validate integration on the target platform. Only desktop .NET encryption has been tested.

Sign accepts a synchronous callback that signs two ordered byte ranges as one detached DER CMS message. It creates one invisible approval field in a full copy without an existing AcroForm. Key custody, CMS creation, signature verification, trust, revocation and time policies belong to the caller. Signature placement alone makes no PAdES claim.

See the [implementation ledger](../../docs/pdf/ledger.md) for evidence, reproducible checks and open work.
