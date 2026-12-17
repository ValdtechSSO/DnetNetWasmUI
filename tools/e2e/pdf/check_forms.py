"""Verify widget synthesis with independent parsers and renderers. Optional argument: saved Reader events PDF."""
import subprocess
import sys
import tempfile
from pathlib import Path

import pypdfium2 as pdfium
from PIL import ImageChops, ImageStat
from pypdf import PdfReader

ROOT = Path(__file__).resolve().parents[3]


def generate(*args):
    subprocess.run(["dotnet", "run", "--project", "tools/e2e/pdf", "-c", "Release", "--", *args],
                   cwd=ROOT, check=True)


def widgets(doc):
    annotations = [item.get_object() for item in doc.pages[0]["/Annots"]]
    assert len(annotations) == 11 and all(item["/Subtype"] == "/Widget" for item in annotations)
    return annotations


def check_fields(path, customer="Alicia Vega", status="DRAFT"):
    doc = PdfReader(path)
    assert "/NeedAppearances" not in doc.root_object["/AcroForm"]
    values = {name: field.get("/V") for name, field in doc.get_fields().items()}
    assert values == dict(customer=customer, office="MAD", notes="Line one\rLine two",
                          services=["Print", "Archive"], delivery="/Desk", paid="/Accepted", pin="4821",
                          status=status, approve=None, batch="Batch 2026"), values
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


def compare(interactive, flat):
    doc = PdfReader(flat)
    assert "/Annots" not in doc.pages[0] and "/AcroForm" not in doc.root_object
    for dpi in (72, 144):
        def poppler(path):
            return subprocess.check_output(["pdftoppm", "-singlefile", "-r", str(dpi), path])

        assert poppler(interactive) == poppler(flat), (interactive, "Poppler", dpi)
        for lcd in (False, True):
            left, right = (render(path, dpi, lcd) for path in (interactive, flat))
            assert left.size == right.size == (300*dpi//72, 180*dpi//72)
            diff = ImageChops.difference(left.convert("RGB"), right.convert("RGB"))
            mean = sum(ImageStat.Stat(diff).mean)/3
            print(f"{interactive.name} {dpi} dpi PDFium lcd={lcd} MAE={mean:.4f}/255")
            if lcd:
                assert diff.getbbox() is None, (interactive, dpi, diff.getbbox())
            else:
                # The default PDFium form layer and page text use different antialiasing.
                assert mean < 2, (interactive, dpi, mean)


def main(folder):
    generate("--desktop", folder)
    assert all("/AP" not in w for w in widgets(PdfReader(folder/"missing.pdf")))
    check_fields(folder/"interactive.pdf")
    check_fields(folder/"unicode.pdf", customer="Αθήνα Vega")
    check_fields(folder/"events.pdf")
    compare(folder/"interactive.pdf", folder/"static.pdf")
    if len(sys.argv) > 1:
        saved = Path(sys.argv[1]).resolve()
        generate("--verify-reader", saved, folder/"approved.pdf")
        subprocess.run(["qpdf", "--check", saved], check=True, stdout=subprocess.DEVNULL)
        check_fields(saved, status="APPROVED")
        compare(saved, folder/"approved.pdf")
    for path in folder.glob("*.pdf"):
        subprocess.run(["qpdf", "--check", path], check=True, stdout=subprocess.DEVNULL)
    print("Form appearance checks passed.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as output:
        main(Path(output))
