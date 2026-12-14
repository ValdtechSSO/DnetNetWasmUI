#!/usr/bin/env bash
# Two locked Photon builds. Run separately from the timed browser sessions.
set -euo pipefail
root="$(cd "$(dirname "$0")"/../../../.. && pwd)"
cd "$root"
out="${1:-artifacts/image/simd/builds}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
export CARGO_HOME="${CARGO_HOME:-$HOME/.cargo}"
export RUSTUP_TOOLCHAIN=nightly-2025-01-04
[[ "$(rustc -V)" == 'rustc 1.86.0-nightly (3f43b1a63 2025-01-03)' ]]
[[ "$(wasm-bindgen --version)" == 'wasm-bindgen 0.2.95'* ]]

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
cd "$tmp"
crate=photon-rs-0.3.3.crate
curl -fsSL --retry 2 "https://static.crates.io/crates/photon-rs/$crate" -o "$crate"
echo "06e9b6d764d6656aba14f5ae43fbf48ce98ff1b1a6beb4d2e801eb0729f88773  $crate" | shasum -a 256 -c -
tar -xf "$crate"
cd photon-rs-0.3.3
for variant in control simd; do
    flag=-simd128
    if [[ "$variant" == simd ]]; then flag=+simd128; fi
    # Remap the registry path in panic messages. Keep the two profiles identical.
    CARGO_ENCODED_RUSTFLAGS="$(printf '%s\037%s\037%s' "--remap-path-prefix=$CARGO_HOME=/cargo" -C "target-feature=$flag")" \
        cargo build --locked --lib --release --target wasm32-unknown-unknown
    wasm-bindgen --target web --out-dir "$out/$variant" target/wasm32-unknown-unknown/release/photon_rs.wasm
    cmp "$out/$variant/photon_rs.js" "$root/tools/e2e/image/reference/photon_rs.js"
    shasum -a 256 "$out/$variant/photon_rs_bg.wasm"
done
