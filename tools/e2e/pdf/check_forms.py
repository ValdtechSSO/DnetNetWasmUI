"""Compare live and static forms. Optionally verify a separate desktop save."""
import argparse
import hashlib
import json
import platform
import re
import subprocess
import sys
import tempfile
from io import BytesIO
from pathlib import Path

import pypdfium2 as pdfium
from PIL import Image, ImageChops, ImageStat
from pypdf import PdfReader

from check_strategic import source_id

ROOT = Path(__file__).resolve().parents[3]


def generate(*args):
    subprocess.run(["dotnet", "run", "--project", "tools/e2e/pdf", "-c", "Release", "--", *args],
                   cwd=ROOT, check=True)


def widgets(doc):
    annotations = [item.get_object() for item in doc.pages[0]["/Annots"]]
    assert len(annotations) == 11 and all(item["/Subtype"] == "/Widget" for item in annotations)
    return annotations


def check_fields(path, customer="Alicia Vega", status="DRAFT", batch="Batch 2026"):
    doc = PdfReader(path)
    assert "/NeedAppearances" not in doc.root_object["/AcroForm"]
    values = {name: field.get("/V") for name, field in doc.get_fields().items()}
    assert values == dict(customer=customer, office="MAD", notes="Line one\rLine two",
                          services=["Print", "Archive"], delivery="/Desk", paid="/Accepted", pin="4821",
                          status=status, approve=None, batch=batch), values
    if customer != "Alicia Vega":
        resources = widgets(doc)[0]["/AP"]["/N"]["/Resources"]
        font = resources["/Font"]["/DnWidget"]
        assert font["/Subtype"] == "/Type0" and font["/ToUnicode"].get_data()
        descendant = font["/DescendantFonts"][0].get_object()
        assert descendant["/FontDescriptor"]["/FontFile2"].get_data()
    states = []
    for widget in widgets(doc):
        normal = widget["/AP"]["/N"]
        if not hasattr(normal, "get_data"):
            states.append(widget["/AS"])
            assert "/Off" in normal and len(normal) == 2
            assert all(item.get_object().get_data() for item in normal.values())
            normal = normal[widget["/AS"]]
        assert normal["/Subtype"] == "/Form" and normal.get_data()
    assert states == ["/Off", "/Desk", "/Accepted"]


def render(path, dpi, lcd):
    with pdfium.PdfDocument(path) as doc:
        doc.init_forms()
        return doc[0].render(scale=dpi/72, may_draw_forms=True, optimize_mode="lcd" if lcd else None).to_pil().copy()


def require_ink(image, dpi):
    # A perfect difference on two empty fields is still a failure. Exclude borders and page labels.
    for name, rect in {
        "customer": (13, 39, 142, 54), "office": (155, 39, 262, 54),
        "notes": (13, 66, 142, 106), "services": (155, 66, 262, 106),
        "pin": (204, 122, 262, 137), "status": (13, 150, 142, 167),
        "approve": (155, 150, 262, 167), "batch": (275, 39, 288, 167),
    }.items():
        region = image.crop(tuple(round(x*dpi/72) for x in rect)).getchannel("R")
        histogram = region.histogram()
        ink = sum(histogram[155:] if name == "approve" else histogram[:120])
        assert 6*(dpi/72)**2 <= ink < region.width*region.height/2, (name, dpi, ink)


def compare(interactive, flat, results, *, clipped=False):
    doc = PdfReader(flat)
    assert "/Annots" not in doc.pages[0] and "/AcroForm" not in doc.root_object
    if clipped:
        text = doc.pages[0].extract_text()
        assert all(word in text for word in ("Vega", "Madrid", "Line two", "Archive", "Approve"))
    for dpi in ((72, 96, 120, 144, 216) if clipped else (72, 144)):
        def poppler(path):
            return subprocess.check_output(["pdftoppm", "-singlefile", "-r", str(dpi), path], timeout=30)

        ppm = poppler(flat)
        assert poppler(interactive) == ppm, (interactive, "Poppler", dpi)
        require_ink(Image.open(BytesIO(ppm)), dpi)
        row = dict(sample=interactive.name, dpi=dpi, poppler_exact=True)
        for lcd in (False, True):
            left, right = (render(path, dpi, lcd) for path in (interactive, flat))
            assert left.size == right.size == (round(300*dpi/72), round(180*dpi/72))
            require_ink(right, dpi)
            diff = ImageChops.difference(left.convert("RGB"), right.convert("RGB"))
            mean = sum(ImageStat.Stat(diff).mean)/3
            row["lcd_mae" if lcd else "default_mae"] = mean
            if clipped or lcd:
                assert diff.getbbox() is None, (interactive, dpi, lcd, diff.getbbox())
            else:
                # Retain the original native-text budget as a separate control.
                assert mean < 2, (interactive, dpi, mean)
        results.append(row)
        print(f"{interactive.name} {dpi} dpi PDFium default={row['default_mae']:.4f} LCD={row['lcd_mae']:.4f}")


