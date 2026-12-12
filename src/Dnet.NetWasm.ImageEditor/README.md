# Dnet.NetWasm.ImageEditor

The browser package for [DnetImageEditor](https://github.com/ValdtechSSO/DnetNetWasmUI) includes the Canvas bindings and depends on Dnet.Photon. The C# engine runs inside the existing NetWasm application.

```csharp
using Dnet.NetWasm.ImageEditor;

var services = new Services().AddDnet().AddDnetImageEditor();
```

- The default registration and `new ImageEditorBrowser()` use `ImageEditorEngine.DnetPhoton`. No additional WASM module is published or downloaded.
- Canvas handles decoding, editing, previews and native-size exports. If `MaxOutputDimension` reduces the selection, Dnet.Photon applies Lanczos3 and encodes PNG, JPEG or lossless WebP. JPEG composites onto white before resizing. Unedited images keep their original bytes.
- Pictures stay in the browser. The editor passes bytes between .NET and JavaScript without base64.

## Upgrading

Publish to an empty directory so files from an earlier deployment do not remain on the server.
To compare with the original engine, explicitly register `services.AddDnetImageEditor(ImageEditorEngine.Photon)`
and serve the Photon 0.3.3 files `photon_rs.js`, `photon_rs_bg.wasm` and their licence under
`_content/Dnet.NetWasm.ImageEditor/photon/` relative to the app base. The original engine requires
those files for reduced exports. The repository keeps the pinned reference and notices in
`tools/e2e/photon/reference/` for tests.
