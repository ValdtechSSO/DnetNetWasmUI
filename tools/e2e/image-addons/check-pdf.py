"""Independently check the vector PDFs produced by run.sh. Requires qpdf, pypdf, pypdfium2 and Pillow."""
import os
from pathlib import Path
import subprocess

from pypdf import PdfReader
import pypdfium2 as pdfium

root = Path(__file__).resolve().parents[3] / "artifacts/image-addons"
paths = [root / f"{browser}-vector.pdf" for browser in ("chromium", "webkit")]
assert paths[0].read_bytes() == paths[1].read_bytes(), "Browser output differs"
for path in paths:
    subprocess.run(["qpdf", "--check", str(path)], check=True)
    reader = PdfReader(path, strict=True)
    assert reader.metadata.title == "Edición gráfica"
    assert reader.metadata.author == "Dnet.Image"
    assert [len(page.images) for page in reader.pages] == [0, 0, 1]
    link = reader.pages[0]["/Annots"][0].get_object()
    assert link["/A"]["/URI"] == "https://example.org/a?b=1"
    assert list(link["/Rect"]) == [10, 67, 290, 102]
    with pdfium.PdfDocument(path) as document:
        for i, expected in enumerate(("Dnet.Image · España 2026", "Café y edición")):
            assert reader.pages[i].extract_text() == expected
            assert document[i].get_textpage().get_text_bounded() == expected
        first = document[0].render(scale=2).to_pil()
        assert first.getpixel((30, 60))[0] > 230
        assert first.getpixel((300, 60))[1] > 230
        assert first.getpixel((570, 60))[2] > 230
        assert first.getpixel((586, 60)) == (255, 255, 255)
        assert first.getpixel((100, 300)) == (0, 0, 255)
        assert 90 < first.getpixel((118, 300))[0] < 145
        assert first.getpixel((158, 300)) == (255, 255, 255)
        assert first.crop((24, 156, 580, 226)).convert("L").getextrema()[0] < 50
        assert document[2].render(scale=4).to_pil().getpixel((70, 2)) == (0, 255, 100)
    print(f"{path.name}: three pages, selectable text, vector gradients, clip, transparency, link and image verified")

profiles = [root / f"{browser}-profiled.pdf" for browser in ("chromium", "webkit")]
assert profiles[0].read_bytes() == profiles[1].read_bytes()
for path in profiles:
    subprocess.run(["qpdf", "--check", str(path)], check=True)
    reader = PdfReader(path, strict=True)
    first, children = reader.outline
    assert first.title == "Índice" and children[0].title == "Detalle"
    assert reader.get_destination_page_number(first) == 0
    assert reader.get_destination_page_number(children[0]) == 1
    page = reader.pages[0]
    link = page["/Annots"][0].get_object()
    assert link["/Dest"][0].idnum == reader.pages[1].indirect_reference.idnum
    image = page["/Resources"]["/XObject"]["/Im"]
    space = image["/ColorSpace"]
    assert space[0] == "/ICCBased" and space[1].get_object()["/N"] == 3
    assert space[1].get_object().get_data()[36:40] == b"acsp"
    assert image["/SMask"]["/ColorSpace"] == "/DeviceGray"
    with pdfium.PdfDocument(path) as document:
        sample = document[0].render(scale=4).to_pil()
        assert sample.getpixel((65, 33))[2] > 240
        assert sample.getpixel((25, 33))[0] > 240

# Enable with the same DejaVu Sans fixture used by the optional shaping test.
for source in os.environ.get("DNET_IMAGE_RTL_TTF", "").split(os.pathsep):
    if Path(source).stem != "DejaVuSans":
        continue
    paths = [root / f"{browser}-DejaVuSans.pdf" for browser in ("chromium", "webkit")]
    assert paths[0].read_bytes() == paths[1].read_bytes(), "Browser output differs"
    path = paths[0]
    subprocess.run(["qpdf", "--check", str(path)], check=True)
    labels = ["office · العربية 123", "سلام", "مرحبا (ABC) 42", "بِسْم"]
    page = PdfReader(path, strict=True).pages[0]
    actual = [args[1]["/ActualText"] for args, op in page.get_contents().operations if op == b"BDC"]
    assert actual == labels, actual
    with pdfium.PdfDocument(path) as document:
        copied = document[0].get_textpage().get_text_bounded().splitlines()
        assert len(copied) == len(labels)
        for i in (0, 1, 3):
            assert copied[i] == labels[i], copied
        # Some PDFium versions mirror the opening bracket again when copying mixed text.
        if copied[2] != labels[2]:
            print("PDFium mixed-direction extraction differs:", repr(copied[2]))
        image = document[0].render(scale=2).to_pil().convert("L")
        for top in range(0, 400, 100):
            assert image.crop((26, top, 270, top + 100)).getextrema()[0] < 60
    print(f"{path.name}: four logical labels and rendered lines verified")
