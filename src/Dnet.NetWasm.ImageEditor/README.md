# Dnet.NetWasm.ImageEditor

The browser side of the [Dnet.NetWasm](https://github.com/ValdtechSSO/DnetNetWasmUI) image editor (`DnetImageEditor`):
its `[JSImport]` module and Photon, the WebAssembly image library it uses to resample exports.

```csharp
var services = new Services().AddDnet().AddDnetImageEditor();   // using Dnet.NetWasm.ImageEditor;
```

- The editor's script is bundled into the app. Photon (about 500 KiB Brotli) is served at
  `_content/Dnet.NetWasm.ImageEditor/photon/` and downloaded only once an editor opens a picture.
- Pictures never leave the browser: they cross between .NET and the page as bytes, without base64.
- Content Security Policy: Photon needs `'wasm-unsafe-eval'`, which NetWasm apps already allow.

Third-party: Photon 0.3.3 (Apache-2.0), see `THIRD-PARTY-NOTICES.md`. Guide: `docs/guide/image-editor.md` in the repository.
