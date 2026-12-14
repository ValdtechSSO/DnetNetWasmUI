# Third-party notices

The browser reference tests use the unchanged npm distribution. DnetImageLab
uses the same JavaScript bindings with a separate SIMD build of the Rust module.

## Photon 0.3.3

- Files: `photon_rs.js`, `photon_rs_bg.wasm`
- Source: `@silvia-odwyer/photon` 0.3.3 on npm and `photon-rs` 0.3.3 on crates.io (`https://github.com/silvia-odwyer/photon`)
- Licence: Apache License 2.0; the full text is `LICENSE.md`, served with the files
- Copyright 2023, Silvia O'Dwyer and the Photon contributors

The public lab's photon_rs_bg.wasm is a rebuild by the DnetImageLab project
using the unmodified crate and its Cargo.lock, rustc nightly 2025-01-04 with
target feature +simd128 and wasm-bindgen 0.2.95. The published npm binary
does not enable SIMD. Build instructions and SHA-256 digests are available at
https://github.com/ValdtechSSO/DnetNetWasmUI/blob/main/samples/DnetImageLab/SIMD.md

This software is based in part on the work of the Independent JPEG Group.
See DEPENDENCY-LICENSES.txt for additional notices from the reference release's
Rust dependency tree and the source locations of the optional MPL components.
The C# packages do not ship this Rust module.
