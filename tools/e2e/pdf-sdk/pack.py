"""Create the distributable from a clean publish and unpack only its contents for tests."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
import sys

publish, site, archive = map(Path, sys.argv[1:])
files = {p.relative_to(publish).as_posix(): p for p in publish.rglob("*")
         if p.is_file() and p.suffix in {".mjs", ".mts", ".wasm", ".json", ".txt"}}
files["README.md"] = Path("src/Dnet.Pdf.Web/README.md")
files["LICENSE.txt"] = Path("LICENSE.txt")
required = {"index.mjs", "panel.mjs", "client.mjs", "workspace.mjs", "browser/DnetPdfWeb.wasm",
            "browser/DnetPdfWeb.mjs", "Adobe-CMaps-LICENSE.txt", "PDFjs-LICENSE.txt", "Python-LICENSE.txt"}
if missing := required - files.keys():
    raise RuntimeError(f"Missing SDK assets {missing}")
with ZipFile(archive, "w") as package:
    for name, path in sorted(files.items()):
        package.writestr(ZipInfo(name), path.read_bytes(), compress_type=ZIP_DEFLATED)
digest = sha256(archive.read_bytes()).hexdigest()
archive.with_suffix(".zip.sha256").write_text(f"{digest}  {archive.name}\n", encoding="ascii")
with ZipFile(archive) as package:
    package.extractall(site / "sdk")
print(f"{archive} {archive.stat().st_size} bytes, SHA-256 {digest}")
