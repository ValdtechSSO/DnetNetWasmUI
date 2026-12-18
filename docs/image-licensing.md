# Dnet.Image licensing and redistribution

Reviewed on 2026-12-14 for the twelve Dnet.Image NuGet packages, the bundled image editor worker,
the standalone browser builds and the comparison-only Rust reference.

## Which terms apply?

The twelve NuGet packages Dnet.Image, Dnet.Image.Advanced, Dnet.Image.Animation, Dnet.Image.ColorManagement,
Dnet.Image.Drawing, Dnet.Image.Gpu, Dnet.Image.Gpu.Native, Dnet.Image.ModernFormats, Dnet.Image.Pdf, Dnet.Image.Scene, Dnet.Image.Typography and Dnet.Image.Vector declare
[Apache License 2.0](../src/Dnet.Image/LICENSE.md). The eleven extensions reference the core package. Scene also references Drawing and Typography. Vector uses Scene, Drawing and Typography. Pdf references Scene and Typography. Animation and Gpu reference Scene. Gpu ships its own JavaScript module and WGSL compute shader.
Gpu.Native uses Scene and pins [Brew.Wgpu 29.0.0.5](https://www.nuget.org/packages/Brew.Wgpu/29.0.0.5) on desktop.
The binding supplies wgpu-native binaries by platform through NuGet. Preserve the [native notices](../src/Dnet.Image.Gpu.Native/THIRD-PARTY-NOTICES.txt) with redistributed native builds.
Third-party material keeps the terms in the [core notices](../src/Dnet.Image/THIRD-PARTY-NOTICES.md)
and [ModernFormats notices](../src/Dnet.Image.ModernFormats/THIRD-PARTY-NOTICES.md).

The Dnet.NetWasm.ImageEditor integration uses the [commercial UI terms](../LICENSE.txt).
Its bundled Dnet.Image processor retains its own licence. The compiler has separate
[tooling terms](migration/environment.md#licences). Check eligibility for the actual organization
using the compiler. This inventory covers the browser runtime files distributed with the image builds.

## Source and attribution inventory

| Material | Origin and review | Distribution |
| --- | --- | --- |
| C# port of Photon | [photon-rs 0.3.3](https://github.com/silvia-odwyer/photon/tree/685f5b155b36c5611c08ca678bb78ddbab3edbac), Silvia O'Dwyer, 2023 | Apache-2.0, original licence, modification headers and attribution |
| Roboto Regular 2.137 | The unmodified input matches the font in the Rust release. Its name table identifies Google, 2011, and Apache-2.0. The embedded outlines and metrics are a compressed adaptation. | Apache-2.0 and description of changes |
| Text and noise | rusttype 0.9.2, ttf-parser 0.6.2, ab_glyph_rasterizer 0.1.5 including font-rs, perlin2d 0.2.6 | Apache-2.0, including the Google and Alex Butler rasterizer credits |
| Sampling, colour, text, compression and symbol ordering | image 0.24.9, imageproc 0.23.0, palette 0.6.1, jpeg-decoder 0.3.1, png 0.17.14, fdeflate 0.3.6 and [Rust sort](https://github.com/rust-lang/rust/tree/3f43b1a636738f41c48df073c5bcb97a97bf8459/library/core/src/slice/sort) | MIT texts and applicable copyrights |
| Math helpers | libm 0.2.8, FreeBSD msun routines | MIT and the SunPro attribution and permission |
| JPEG integer transform | [Independent JPEG Group 9a](https://www.ijg.org/files/jpegsrc.v9a.tar.gz) | Original [README](../src/Dnet.Image/README-IJG.txt), description of changes and acknowledgement |
| Managed codec sources | [Meziantou.Framework.Imaging 1.2.26](https://github.com/meziantou/Meziantou.Framework/tree/e8fb38de476f63e24f38eba1afc49fc71d5206a4/src/Meziantou.Framework.Imaging), 352 pinned C# files | Gérald Barré's MIT text and adaptation headers |
| JPEG XL | [libjxl 0.12.0](https://github.com/libjxl/libjxl/blob/v0.12.0/LICENSE), [0.13.0](https://github.com/libjxl/libjxl/blob/v0.13.0/LICENSE), [jixel 80d3aa2](https://github.com/awxkee/jixel/blob/80d3aa2/LICENSE.md) | BSD-3-Clause texts, credits and non-endorsement conditions |
| AV1 constants and tables | [Pinned AV1 specification](https://github.com/AOMediaCodec/av1-spec/tree/5e04f3f75e73a5898d7616c47c52f032144b8f80), transcribed through Meziantou | [Original AOMedia notice](../src/Dnet.Image.ModernFormats/LICENSE-AV1.txt) and source identifiers |
| Test corpus | The 20 imported files in third-party.json match the hashes and CC0-1.0 provenance of the [fixture manifest](https://github.com/meziantou/Meziantou.Framework/blob/e8fb38de476f63e24f38eba1afc49fc71d5206a4/tests/Meziantou.Framework.Imaging.Fixtures/manifest.json). | Tests only |
| Browser runtime | NetWasm 0.17.0, [upstream source notices](https://github.com/zion-sati/NetWasm/blob/6323b136847437296f759e1e8682588ba285cb7e/THIRD-PARTY-NOTICES.TXT), [dotnet/runtime](https://github.com/dotnet/runtime/blob/v10.0.0/LICENSE.TXT) | [Runtime pack, GC, CoreLib and native archive notices](../src/Dnet.Image.Worker/NETWASM-NOTICES.txt), including archives that may be trimmed |

The Meziantou upstream inventory also identifies OpenEXR, PixiJS, libdeflate, ImageProcessor
and ImageMagick in other modules. The corresponding OpenEXR codec, colour-matrix presets,
DeflateInflater and AutoCropAnalyzer are outside the imported subset. Recheck upstream notices
before adding files. The C# port uses its own compression paths and crop implementation.

## Distribution checklist

* For source distributions retain the original copyrights, attribution and change notices.
  Mark further modifications prominently in the affected files. Preserve applicable NOTICE content
  and licence files under [Apache-2.0 section 4](https://www.apache.org/licenses/LICENSE-2.0#redistribution).
  Use upstream names to identify origin without suggesting endorsement.
* For binaries and AOT applications keep the core LICENSE.md, LICENSE-image-MIT,
  THIRD-PARTY-NOTICES.md and README-IJG.txt. Include the separate ModernFormats notices and
  LICENSE-AV1.txt when using that extension. Keep the two sets of notices in separate folders.
  This software is based in part on the work of the Independent JPEG Group.
* The editor NuGet contains the core notices under `notices/Dnet.Image/` and publishes
  the web copies with runtime notices under `_content/Dnet.NetWasm.ImageEditor/notices/Dnet.Image/`.
  The browser copy of LICENSE-image-MIT has a .txt suffix. Standalone hosts using
  [Dnet.Image.Notices.props](../src/Dnet.Image.Notices.props) publish a `notices/` directory.
* DnetImageLab serves its C# notices under `precision/notices/`. Keep the entire `reference/`
  directory with the original JS adapter, [SIMD rebuild](../samples/DnetImageLab/SIMD.md) of Photon 0.3.3 and notices. Both pages expose the texts through Doc → Licenses.
  The C# NuGet packages ship without these comparison binaries.

## Evidence and limits

The npm JS, WASM and licence retained under `tools/e2e/image/reference/` matched the 0.3.3 tarball byte for byte. The Rust crate archive
contains the same Photon licence. Neither archive supplies a separate Photon NOTICE file.
The lab's [Rust notices](../tools/e2e/image/reference/DEPENDENCY-LICENSES.txt) conservatively cover 95
crate versions from the published lockfile and paths in the WASM. The original publisher supplies
no exact link map. Build-time and optional entries can appear. The reference's nalgebra 0.30.1
manifest says BSD-3-Clause while its shipped LICENSE and README indicate Apache-2.0. The inventory
preserves both sets of terms. This discrepancy concerns the Rust reference only.

These checks cover identified source and binary notices. They cannot establish patent clearance,
identify uncredited copying or confirm a third party's ownership. Review the [AOMedia terms](https://aomedia.org/about/legal/)
and [H.265 patent statements](https://www.itu.int/net4/ipr/search.aspx?class=PS&field=anokwcvd&opt=-1&prod=H.265&rec=H.265&sector=ITU-T)
for the products and jurisdictions concerned, particularly when distributing HEIC support.
No patent licence or commercial agreement has been obtained by this review.

## Reproduce the checks

From the repository root, with the twelve packages and the editor packed into `artifacts/packages`:

```sh
node tools/check-third-party.mjs
python3 tools/check-image-licenses.py artifacts/packages
samples/DnetImageLab/test.sh
tools/check-external-consumer.sh
```

The package check reads the nuspec files, dependency lists and actual bytes in each archive.
Pass `--lab`, `--editor-site`, `--doc-site` or `--parallel-site` with the respective publish directories
to check the deployed copies. The browser tests open the notices in Chromium and WebKit.

Run `python3 tools/e2e/image/reference-notices.py` with Python 3.11+ and curl to verify the Rust
inventory from hashed source downloads. The cache defaults to `artifacts/license-audit`.
Use `--write` only when intentionally regenerating the notices. On upgrades, review changed
sources, licences and dependency trees before updating [third-party.json](../third-party.json).
For a NetWasm SDK update, refresh the runtime pack LICENSE.txt, upstream THIRD-PARTY-NOTICES.TXT,
.NET MIT text and native zlib-ng and OpenSSL licence files in NETWASM-NOTICES.txt.
The WOFF2 reader uses System.IO.Compression.Brotli. The runtime notices include the Brotli
section of the .NET 10.0.15 browser runtime THIRD-PARTY-NOTICES.TXT. When changing runtime
versions, compare that section and check the published graphics module's notices.
