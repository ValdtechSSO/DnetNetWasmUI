"""Independent structural assertions for Dnet.Pdf's two CMYK fixtures."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET
from pyhanko.pdf_utils.reader import PdfFileReader

profile = Path(sys.argv[1]).read_bytes()
for name in ["press.pdf", "native-press.pdf"]:
    with open(name, "rb") as source:
        reader = PdfFileReader(source, strict=True)
        assert reader.input_version == (1, 6)
        root = reader.root
        assert "/AcroForm" not in root and "/OpenAction" not in root
        intent, = root["/OutputIntents"]
        assert intent["/S"] == "/GTS_PDFX"
        output = intent["/DestOutputProfile"]
        assert output["/N"] == 4 and output.data == profile
        metadata = ET.fromstring(root["/Metadata"].data)
        assert any(elem.get("{http://www.npes.org/pdfx/ns/id/}GTS_PDFXVersion") == "PDF/X-4"
                   for elem in metadata.iter())
        if name == "press.pdf":
            continue
        page, back = [ref.get_object() for ref in root["/Pages"]["/Kids"]]
        assert list(page["/TrimBox"]) == [9, 9, 291, 191]
        assert list(back["/TrimBox"]) == [9, 9, 191, 291]
        assert page["/Group"]["/CS"] == "/DeviceCMYK"
        res = page["/Resources"]
        assert len(res["/Font"]) == 2
        for font in res["/Font"].values():
            child = font.get_object()["/DescendantFonts"][0]
            assert child["/FontDescriptor"]["/FontFile2"].data[:4] == b"\0\1\0\0"
        state, = [v.get_object() for v in res["/ExtGState"].values()]
        assert bool(state["/op"]) and bool(state["/OP"]) and state["/OPM"] == 1
        assert float(state["/ca"]) == .65
        for sheet in [page, back]:
            space, = [v.get_object() for v in sheet["/Resources"]["/ColorSpace"].values()]
            assert list(space)[:3] == ["/Separation", "/Orange", "/DeviceCMYK"]
            assert list(map(float, space[3]["/C1"])) == [0, .8, .2, 0]
        commands = b"".join(s.get_object().data for s in page["/Contents"])
        assert b"0.75 scn" in commands and b" gs" in commands and b" Tj" in commands

print("pyHanko verified ICC bytes, XMP, typefaces, trim, separation, overprint and transparency.")
