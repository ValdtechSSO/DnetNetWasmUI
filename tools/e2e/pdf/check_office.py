"""Independent readers for the artifacts from PdfInterop --office."""
import sys
from pathlib import Path
import docx
import openpyxl
import pptx
import pypdfium2 as pdfium

directory = Path(sys.argv[1])
word = docx.Document(directory / "report.docx")
assert word.paragraphs[0].text == "Quarter"
assert word.tables[0].cell(1, 1).text == "42"
assert word.paragraphs[-1].text == "=SUM(A1:A5)"
assert len(word.inline_shapes) == 1
assert len(word.sections) == 2
assert word.sections[1].page_width > word.sections[1].page_height
assert word.paragraphs[0].runs[0].font.name
assert word.tables[0].columns[0].width > word.tables[0].columns[1].width
word.tables[0].cell(1, 1).text = "43"
word.save(directory / "changed.docx")
assert docx.Document(directory / "changed.docx").tables[0].cell(1, 1).text == "43"

book = openpyxl.load_workbook(directory / "report.xlsx")
assert book.sheetnames == ["Page 1", "Page 2"]
assert book["Page 1"]["B3"].value == "42"
assert book["Page 1"].row_dimensions[1].height > 15
assert book["Page 1"].column_dimensions["A"].width > book["Page 1"].column_dimensions["B"].width
assert book["Page 2"].page_setup.orientation == "landscape"
cell = book["Page 2"]["A1"]
assert cell.value == "=SUM(A1:A5)" and cell.data_type == "s"
book["Page 1"]["B3"] = 43
book.save(directory / "changed.xlsx")
assert openpyxl.load_workbook(directory / "changed.xlsx")["Page 1"]["B3"].value == 43

slides = pptx.Presentation(directory / "report.pptx")
assert len(slides.slides) == 2 and slides.slides[1].shapes[0].text == "=SUM(A1:A5)"
assert any(s.has_text_frame and s.text == "Quarter" for s in slides.slides[0].shapes)
assert any(s.shape_type == pptx.enum.shapes.MSO_SHAPE_TYPE.PICTURE for s in slides.slides[0].shapes)
table = next(s.table for s in slides.slides[0].shapes if s.has_table)
assert table.cell(1, 1).text == "42"
assert table.columns[0].width > table.columns[1].width
title = next(s for s in slides.slides[0].shapes if s.has_text_frame and s.text == "Quarter")
assert title.text_frame.paragraphs[0].runs[0].font.name
table.cell(1, 1).text = "43"
slides.save(directory / "changed.pptx")
assert next(s.table for s in pptx.Presentation(directory / "changed.pptx").slides[0].shapes if s.has_table).cell(1, 1).text == "43"

with pdfium.PdfDocument(directory / "html.pdf") as pdf:
    assert len(pdf) == 2
    text = pdf[0].get_textpage().get_text_bounded()
    assert all(value in text for value in ("Quarter", "Left", "Right", "Apples", "42")), text
    assert "End" in pdf[1].get_textpage().get_text_bounded()
print("Office editing and HTML text/pagination checks passed")
