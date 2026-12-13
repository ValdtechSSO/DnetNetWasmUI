"""Generate controlled fixtures, export locally with LibreOffice, and run the visual checks."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

from copy import deepcopy

from docx import Document
from docx.opc.packuri import PackURI
from docx.opc.part import Part
from docx.oxml import parse_xml
from docx.shared import Pt
from pptx import Presentation
from pptx.util import Inches

from visual import check_baseline

def note_fixture(path):
    # All eight lines fit on one page without the note. With the note, the
    # last line and its reference must move together, in both renderers.
    doc = Document()
    section = doc.sections[0]
    section.page_width, section.page_height = Pt(380), Pt(230)
    section.top_margin = section.bottom_margin = section.left_margin = section.right_margin = Pt(40)
    for index in range(8):
        line = doc.add_paragraph("Reference" if index == 7 else f"Paragraph {index+1}")
        line.paragraph_format.line_spacing = Pt(18)
        line.paragraph_format.space_after = Pt(0)
    ns = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
    line.add_run()._r.append(parse_xml(f'<w:footnoteReference xmlns:w="{ns}" w:id="1"/>'))
    xml = f"""<w:footnotes xmlns:w="{ns}">
      <w:footnote w:type="separator" w:id="-1"><w:p><w:r><w:separator/></w:r></w:p></w:footnote>
      <w:footnote w:type="continuationSeparator" w:id="0"><w:p><w:r><w:continuationSeparator/></w:r></w:p></w:footnote>
      <w:footnote w:id="1"><w:p><w:r><w:footnoteRef/><w:tab/><w:t>Source</w:t><w:br/>
      <w:t>Author</w:t><w:br/><w:t>Publication</w:t><w:br/><w:t>Year</w:t></w:r></w:p></w:footnote>
    </w:footnotes>"""
    part = Part(PackURI("/word/footnotes.xml"),
                "application/vnd.openxmlformats-officedocument.wordprocessingml.footnotes+xml",
                xml.encode(),doc.part.package)
    doc.part.relate_to(part, "http://schemas.openxmlformats.org/officeDocument/2006/relationships/footnotes")
    doc.save(path)


here = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("work", type=Path, help="new directory for fixtures, exports and measurements")
parser.add_argument("--no-build", action="store_true")
args = parser.parse_args()
work = args.work.resolve()
work.mkdir(parents=True, exist_ok=False)
inputs = work / "inputs"
inputs.mkdir()
with tempfile.TemporaryDirectory() as tmp:
    mixed = Path(tmp, "mixed")
    subprocess.run([sys.executable, here.parent / "docling-corpus/mixed.py", mixed, "--count", "2"], check=True)
    for ext in ("docx", "xlsx", "pptx"):
        shutil.copyfile(mixed / f"case-0001.{ext}", inputs / f"Docling-check-{ext}.{ext}")
    note_fixture(inputs / "notes.docx")
    deck = Presentation()
    page = deck.slides.add_slide(deck.slide_layouts[6])
    png = here.parents[2] / "samples/Dnet.NetWasm.Examples/wwwroot/img/sample.png"
    page.shapes.add_picture(str(png), Inches(1), Inches(2), Inches(4), Inches(2.5))
    deck.save(inputs / "placement.pptx")
    # Only open our own generated inputs. Never open external corpus documents here.
    reference = work / "reference"
    reference.mkdir()
    subprocess.run(["soffice", "-env:UserInstallation="+Path(tmp, "profile").as_uri(), "--headless",
                    "--convert-to", "pdf", "--outdir", reference, *sorted(inputs.iterdir())],
                   check=True, timeout=120)
output = work / "results"
subprocess.run([sys.executable, here / "visual.py", inputs, reference, output] +
               (["--no-build"] if args.no_build else []), check=True)
metrics = json.loads((output / "metrics.json").read_text())
# Negative controls exercise the comparator, even when the Office runner has
# no earlier report on disk. Keep the unmodified measurement as the baseline.
check_baseline(metrics, metrics)
for field, message in (("sourceDigest", "Changed input bytes"), ("pageTextF1", "Visual regression")):
    changed = deepcopy(metrics)
    note = changed["notes.docx"]
    if field == "sourceDigest":
        note[field] = "0"*64
    else:
        note["pages"][1][field] = 0
    try:
        check_baseline(metrics, changed)
    except SystemExit as error:
        if not str(error).startswith(message):
            raise
    else:
        raise SystemExit(f"Comparison missed a change in {field}")

for name, record in metrics.items():
    if name == "notes.docx":
        if len(record["pages"]) != 2 or any((p["pageTextF1"] or 0) < .99 for p in record["pages"]):
            raise SystemExit("Incorrect footnote or reference page")
        if "word-note-overflow" in record["warnings"] or "text-clipped" in record["warnings"]:
            raise SystemExit("Footnote content overflowed")
    if name == "placement.pptx":
        if (record["pages"][0]["imageIoU"] or 0) < .98:
            raise SystemExit("Incorrect picture placement")
    elif (record["textF1"] or 0) < .90 or record["order"] < .90:
        raise SystemExit(f"Text or reading-order regression in {name}")
    if name in ("Docling-check-docx.docx","Docling-check-xlsx.xlsx") and record["tableCellF1"] != 1:
        raise SystemExit(f"Unexpected table contents in {name}")
    if any(page["meanRGBError"] > 5 or page["inkError"] > 165 for page in record["pages"]):
        raise SystemExit(f"Preview error outside the smoke-test limits in {name}")
