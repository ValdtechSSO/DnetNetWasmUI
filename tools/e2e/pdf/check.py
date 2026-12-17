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

assert inspect("preserved.pdf")[0] == count - 1
assert inspect("subset.pdf")[0] == 1
assert inspect("archive.pdf") == (count, 0, "")
assert inspect("reviewed.pdf") == (count, 0, "")
assert inspect("timestamp.pdf") == inspect("report.pdf")
with pdfium.PdfDocument("pages-ocr.pdf") as document:
    assert len(document) == count
    for page in document:
        assert "Recognized" in page.get_textpage().get_text_bounded()
for path in ["tagged.pdf", "accessible.pdf"]:
    assert "Café € – Αθήνα" in inspect(path)[2]
for path in ["web-rewrite.pdf", "repaired.pdf"]:
    assert inspect(path) == inspect("report.pdf")

# Locate the digits independently of the managed renderer and sample their centers.
with pdfium.PdfDocument("report.pdf") as source, pdfium.PdfDocument("reviewed.pdf") as reviewed:
    original = source[0]
    page_text = original.get_textpage()
    start = page_text.get_text_range().index("81736")
    bitmap = reviewed[0].render(scale=1)
    for position in range(start, start + 5):
        left, bottom, right, top = page_text.get_charbox(position)
        x = int((left + right) / 2)
        y = int(original.get_height() - (bottom + top) / 2)
        offset = y * bitmap.stride + x * bitmap.n_channels
        assert bytes(bitmap.buffer[offset:offset + 3]) == bytes(3)
