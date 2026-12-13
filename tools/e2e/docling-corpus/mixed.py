"""Generate local, non-sensitive differential fixtures with the reference environment."""
import argparse
from pathlib import Path

from docx import Document
from openpyxl import Workbook
from pptx import Presentation

parser = argparse.ArgumentParser()
parser.add_argument("output", type=Path)
parser.add_argument("--count", type=int, default=64)
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=False)


def pdf(title, lines):
    instructions = "BT /F 14 Tf 40 720 Td 18 TL " + " ".join(
        f"({line}) Tj T*" for line in [title, *lines]
    ) + " ET"
    objects = [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F 4 0 R >> >> /Contents 5 0 R >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        f"<< /Length {len(instructions)} >>\nstream\n{instructions}\nendstream",
    ]
    text = "%PDF-1.4\n"
    xref = "xref\n0 6\n0000000000 65535 f \n"
    for index, obj in enumerate(objects, 1):
        xref += f"{len(text):010d} 00000 n \n"
        text += f"{index} 0 obj\n{obj}\nendobj\n"
    return (text + xref + f"trailer\n<< /Root 1 0 R /Size 6 >>\nstartxref\n{len(text)}\n%%EOF\n").encode("ascii")


for i in range(args.count):
    name = args.output / f"case-{i:04}"
    title = f"Report {i}"
    language = ["España", "Ελλάδα", "日本", "Brasil"][i % 4]
    lines = [f"Section {j+1} total {i*j+1}" for j in range(1+i % 12)]
    name.with_suffix(".pdf").write_bytes(pdf(title, lines))
    doc = Document()
    doc.add_heading(title, 1)
    doc.add_paragraph(language)
    if i % 2:
        table = doc.add_table(rows=0, cols=2)
        for j, line in enumerate(lines):
            a, b = table.add_row().cells
            a.text, b.text = str(j), line
    else:
        for line in lines:
            doc.add_paragraph(line)
    doc.save(name.with_suffix(".docx"))
    book = Workbook()
    sheet = book.active
    sheet.title = title
    sheet.append(["Region", "Index", "Value"])
    for j, line in enumerate(lines):
        sheet.append([language, j, line])
    book.save(name.with_suffix(".xlsx"))
    deck = Presentation()
    for line in lines[:1+i % 3]:
        slide = deck.slides.add_slide(deck.slide_layouts[0])
        slide.shapes.title.text = title
        slide.placeholders[1].text = language + " " + line
    deck.save(name.with_suffix(".pptx"))
