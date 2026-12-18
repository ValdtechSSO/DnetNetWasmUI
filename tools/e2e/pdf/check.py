"""Independent PDFium checks for the temporary interop corpus."""
import os
from pathlib import Path
import pypdfium2 as pdfium


def inspect(path):
    with pdfium.PdfDocument(path) as doc:
        page = doc[0]
        words = page.get_textpage().get_text_bounded()
        return len(doc), page.get_rotation(), words


with pdfium.PdfDocument("report.pdf") as report, pdfium.PdfDocument("salvaged.pdf") as recovered:
    assert len(report) == len(recovered) == 3
    for i in range(len(report)):
        assert bytes(report[i].render().buffer) == bytes(recovered[i].render().buffer)

with pdfium.PdfDocument("merged-forms.pdf") as source, pdfium.PdfDocument("merged-web.pdf") as web:
    assert len(source) == len(web)
    for i in range(len(source)):
        assert bytes(source[i].render(draw_annots=True).buffer) == bytes(web[i].render(draw_annots=True).buffer)

with pdfium.PdfDocument("dossier.pdf") as dossier:
    assert [(b.level, b.get_title(), b.get_dest().get_index()) for b in dossier.get_toc()] == [
        (0, "Inicio", 0), (1, "Anexos", 1), (2, "Ángulo", 2), (0, "Fin", 3)]
    for i in range(4):
        page = dossier[i]
        assert page.get_rotation() == i*90
        text = page.get_textpage().get_text_bounded()
        assert f"DOC-{98+i:04}" in text, text
        bitmap = page.render(scale=1)
        # Only the Bates label occupies the lower-right margin.
        ink = [(x, y) for y in range(bitmap.height-30, bitmap.height)
               for x in range(bitmap.width-70, bitmap.width)
               if bitmap.buffer[y*bitmap.stride+x*bitmap.n_channels] < 160]
        assert len(ink) > 25, (i, len(ink))
        assert all(bitmap.width-64 <= x < bitmap.width-11 and bitmap.height-27 <= y < bitmap.height-10
                   for x, y in ink), (i, min(ink), max(ink))

with pdfium.PdfDocument("multilingual.pdf") as multilingual:
    for i in range(4):
        page = multilingual[i]
        text = page.get_textpage().get_text_bounded()
        assert f"Лист-{98+i:04}" in text, text
        bitmap = page.render(scale=1)
        ink = [(x, y) for y in range(bitmap.height-30, bitmap.height)
               for x in range(bitmap.width-80, bitmap.width)
               if bitmap.buffer[y*bitmap.stride+x*bitmap.n_channels] < 160]
        assert len(ink) > 25 and bitmap.width-20 < max(x for x, _ in ink) < bitmap.width-11
print("Unicode Bates labels verified at four rotations.")

with pdfium.PdfDocument("unicode-ocr.pdf") as recognized, pdfium.PdfDocument("ocr-raster.pdf") as raster:
    assert len(recognized) == len(raster) == 2
    for i in range(2):
        body = recognized[i].get_textpage().get_text_bounded()
        assert "Αθήνα Москва" in body, body
        assert bytes(recognized[i].render().buffer) == bytes(raster[i].render().buffer)
with pdfium.PdfDocument("numbered.pdf") as numbered:
    assert len(numbered) == 2
    for i in range(2):
        body = numbered[i].get_textpage().get_text_bounded()
        assert "Informe" in body and f"{i+1} / 2" in body, body
for name in ("drawings.pdf", "recovered.pdf"):
    with pdfium.PdfDocument(name) as doc:
        page = doc[0]
        bitmap = page.render(draw_annots=True)
        for x, y, expected in [(180, 160, (0, 0, 255)), (35, 175, (255, 0, 0)),
                               (120, 170, (0, 255, 0)), (50, 103, (255, 255, 166))]:
            at = y*bitmap.stride+x*bitmap.n_channels
            rgb = bitmap.buffer[at:at+3][::-1]
            assert all(abs(a-b) < 3 for a, b in zip(rgb, expected)), (name, x, y, rgb)

with pdfium.PdfDocument("marks.pdf") as marked:
    bitmap = marked[0].render(draw_annots=True)
    for x, y, red in [(20, 75, True), (20, 90, True), (53, 90, False), (20, 82, False)]:
        at = y*bitmap.stride+x*bitmap.n_channels
        b, g, r = bitmap.buffer[at:at+3]
        assert r == 255 and b == g and (110 < b < 145 if red else b == 255), (x, y, b, g, r)
with pdfium.PdfDocument("smaller.pdf") as smaller:
    image, = smaller[0].get_objects(filter=[pdfium.raw.FPDF_PAGEOBJ_IMAGE])
    assert image.get_px_size() == (128, 64)
with pdfium.PdfDocument("outline-web.pdf") as web:
    assert [(b.get_title(), b.get_dest().get_index()) for b in web.get_toc()] == [("Start", 0), ("End", 2)]

