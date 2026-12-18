"""Generate and independently verify the shared document and template corpus."""
import argparse
import hashlib
import json
import os
import platform
import subprocess
import tempfile
from io import BytesIO
from pathlib import Path

import pypdf
import pypdfium2 as pdfium
from PIL import Image, ImageChops, ImageStat

ROOT = Path(__file__).resolve().parents[3]
DOTNET = ["dotnet", "run", "--project", "tools/e2e/pdf", "-c", "Release", "--no-build", "--"]
SAMPLES = {
    "original": (2, ["Offer 123", "Schedule"]),
    "shared": (2, ["Offer 456", "Schedule"]),
    "invoice": (1, ["A100", "30.00", "6.30", "36.30"]),
    "contract": (1, ["Ana Vega", "14 days"]),
    "report": (4, ["Product1", "Product120"]),
    "form": (1, ["Enrolment", "Consent"]),
    "accessible": (1, ["Annual report"]),
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def source_id():
    # Keep Windows and Unix line endings equivalent. Include the writer, readers,
    # rendering, fixtures and validation scripts, even before a commit.
    paths = [ROOT / name for name in ("global.json", "Directory.Build.props", "Directory.Packages.props")]
    for directory in ("src/Dnet.Pdf", "src/Dnet.Pdf.Rendering", "src/Dnet.Docling",
                      "src/Dnet.Docling.Rendering", "tools/e2e/pdf"):
        paths.extend(p for p in (ROOT / directory).rglob("*")
                     if p.suffix in {".cs", ".csproj", ".py", ".ttf", ".props", ".targets"}
                     and not {"obj", "bin"}.intersection(p.relative_to(ROOT).parts))
    identity = hashlib.sha256()
    for path in sorted(paths, key=lambda p: p.relative_to(ROOT).as_posix()):
        data = path.read_bytes()
        if path.suffix != ".ttf":
            data = data.replace(b"\r\n", b"\n")
        identity.update(path.relative_to(ROOT).as_posix().encode() + b"\0" + hashlib.sha256(data).digest())
    return identity.hexdigest()


def run(*args):
    return subprocess.check_output(args, cwd=ROOT, timeout=150)


def mae_limit(name, scale):
    # At 72 dpi the dense grid has subpixel rules. Keep this baseline separate
    # from the 144 dpi control and the other, mostly textual samples.
    if name == "report":
        return 8.5 if scale == 1 else 6
    return 2


def inspect(path):
    name = path.stem
    count, markers = SAMPLES[name]
    run("qpdf", "--check", path)
    reader = pypdf.PdfReader(path, strict=True)
    assert len(reader.pages) == count, name
    if name == "shared":
        refs = reader.pages[0]["/Annots"]
        notes = [ref.get_object() for ref in refs]
        assert [(n["/T"], n["/Contents"]) for n in notes] == [
            ("Ana", "Update offer"), ("Ben", "Updated"), ("Ana", "Confirmed"), ("Ben", "Resolved")]
        assert all(n.raw_get("/IRT") == refs[0] and n["/RT"] == "/R" for n in notes[1:])
    if name == "form":
        assert {k: v["/V"] for k, v in reader.get_fields().items()} == {
            "name": "Ana Vega", "consent": "/Yes", "city": "Madrid"}
        assert all("/N" in ref.get_object()["/AP"] for ref in reader.pages[0]["/Annots"])
    pages, texts = [], []
    with pdfium.PdfDocument(path) as doc:
        assert len(doc) == count
        doc.init_forms()
        for index in range(count):
            page = doc[index]
            text = page.get_textpage().get_text_bounded()
            if name == "report":
                assert "Quantity" in text, index
            texts.append(text)
            rasters = {}
            for scale in (1, 2):
                left = page.render(scale=scale, may_draw_forms=True).to_pil().convert("RGB")
                number = str(index + 1)
                ppm = run("pdftoppm", "-r", str(72*scale), "-f", number, "-l", number, "-singlefile", path)
                right = Image.open(BytesIO(ppm)).convert("RGB")
                assert left.size == right.size == tuple(int(side*scale) for side in page.get_size()), (name, index)
                ink = [sum(image.convert("L").histogram()[:220]) for image in (left, right)]
                assert min(ink) > 40 and max(ink) < min(ink)*3, (name, index, ink)
                mae = sum(ImageStat.Stat(ImageChops.difference(left, right)).mean)/3
                assert mae < mae_limit(name, scale), (name, index, scale, mae)
                rasters[str(72*scale)] = dict(size=left.size, ink=ink, mae=mae)
            pages.append(rasters)
    for content in (" ".join(texts), run("pdftotext", "-enc", "UTF-8", path, "-").decode()):
        normalized = "".join(content.split())
        assert all("".join(word.split()) in normalized for word in markers), (name, normalized[:160])
        if name == "shared":
            assert "Offer123" not in normalized
    return dict(sha256=digest(path), pages=pages)


def check(output):
    output.mkdir(parents=True, exist_ok=True)
    manifest = output / "manifest.json"
    manifest.unlink(missing_ok=True)
    identity = source_id()
    with tempfile.TemporaryDirectory() as work:
        folder = Path(work)
        run(*DOTNET, "--strategic", folder)
        assert {p.stem for p in folder.glob("*.pdf")} == SAMPLES.keys()
        documents = {name: inspect(folder / f"{name}.pdf") for name in SAMPLES}
        validation = None
        if os.environ.get("DNET_VERAPDF"):
            validation = json.loads(run(*DOTNET, "--validate", "ua2", folder / "accessible.pdf"))
            assert validation["Passed"] is True and validation["Sha256"].lower() == documents["accessible"]["sha256"]
        for name in SAMPLES:
            file = f"{name}.pdf"
            (output / file).write_bytes((folder / file).read_bytes())
    version = subprocess.check_output(["pdftoppm", "-v"], stderr=subprocess.STDOUT, text=True).splitlines()[0]
    report = dict(source=identity, system=platform.system(), machine=platform.machine(),
                  qpdf=run("qpdf", "--version").decode().splitlines()[0], poppler=version,
                  pdfium=str(pdfium.PDFIUM_INFO), pypdf=pypdf.__version__, documents=documents, ua2=validation)
    assert source_id() == identity, "Sources changed while validating"
    manifest.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"Strategic PDF interoperability passed for {len(documents)} files and "
          f"{sum(len(d['pages']) for d in documents.values())} pages on {platform.system()}")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run checks with assertions enabled")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    subprocess.run(["dotnet", "build", "tools/e2e/pdf", "-c", "Release"], cwd=ROOT, check=True)
    check(args.output.resolve())
