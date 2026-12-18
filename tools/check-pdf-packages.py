"""Validate the complete .NET 10 PDF feed before consumption or release."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET
from zipfile import ZipFile

dependencies = {
    "Dnet.Image": [],
    "Dnet.Image.ColorManagement": ["Dnet.Image"],
    "Dnet.Docling": [],
    "Dnet.Docling.Rendering": ["Dnet.Docling", "Dnet.Image"],
    "Dnet.Pdf": ["Dnet.Docling"],
    "Dnet.Pdf.Jint": ["Dnet.Pdf", "Jint"],
    "Dnet.Pdf.Rendering": ["Dnet.Docling.Rendering", "Dnet.Image.ColorManagement", "Dnet.Pdf"],
}
extra = {
    "Dnet.Image": ["LICENSE-image-MIT", "README-IJG.txt", "THIRD-PARTY-NOTICES.md"],
    "Dnet.Docling": ["Adobe-CMaps-LICENSE.txt", "PDFjs-LICENSE.txt", "Python-LICENSE.txt"],
    "Dnet.Docling.Rendering": ["PDFium-LICENSE.txt", "Liberation-LICENSE.txt", "Apache-2.0.txt"],
    "Dnet.Pdf": ["browser/xfa-worker.mjs"],
    "Dnet.Pdf.Rendering": ["browser/local-ocr.mjs", "browser/ocr-worker.js"],
}


def check(folder, version):
    versions = {item.attrib["Include"]: item.attrib["Version"] for item in
                ET.parse("Directory.Packages.props").iter("PackageVersion")}
    for name, required in dependencies.items():
        library = f"lib/net10.0/{name}"
        license_file = "LICENSE.md" if name.startswith("Dnet.Image") else "LICENSE.txt"
        with ZipFile(folder / f"{name}.{version}.nupkg") as package:
            meta = ET.fromstring(package.read(name + ".nuspec")).find("{*}metadata")
            if meta.findtext("{*}id") != name or meta.findtext("{*}version") != version:
                raise ValueError(f"{name}: wrong package identity")
            groups = meta.findall("{*}dependencies/{*}group")
            actual = sorted((d.get("id"), d.get("version")) for d in meta.iterfind(".//{*}dependency"))
            if (len(groups) != 1 or groups[0].get("targetFramework") != "net10.0"
                    or actual != sorted((dep, versions[dep] if dep == "Jint" else version) for dep in required)):
                raise ValueError(f"{name}: unexpected dependency graph {actual}")
            for item in ["README.md", license_file, library + ".dll", library + ".xml", *extra.get(name, [])]:
                if not package.read(item):
                    raise ValueError(f"{name}: empty {item}")
            for item in extra.get(name, []):
                if item.startswith("browser/") and package.read(item) != (Path("src") / name / Path(item).name).read_bytes():
                    raise ValueError(f"{name}: mismatched browser module {item}")
        with ZipFile(folder / f"{name}.{version}.snupkg") as symbols:
            if not symbols.read(library + ".pdb").startswith(b"BSJB"):
                raise ValueError(f"{name}: missing portable symbols")
        print(f"{name} {version} verified")


if __name__ == "__main__":
    check(Path(sys.argv[1]), sys.argv[2])