for name in ("paragraph-edit", "vector-redaction"):
    with pdfium.PdfDocument(name+".pdf") as document:
        page = document[0]
        body = page.get_textpage().get_text_bounded()
        assert "KEEP" in body and "SECRET" not in body, body
        image = page.render(scale=1)
        def pixel(x, y):
            at = y*image.stride+x*image.n_channels
            return list(image.buffer[at:at+3])
        assert pixel(20, 164)[0] > 160 and pixel(20, 164)[2] < 20
        if name == "vector-redaction":
            assert "OLD" in body and pixel(34, 50) == [0, 0, 0]
            assert b"/Image" not in Path(name+".pdf").read_bytes()
        else:
            assert "Αθήνα" in body and "OLD" not in body and "otra" in body, body
for name in ("merged-tags", "merged-forms", "merged-layers"):
    assert inspect(name+".pdf")[0] == 2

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
for path in ["tagged.pdf", "accessible.pdf", "accessible2.pdf"]:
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


with pdfium.PdfDocument("rebuilt.pdf") as document:
    page = document[0]
    words = page.get_textpage()
    contents = words.get_text_bounded()
    assert "Apples" in contents and "97" in contents and "42" not in contents
    assert "Oranges" in contents and "13" in contents
    assert document[1].get_rotation() == 90
    assert "Turned" in document[1].get_textpage().get_text_bounded()
    left, bottom, right, top = words.get_charbox(words.get_text_range().index("97"))
    assert 189 <= left <= 193 and 148 <= bottom <= 152 and top > bottom
    bitmap = page.render(scale=1)
    offset = 200*bitmap.stride + 235*bitmap.n_channels
    assert list(bitmap.buffer[offset:offset+3]) == [0, 0, 255]

with pdfium.PdfDocument("reflow.pdf") as document:
    content = " ".join(page.get_textpage().get_text_bounded() for page in document)
    assert content.index("Apples") < content.index("Oranges") < content.index("Turned")
    assert "42" in content and len(document) > 1

with pdfium.PdfDocument("glyph-input.pdf") as original, pdfium.PdfDocument("glyph-rebuilt.pdf") as rebuilt, \
        pdfium.PdfDocument("glyph-edit.pdf") as edited:
    assert rebuilt[0].get_textpage().get_text_bounded().strip() == "AVATAR Original"
    assert edited[0].get_textpage().get_text_bounded().strip() == "AVATAR After"
    for scale in (1, 2):
        a, b, c = [doc[0].render(scale=scale) for doc in (original, rebuilt, edited)]
        assert bytes(a.buffer) == bytes(b.buffer)
        assert bytes(a.buffer) != bytes(c.buffer)
        for y in range(a.height):
            start = y*a.stride
            end = start + 113*scale*a.n_channels
            assert bytes(a.buffer[start:end]) == bytes(c.buffer[start:end])

if Path("local-layout.pdf").exists():
    for path in ["local-layout.pdf","local-reflow.pdf"]:
        with pdfium.PdfDocument(path) as document:
            assert any(page.get_textpage().count_chars() > 0 for page in document)

    for candidate in ["local-substitute.pdf","local-layout.pdf","local-composition.pdf","local-art.pdf"]:
        with pdfium.PdfDocument(os.environ["DNET_PDF_LAYOUT_FIXTURE"]) as original, \
                pdfium.PdfDocument(candidate) as rebuilt:
            assert len(original) == len(rebuilt)
            total = count = 0
            for i in range(len(original)):
                left, right = original[i], rebuilt[i]
                assert left.get_rotation() == right.get_rotation()
                assert max(abs(a-b) for a,b in zip(left.get_size(),right.get_size())) < .01
                a, b = left.render(scale=1), right.render(scale=1)
                assert (a.width, a.height, a.n_channels) == (b.width, b.height, b.n_channels)
                total += sum(abs(u-v) for u, v in zip(bytes(a.buffer), bytes(b.buffer)))
                count += len(a.buffer)
            if candidate == "local-art.pdf":
                assert total == 0, (candidate, total)
            print(f"{candidate} PDFium full-page mean absolute channel difference at 72 dpi {total/count:.3f}/255")

reference = {}
for file in ("layers-input.pdf", "layers-native.pdf", "layers-edit.pdf"):
    with pdfium.PdfDocument(file) as document:
        page = document[0]
        words = page.get_textpage().get_text_bounded()
        assert ("REVISED" if file == "layers-edit.pdf" else "BEHIND") in words
        assert "Outline" in words
        if file == "layers-edit.pdf":
            assert "BEHIND" not in words
        for scale in (1, 2):
            bitmap = page.render(scale=scale)
            def rgb(x, y):
                offset = (180-y)*scale*bitmap.stride + x*scale*bitmap.n_channels
                return tuple(reversed(bitmap.buffer[offset:offset+3]))

            samples = [rgb(x,y) for x,y in [(60,140),(20,30),(80,30),(130,30),(260,30),(180,110),(220,135),(65,88)]]
            assert samples == reference.setdefault(scale, samples)
            assert all(rgb(x,y) == (255,0,0) for x in range(48,86) for y in range(125,154))
            assert rgb(20,30) == (0,0,255) and rgb(80,30)[0] > 190
            assert rgb(130,30)[0] > 220 and rgb(260,30)[2] > 220
            assert rgb(180,110)[0] > rgb(180,110)[1] and rgb(220,135)[1] > rgb(220,135)[0]
            assert max(rgb(65,88)) < 30

