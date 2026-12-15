"""Check the licence payloads in the actual NuGet archives and optional browser publications."""
import argparse
import json
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile

root = Path(__file__).resolve().parents[1]
src = root / "src"
core = src / "Dnet.Image"
modern = src / "Dnet.Image.ModernFormats"
editor = "Dnet.NetWasm.ImageEditor"
version = ET.parse(root / "Directory.Build.props").findtext(".//DnetNetWasmVersion")
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("packages", type=Path)
parser.add_argument("--image-release-list", type=Path,
                    help="Validate only the image family and write its package IDs in publication order")
parser.add_argument("--lab", type=Path)
parser.add_argument("--editor-site", type=Path)
parser.add_argument("--doc-site", type=Path)
parser.add_argument("--parallel-site", type=Path)
args = parser.parse_args()
core_files = [core / f for f in ("LICENSE.md", "LICENSE-image-MIT", "THIRD-PARTY-NOTICES.md", "README-IJG.txt")]
modern_files = [modern / "THIRD-PARTY-NOTICES.md", modern / "LICENSE-AV1.txt"]
reference = root / "tools/e2e/image/reference"
runtime = src / "Dnet.Image.Worker/NETWASM-NOTICES.txt"
image_packages = [
    "Dnet.Image", "Dnet.Image.Advanced", "Dnet.Image.Drawing", "Dnet.Image.Typography",
    "Dnet.Image.ColorManagement", "Dnet.Image.ModernFormats", "Dnet.Image.Scene",
    "Dnet.Image.Vector", "Dnet.Image.Animation", "Dnet.Image.Pdf", "Dnet.Image.Gpu", "Dnet.Image.Gpu.Native",
]


def require(condition, message):
    if not condition:
        raise ValueError(message)


def matches(source, data, target):
    require(source.read_bytes() == data, f"{target} differs from {source}")


def web_name(file):
    return file.name if file.suffix else file.name + ".txt"


def verify_site(site, include_modern=False):
    matches(runtime, (site / "notices/Dnet.Image" / runtime.name).read_bytes(), site)
    for file in core_files + (modern_files if include_modern else []):
        target = site / "notices" / file.parent.name / web_name(file)
        matches(file, target.read_bytes(), target)


