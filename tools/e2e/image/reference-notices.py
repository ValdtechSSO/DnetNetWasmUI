"""Reproduce the lab-only Photon dependency notices (Python 3.11+, no Rust build)."""
import argparse
import hashlib
import subprocess
import tarfile
import tomllib
from collections import defaultdict
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--cache", type=Path, default=Path("artifacts/license-audit"))
parser.add_argument("--write", action="store_true", help="Update the reviewed output instead of comparing it")
args = parser.parse_args()
args.cache.mkdir(parents=True, exist_ok=True)
reference = Path(__file__).parent / "reference"
rust = "3f43b1a636738f41c48df073c5bcb97a97bf8459"


def verified(name, url, expected):
    path = args.cache / name
    if not path.exists():
        subprocess.run(["curl", "-fsSL", "--retry", "2", "--max-time", "60", url, "-o", str(path)], check=True)
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError(f"Unexpected digest for {url}")
    return path


def crate(name, version, checksum):
    file = f"{name}-{version}.crate"
    return tarfile.open(verified(file, f"https://static.crates.io/crates/{name}/{file}", checksum))


def read(archive, name):
    return archive.extractfile(name).read().decode("utf-8-sig").replace("\r\n", "\n").strip()


with crate("photon-rs", "0.3.3", "06e9b6d764d6656aba14f5ae43fbf48ce98ff1b1a6beb4d2e801eb0729f88773") as archive:
    lock = tomllib.loads(read(archive, "photon-rs-0.3.3/Cargo.lock"))["package"]
    if read(archive, "photon-rs-0.3.3/LICENSE.md") != (reference / "LICENSE.md").read_text().strip():
        raise ValueError("Reference licence differs from the Rust release")

# Keep a conservative superset of build and optional dependencies, excluding
# benchmarks and platform-specific branches. Cargo.lock does not record linked symbols.
packages = {(p["name"], p["version"]): p for p in lock}
pending = ["photon-rs"]
selected = {}
while pending:
    dependency = pending.pop()
    name, *version = dependency.split()
    if name in {"criterion", "winapi", "wasi", "winapi-util", "windows-sys", "libc", "hermit-abi"}:
        continue
    [key] = [k for k in packages if k[0] == name and (not version or k[1] == version[0])]
    if key in selected:
        continue
    selected[key] = packages[key].get("checksum")
    pending.extend(packages[key].get("dependencies", []))
del selected["photon-rs", "0.3.3"]
# These two versions are also visible in the npm WASM's Rust standard library paths.
selected["dlmalloc", "0.2.7"] = "d9b5e0d321d61de16390ed273b647ce51605b575916d3c25e6ddf27a1e140035"
selected["hashbrown", "0.15.2"] = "bf151400ff0baff5465007dd2f3e717f3fe502074ca563069ce3a6629d07b289"

texts = defaultdict(list)
phf = verified("phf-MIT", "https://raw.githubusercontent.com/sfackler/rust-phf/c0b9ef98e798f807f94544aeb0fff429ef280efc/LICENSE",
               "d8870d5e2ab20fc50915b711c5aa7588131c9abcc1bcb980da1efd7486522a46")
bsd = verified("nalgebra-BSD", "https://raw.githubusercontent.com/dimforge/nalgebra/8ecd37ebc82339a134ba3c263b291eaf674140dc/LICENSE",
               "0027599fb41ad7c0fcc0c46017363d3266da2a79f536a84bee1640cdd013d317")
mit = verified("Rust-MIT", f"https://raw.githubusercontent.com/rust-lang/rust/{rust}/LICENSE-MIT",
               "23f18e03dc49df91622fe2a76176497404e46ced8a715d9d2b67a7446571cca3")
texts[mit.read_text().strip()].append(f"Rust standard library, Rust Project Developers, {rust}")
for (name, version), checksum in sorted(selected.items()):
    label = f"{name} {version}"
    with crate(name, version, checksum) as archive:
        root = f"{name}-{version}/"
        files = {path[len(root):] for path in archive.getnames() if path.count("/") == 1}
        for extra in ["COPYRIGHT", "LICENSE-UNICODE", "COPYING"]:
            if extra in files:
                texts[read(archive, root + extra)].append(label)
        if name == "color_quant":
            source = read(archive, root + "src/lib.rs")
            texts[source.split("/*", 1)[1].split("*/", 1)[0].strip()].append(label)
        if name == "nalgebra":
            texts[bsd.read_text().strip()].append(label + " (historical BSD terms, see note above)")
        if name.startswith("phf"):
            body = phf.read_text().strip()
        elif name == "wee_alloc":
            continue  # Covered with memory_units below.
        elif name in {"node-sys", "siphasher"}:
            body = mit.read_text().strip()
        elif name == "wide":
            body = read(archive, root + "LICENSE-ZLIB.md")
        else:
            filename = next(f for f in ["LICENSE-MIT", "LICENSE-MIT.md", "LICENSE", "LICENSE.md"] if f in files)
            body = read(archive, root + filename)
        if name == "memory_units":
            texts[body].append("wee_alloc 0.4.5")
        if "Apache License" in body and "TERMS AND CONDITIONS" in body and name != "custom_derive":
            body = "Apache License 2.0. See the accompanying LICENSE.md."
            if name in {"nalgebra", "simba"}:
                body += "\nCopyright 2020 Sébastien Crozet"
        texts[body].append(label)

parts = ["""Photon 0.3.3 Rust reference only

These notices accompany the unmodified npm WASM, separately from the C# packages.
The inventory uses photon-rs 0.3.3 Cargo.lock, including possible build-time and
optional dependencies. It is not a reconstruction of the publisher's link map.
For alternatives, the reproduced terms are the selected licence. Apache-2.0
and the Independent JPEG Group acknowledgement are in the accompanying
LICENSE.md and THIRD-PARTY-NOTICES.md.

nalgebra 0.30.1 lists BSD-3-Clause in Cargo.toml but ships an Apache-2.0
LICENSE and README. Both the historical BSD notice and Apache terms are provided.
wee_alloc is optional and disabled by default. Unmodified source for the
MPL-2.0 allocator and memory_units is available free of charge at
https://static.crates.io/crates/wee_alloc/wee_alloc-0.4.5.crate
https://static.crates.io/crates/memory_units/memory_units-0.4.0.crate

Additional source credits
font-rs, Copyright 2015 Google Inc. All rights reserved.
Modifications copyright (C) 2020 Alex Butler.
Roboto Regular, Copyright 2011 Google Inc. All Rights Reserved.
approx, Copyright 2015 Brendan Zabarauskas
rand_chacha, Copyright 2019 The CryptoCorrosion Contributors
toml, Copyright 2017 Serde Developers
rawpointer, Copyright 2016-2019 bluss and rawpointer developers.
matrixmultiply, Copyright 2016 - 2018 Ulrik Sverdrup "bluss"
Copyright (c) 2021 DutchGhost
Copyright (c) 2021 matrixmultiply authors
image documentation macro, Copyright (c) 2018 Guillaume Gomez"""]
for body, labels in texts.items():
    parts.append("\n".join(labels) + "\n\n" + body)
output = "\n\n".join(parts) + "\n"
output = "\n".join(line.rstrip() for line in output.split("\n"))
target = reference / "DEPENDENCY-LICENSES.txt"
if args.write:
    target.write_text(output, encoding="utf-8")
elif target.read_text(encoding="utf-8") != output:
    raise ValueError("Dependency notices have changed")
print(f"Verified the Photon reference inventory ({len(selected)} crate versions).")
