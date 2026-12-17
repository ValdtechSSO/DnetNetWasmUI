"""Independent PDFium checks for the temporary interop corpus."""
from pathlib import Path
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

if Path("press.pdf").exists():
    assert inspect("press.pdf") == (count, 0, "")
    with pdfium.PdfDocument("press.pdf") as document:
        page = document[0]
        assert page.get_trimbox() == (9, 9, 586, 833)
        assert page.get_bleedbox() == (0, 0, 595, 842)
        bitmap = page.render(scale=1)
        assert max(bitmap.buffer[:3]) > 200
        assert min(bitmap.buffer[:bitmap.stride * 120]) < 100
for path in ["linear.pdf", "single.pdf", "shared.pdf"]:
    assert "81736" in inspect(path)[2]

assert "Revision" in inspect("generation-update.pdf")[2]
assert "Invoice 417" in inspect("bidi.pdf")[2]
assert inspect("chapter.pdf")[0] == 1 and "Chapter" in inspect("chapter.pdf")[2]
assert "Appendix" not in inspect("chapter.pdf")[2]
assert inspect("converted.pdf")[0] == 1
if Path("renewed.pdf").exists():
    assert inspect("renewed.pdf") == inspect("report.pdf")

with pdfium.PdfDocument("columns.pdf") as document:
    page = document[0]
    bitmap = page.render(scale=2)
    def ink(x, y):
        offset = y*bitmap.stride + x*bitmap.n_channels
        return min(bitmap.buffer[offset:offset+3]) < 160
    assert any(ink(x, y) for y in range(20, 170) for x in range(20, 280))
    assert any(ink(x, y) for y in range(20, 170) for x in range(300, 570))
    assert not any(ink(x, y) for y in range(20, 170) for x in range(282, 298))

with pdfium.PdfDocument("multiline.pdf") as document:
    document.init_forms()
    bitmap = document[0].render(scale=1, may_draw_forms=True)
    rows = [y for y in range(bitmap.height)
            if min(bitmap.buffer[y*bitmap.stride:(y+1)*bitmap.stride]) < 160]
    groups = [y for y in rows if y-1 not in rows]
    assert len(groups) >= 5, groups

if Path("native-press.pdf").exists():
    assert "Press 42" in inspect("native-press.pdf")[2]
    with pdfium.PdfDocument("native-press.pdf") as document:
        page = document[0]
        assert page.get_trimbox() == (9, 9, 291, 191)
        bitmap = page.render(scale=1)
        def sample(x, y):
            offset = (199-y)*bitmap.stride + x*bitmap.n_channels
            return list(bitmap.buffer[offset:offset+3])
        assert min(sample(190, 100)) > 240
        assert max(sample(230, 40)) < 100
        assert sample(35, 40)[2] < sample(35, 40)[0]
        assert sample(155, 45) != sample(190, 100)

with pdfium.PdfDocument("unicode-form.pdf") as document:
    document.init_forms()
    page = document[0]
    assert "Τίτλος" in page.get_textpage().get_text_bounded()
    bitmap = page.render(scale=1, may_draw_forms=True)
    rows = [y for y in range(bitmap.height)
            if min(bitmap.buffer[y*bitmap.stride:(y+1)*bitmap.stride]) < 160]
    assert len([y for y in rows if y-1 not in rows]) >= 3