def main(folder, args):
    results = []
    report = dict(source=source_id(), system=platform.system(), machine=platform.machine(), pdfium=str(pdfium.PDFIUM_INFO),
                  comparisons=results)
    generate("--desktop", folder)
    # The untouched probe and a genuine Reader save must never qualify as Pro for Windows.
    for control in [folder/"pro-windows.pdf"] + ([args.saved.resolve()] if args.saved and not args.pro_win else []):
        rejected = subprocess.run(["dotnet", "run", "--project", "tools/e2e/pdf", "-c", "Release",
                                   "--no-build", "--", "--verify-pro-win", control, folder/"unexpected.pdf"],
                                  cwd=ROOT, capture_output=True, text=True)
        assert rejected.returncode == 1 and "Expected the" in rejected.stderr, rejected.stderr
        assert not (folder/"unexpected.pdf").exists()
    assert all("/AP" not in w for w in widgets(PdfReader(folder/"missing.pdf")))
    for name in ("interactive", "events", "embedded", "pro-windows"):
        check_fields(folder/f"{name}.pdf")
    probe = PdfReader(folder/"pro-windows.pdf")
    assert "READY" in probe.pages[0]["/AA"]["/O"]["/JS"]
    action = widgets(probe)[9]["/A"]["/JS"]
    assert all(key in action for key in ("app.viewerType", "app.platform", "app.viewerVersion", "APPROVED"))
    check_fields(folder/"unicode.pdf", customer="Αθήνα Vega")
    compare(folder/"interactive.pdf", folder/"static.pdf", results)
    compare(folder/"embedded.pdf", folder/"embedded-static.pdf", results)
    for name, customer in (("clipped", "Alicia Vega"), ("clipped-unicode", "Αθήνα Vega")):
        check_fields(folder/f"{name}.pdf", customer=customer)
        compare(folder/f"{name}.pdf", folder/f"{name}-static.pdf", results, clipped=True)
    if args.saved:
        saved = args.saved.resolve()
        batch = "Batch 2026"
        if args.pro_win:
            batch = PdfReader(saved).get_fields()["batch"]["/V"]
            if not re.fullmatch(r"Exchange-Pro\|WIN\|[0-9]+(?:\.[0-9]+)?", batch):
                raise ValueError("Expected the saved Acrobat Pro Windows probe")
            report["reported_viewer"] = batch
        generate("--verify-pro-win" if args.pro_win else "--verify-reader", saved, folder/"approved.pdf")
        subprocess.run(["qpdf", "--check", saved], check=True, stdout=subprocess.DEVNULL)
        check_fields(saved, status="APPROVED", batch=batch)
        report["save_sha256"] = hashlib.sha256(saved.read_bytes()).hexdigest()
        compare(saved, folder/"approved.pdf", results)
        generate("--clip-form", saved, folder)
        check_fields(folder/"clipped-saved.pdf", status="APPROVED", batch=batch)
        compare(folder/"clipped-saved.pdf", folder/"clipped-saved-static.pdf", results, clipped=True)
    for path in folder.glob("*.pdf"):
        subprocess.run(["qpdf", "--check", path], check=True, stdout=subprocess.DEVNULL)
    if args.report:
        with args.report.open("x", encoding="utf-8") as output:
            json.dump(report, output, indent=2)
    print("Form appearance checks passed.")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run checks with assertions enabled")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("saved", type=Path, nargs="?", help="Reader events save or Pro probe save")
    parser.add_argument("--pro-win", action="store_true", help="require the saved Windows Pro probe")
    parser.add_argument("--report", type=Path, help="write the measurements to a new JSON file")
    args = parser.parse_args()
    if args.pro_win and not args.saved:
        parser.error("--pro-win requires the saved probe")
    with tempfile.TemporaryDirectory() as output:
        main(Path(output), args)
