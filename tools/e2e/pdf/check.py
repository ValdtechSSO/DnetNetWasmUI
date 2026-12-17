"""Independent PDFium checks for the temporary interop corpus."""
import pypdfium2 as pdfium


def inspect(path):
    with pdfium.PdfDocument(path) as doc:
        page = doc[0]
        words = page.get_textpage().get_text_bounded()
        return len(doc), page.get_rotation(), words


count, rotation, text = inspect("report.pdf")
assert count > 1 and rotation == 0 and "81736" in text
for path in ["updated.pdf", "compact.pdf"]:
    pages, rotation, text = inspect(path)
    assert pages == count and rotation == 90 and "81736" in text
assert inspect("masked.pdf") == (1, 0, "")
assert "Recognition" in inspect("ocr.pdf")[2]
assert "Title" in inspect("structured.pdf")[2]
assert "Public" in inspect("edited.pdf")[2] and "81736" not in inspect("edited.pdf")[2]
assert inspect("flat.pdf") == (count, 0, "")
with pdfium.PdfDocument("masked.pdf") as document:
    bitmap = document[0].render(scale=1)
    assert bytes(bitmap.buffer[:3]) == bytes(3)
    assert bytes(bitmap.buffer[200 * bitmap.stride:200 * bitmap.stride + 3]) == bytes([255] * 3)
