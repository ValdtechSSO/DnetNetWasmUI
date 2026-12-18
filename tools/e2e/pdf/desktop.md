# Dnet.Pdf Windows x64 desktop probe

Extract the complete archive to a new directory. The executable includes .NET. Acrobat and a license are separate requirements. The examples are synthetic. Cross-compilation supplies a test kit only.

## Native Acrobat Pro automation

Run `./PdfInterop.exe --acrobat-native native-check` on Windows with Acrobat Pro and Windows Script Host. From the repository root on macOS, use `dotnet run --project tools/e2e/pdf -c Release -- --acrobat-native native-check` with Acrobat Pro installed. macOS may require Automation access for the invoking process. A blocked application, denied permission or a timeout is a failed run. Leave Acrobat security settings intact.

The desktop host generates its own form and uses [Windows OLE](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/interapp/IAC_API_OLE_Objects.html) or [Mac Apple events](https://opensource.adobe.com/dc-acrobat-sdk-docs/library/interapp/IAC_API_AppleEvtObjects.html) to open a uniquely named local copy. It edits a field, recalculates, calls a document helper after the open event and saves. Dnet.Pdf independently checks the changed value, page count, approval, edition, platform, version and static appearance. Successful runs produce `pro-saved.pdf` and `approved.pdf` in a new directory. This exercises the document function directly. Keep the manual mouse check separate.

For a **trusted, reviewed** unsigned AcroForm use `./PdfInterop.exe --acrobat-fill-reviewed trusted.pdf changes.json new-output` or replace the executable with the macOS command above through `--`. The JSON object maps up to 128 editable text or multiline field names to strings, for example `{"customer":"Alicia Vega"}`. The adapter calls the desktop viewer, which may execute actions embedded in the input. Never run this on unreviewed content or connect it to uploads. The adapter checks values again after save. It rejects protected fields, signed inputs, XFA, a changed page count, mismatched values and an existing destination. No automatic printing or settings changes. A timeout stops only the script driver. Inspect the viewer if a modal dialog interrupted the operation.

## Manual Windows check

Open `pro-windows.pdf` in Acrobat Pro on Windows. Record the Windows and Acrobat versions. Check the visible fields and READY status. Click Approve, verify APPROVED and check the rotated edition, platform and version field. Leave the viewer's security settings unchanged. Save a separate copy as `pro-saved.pdf` and preserve it for independent verification.

In PowerShell from the extracted directory run

```powershell
.\PdfInterop.exe --verify-pro-win pro-saved.pdf approved.pdf
.\PdfInterop.exe --clip-form pro-saved.pdf clipped-output
.\PdfInterop.exe --strategic generated
```

Check the flattened approval and compare the clipped pairs with field highlighting off. Inspect the generated review thread, totals, contract, report headers and interactive values against the examples. Return the original saved PDF to the local release check in the production guide. The application identity reported by a PDF script is supporting evidence only. Keep the operator record separately.