for file in ("patterns-input.pdf", "patterns-native.pdf"):
    with pdfium.PdfDocument(file) as document:
        page = document[0]
        for scale in (1, 2):
            bitmap = page.render(scale=scale)
            def pixel(x, y):
                offset = (180-y)*scale*bitmap.stride + x*scale*bitmap.n_channels
                return tuple(reversed(bitmap.buffer[offset:offset+3]))

            for x, y in [(5, 5), (25, 25), (15, 5), (102, 3), (107, 7), (123, 13),
                         (20, 100), (55, 100), (245, 20), (245, 60)]:
                color = pixel(x,y)
                expected = reference.setdefault((x,y,scale), color)
                assert max(abs(a-b) for a,b in zip(color,expected)) <= 2, (file,scale,x,y,color,expected)
            assert pixel(5,5) == (255,0,0) and pixel(15,5) == (255,255,255)
            assert pixel(102,3) == (0,0,255) and pixel(107,7) == (255,255,255)
            assert pixel(20,100)[0] > 170 and pixel(55,100)[1] > 120
            assert pixel(245,20) == (0,255,0) and 125 <= pixel(245,60)[1] <= 130

for file, left, right in [("screen.pdf", (255,0,0), (255,255,255)), ("print.pdf", (255,255,255), (0,0,255))]:
    with pdfium.PdfDocument(file) as document:
        for scale in (1, 2):
            bitmap = document[0].render(scale=scale)
            def color(x, y):
                index = (180-y)*scale*bitmap.stride + x*scale*bitmap.n_channels
                return tuple(reversed(bitmap.buffer[index:index+3]))
            for x in (21, 50, 79):
                for y in (26, 50, 74):
                    assert color(x,y) == left and color(x+70,y) == right, (file,scale,x,y)
            assert color(19,50) == color(151,50) == (255,255,255)

for fixture in ["curves", "layers", "patterns"]:
    with pdfium.PdfDocument(f"{fixture}-input.pdf") as source, pdfium.PdfDocument(f"{fixture}-art.pdf") as rebuilt:
        for scale in (1, 2, 4):
            a, b = source[0].render(scale=scale), rebuilt[0].render(scale=scale)
            assert (a.width, a.height, a.stride) == (b.width, b.height, b.stride)
            assert bytes(a.buffer) == bytes(b.buffer), (fixture, scale)

with pdfium.PdfDocument("curves-input.pdf") as source, pdfium.PdfDocument("curves-edit.pdf") as edited, \
        pdfium.PdfDocument("curves-sheet.pdf") as sheet, pdfium.PdfDocument("curves-reference.pdf") as reference_sheet, \
        pdfium.PdfDocument("curves-native.pdf") as native:
    text = edited[0].get_textpage().get_text_bounded()
    assert "FINAL" in text and "DRAFT" not in text
    for scale in (1, 2, 4):
        a,b,c = [doc[0].render(scale=scale) for doc in (source,edited,sheet)]
        old, new, both = bytes(a.buffer), bytes(b.buffer), bytes(c.buffer)
        assert old != new and c.width == 2*a.width
        assert both == bytes(reference_sheet[0].render(scale=scale).buffer), scale
        # Check that the renderer actually painted the gradient, Coons patch and five mask levels.
        def sample(x, y):
            index = (180-y)*scale*a.stride + x*scale*a.n_channels
            return tuple(reversed(old[index:index+3]))
        assert sample(25,90)[2] > sample(102,100)[2] > 100
        assert sample(195,85)[2] < 60 and sample(256,85)[2] > 120
        green = [sample(x,20)[1] for x in (180,200,220,240,265)]
        assert all(u>v for u,v in zip(green,green[1:]))
        mask = native[0].render(scale=scale)
        assert mask.stride == a.stride
        for y in range(148*scale, 168*scale):
            start = y*a.stride + 172*scale*a.n_channels
            end = y*a.stride + 273*scale*a.n_channels
            assert old[start:end] == bytes(mask.buffer[start:end]), (scale, y)
        for y in range(a.height):
            row = old[y*a.stride:(y+1)*a.stride]
            offset = y*c.stride
            assert row == both[offset:offset+a.stride], (scale,y)
            skip = 75*scale*a.n_channels if y >= 150*scale else 0
            assert row[skip:] == new[y*a.stride+skip:(y+1)*a.stride]
print("PDFium full artwork, two-up sheets and unchanged area of a text edit passed")
