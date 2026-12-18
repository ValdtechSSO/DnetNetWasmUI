# Dnet.Pdf Windows x64 desktop probe

Extract the complete archive to a new directory. The executable includes .NET. Acrobat and a license are separate requirements. The examples are synthetic. Cross-compilation supplies a test kit only.

Open `pro-windows.pdf` in Acrobat Pro on Windows. Record the Windows and Acrobat versions. Check the visible fields and READY status. Click Approve, verify APPROVED and check the rotated edition, platform and version field. Leave the viewer's security settings unchanged. Save a separate copy as `pro-saved.pdf` and preserve it for independent verification.

In PowerShell from the extracted directory run

```powershell
.\PdfInterop.exe --verify-pro-win pro-saved.pdf approved.pdf
.\PdfInterop.exe --clip-form pro-saved.pdf clipped-output
.\PdfInterop.exe --strategic generated
```

Check the flattened approval and compare the clipped pairs with field highlighting off. Inspect the generated review thread, totals, contract, report headers and interactive values against the examples. Return the original saved PDF to the local release check in the production guide. The application identity reported by a PDF script is supporting evidence only. Keep the operator record separately.