def verify_package(name):
    archive = args.packages / f"{name}.{version}.nupkg"
    with ZipFile(archive) as package:
        metadata = ET.fromstring(package.read(name + ".nuspec")).find("{*}metadata")
        licence = metadata.find("{*}license")
        expected = root / "LICENSE.txt" if name == editor else core / "LICENSE.md"
        require(licence.get("type") == "file" and licence.text == expected.name, f"Unexpected licence in {name}")
        matches(expected, package.read(expected.name), archive)
        if name != editor:
            if args.image_release_list:
                tfm = "net10.0-netwasm1.0" if name == "Dnet.Image.Gpu" else "net10.0"
                base = f"lib/{tfm}/{name}"
                for file in ("README.md", base + ".dll", base + ".xml"):
                    require(package.getinfo(file).file_size > 0, f"Empty {file} in {archive}")
                with ZipFile(archive.with_suffix(".snupkg")) as symbols:
                    require(symbols.getinfo(base + ".pdb").file_size > 0, f"Missing symbols for {name}")
                    for bundle in (package, symbols):
                        spec = ET.fromstring(bundle.read(name + ".nuspec")).find("{*}metadata")
                        require(spec.findtext("{*}id") == name and spec.findtext("{*}version") == version,
                                f"Unexpected package identity in {bundle.filename}")
                for dep in metadata.iterfind(".//{*}dependency"):
                    if dep.get("id").startswith("Dnet.Image"):
                        require(dep.get("version") == version and
                                dep.get("id") in image_packages[:image_packages.index(name)],
                                f"Check release order and dependency version for {name}")
            dependencies = {item.get("id") for item in metadata.iterfind(".//{*}dependency")}
            expected_dependencies = set() if name == core.name else {core.name}
            if name in ("Dnet.Image.Scene", "Dnet.Image.Vector"):
                expected_dependencies.add("Dnet.Image.Drawing")
            if name in ("Dnet.Image.Gpu", "Dnet.Image.Gpu.Native", "Dnet.Image.Vector", "Dnet.Image.Pdf", "Dnet.Image.Animation"):
                expected_dependencies.add("Dnet.Image.Scene")
            if name in ("Dnet.Image.Scene", "Dnet.Image.Pdf", "Dnet.Image.Vector"):
                expected_dependencies.add("Dnet.Image.Typography")
            if name == "Dnet.Image.Gpu.Native":
                expected_dependencies.add("Brew.Wgpu")
                binding, = [item for item in metadata.iterfind(".//{*}dependency") if item.get("id") == "Brew.Wgpu"]
                require(binding.get("version") == "[29.0.0.5]", "Review the native runtime version and notices")
                matches(src / name / "THIRD-PARTY-NOTICES.txt", package.read("THIRD-PARTY-NOTICES.txt"), archive)
            require(dependencies == expected_dependencies,
                    f"Review dependency licences for {name}: {dependencies}")
            require(not any("photon_rs" in path.lower() for path in package.namelist()), f"Rust reference in {name}")
        if name == "Dnet.Image.Gpu":
            module, = [path for path in package.namelist() if path.endswith("/image-gpu.mjs")]
            matches(src / name / "image-gpu.mjs", package.read(module), archive)
        if name == core.name:
            for file in core_files:
                matches(file, package.read(file.name), archive)
        if name == modern.name:
            for file in modern_files + [core / "LICENSE-image-MIT"]:
                matches(file, package.read(file.name), archive)
        if name == editor:
            matches(runtime, package.read("nwui-assets/notices/Dnet.Image/" + runtime.name), archive)
            for file in core_files:
                matches(file, package.read("notices/Dnet.Image/" + file.name), archive)
                matches(file, package.read("nwui-assets/notices/Dnet.Image/" + web_name(file)), archive)
        print(f"Verified {archive.name}")


manifest = json.loads((root / "third-party.json").read_text())
sdk = json.loads((root / "global.json").read_text())["msbuild-sdks"]["NetWasm.Sdk"]
require(f"SDK release {sdk}," in runtime.read_text(), "Review embedded runtime notices after SDK updates")
pinned = {entry["path"] for group in manifest["components"] for entry in group["files"]}
for file in modern.rglob("*.cs"):
    if "obj" in file.parts or "bin" in file.parts:
        continue
    header = file.read_text(encoding="utf-8-sig")[:200]
    if "Meziantou" in header or "Codecs" in file.parts:
        require(file.relative_to(root).as_posix() in pinned and "Meziantou" in header,
                f"Check attribution and manifest for {file}")
require((reference / "LICENSE.md").read_bytes() == (core / "LICENSE.md").read_bytes(), "Photon licence mismatch")
for folder in (core, reference):
    require("This software is based in part on the work of the Independent JPEG Group." in
            (folder / "THIRD-PARTY-NOTICES.md").read_text(), f"Missing IJG acknowledgement in {folder}")
for name in image_packages:
    verify_package(name)
if args.image_release_list:
    args.image_release_list.write_text("\n".join(image_packages) + "\n")
else:
    verify_package(editor)
if args.lab:
    require("Brotli Authors" in runtime.read_text(), "Missing Brotli notice for WOFF2")
    verify_site(args.lab / "graphics")
    verify_site(args.lab / "precision", include_modern=True)
    for file in reference.iterdir():
        if file.is_file():
            source = root / "samples/DnetImageLab/reference" / file.name if file.suffix == ".wasm" else file
            matches(source, (args.lab / "reference" / file.name).read_bytes(), args.lab)
if args.editor_site:
    verify_site(args.editor_site / "_content" / editor)
if args.doc_site:
    verify_site(args.doc_site)
if args.parallel_site:
    verify_site(args.parallel_site, include_modern=True)
