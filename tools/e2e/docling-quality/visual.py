"""Measure Office previews against local PDF exports, without opening files in a desktop app."""
import argparse
from contextlib import closing
from collections import Counter
import difflib
import hashlib
from html import escape
from urllib.parse import quote
import json
from pathlib import Path
import re
import subprocess
import unicodedata

import docx
import openpyxl
from PIL import Image, ImageChops, ImageStat
import pptx
import pypdfium2 as pdfium


def words(text):
    return re.findall(r"\w+", unicodedata.normalize("NFKC", text).casefold())


def page_words(text):
    # PDF text layers often join a superscript to the preceding word.
    # Split letter/digit boundaries in both layers, keeping the digits.
    return Counter(re.findall(r"[^\W\d_]+|\d+|_+", unicodedata.normalize("NFKC", text).casefold()))


def f1(a, b):
    return 2 * sum((a & b).values()) / (sum(a.values()) + sum(b.values())) if a or b else None


def tables(source):
    if source.suffix == ".xlsx":
        book = openpyxl.load_workbook(source, read_only=True, data_only=True)
        try:
            return [list(s.values) for s in book.worksheets]
        finally:
            book.close()
    if source.suffix == ".docx":
        items = docx.Document(source).tables
    else:
        items = [s.table for slide in pptx.Presentation(source).slides for s in slide.shapes if s.has_table]
    return [[[cell.text for cell in row.cells] for row in table.rows] for table in items]


def cells(items):
    return Counter((t, i, j, str(value).strip()) for t, table in enumerate(items)
                   for i, row in enumerate(table) for j, value in enumerate(row)
                   if value is not None and str(value).strip())


def iou(a, b):
    def area(rect):
        return max(0, rect[2]-rect[0]) * max(0, rect[3]-rect[1])
    overlap = area((max(a[0], b[0]), max(a[1], b[1]), min(a[2], b[2]), min(a[3], b[3])))
    return overlap / max(1e-8, area(a)+area(b)-overlap)


def placements(a, b):
    # Greedy one-to-one matching. A missing or extra picture contributes zero.
    count = max(len(a), len(b))
    if not count:
        return None
    if len(a)*len(b) > 100000:
        raise ValueError("Too many picture pairs")
    used, paired = set(), set()
    total = 0
    pairs = [(iou(x, y), i, j) for i, x in enumerate(a) for j, y in enumerate(b)]
    for score, i, j in sorted(pairs, reverse=True):
        if i not in used and j not in paired:
            used.add(i)
            paired.add(j)
            total += score
    return total/count


def compare(source, reference, output):
    model = json.loads((output / "model.json").read_text())
    with source.open("rb") as stream:
        model["sourceDigest"] = hashlib.file_digest(stream, "sha256").hexdigest()
    actual = words(model.pop("text"))
    model["tableCellF1"] = f1(cells(tables(source)), cells(model.pop("tables")))
    text = []
    with pdfium.PdfDocument(reference) as doc:
        if len(doc) != len(model["pages"]):
            raise ValueError(f"{source.name} page count {len(model['pages'])} vs {len(doc)}")
        for page, data in zip(doc, model["pages"], strict=True):
            with closing(page.get_textpage()) as layer:
                page_text = layer.get_text_bounded()
                text.extend(words(page_text))
            # Compare placement as well as logical extraction. The concatenated
            # text alone cannot reveal content moved to the wrong page.
            positioned = " ".join(data.pop("positioned"))
            data["pageTextF1"] = f1(page_words(positioned), page_words(page_text)) if page_text else None
            boxes = []
            for picture in page.get_objects(filter=[pdfium.raw.FPDF_PAGEOBJ_IMAGE]):
                x, y, right, top = picture.get_bounds()
                boxes.append([x, page.get_height()-top, right, page.get_height()-y])
            data["imageIoU"] = placements(data.pop("pictures"), boxes)
            if max(page.get_width(),page.get_height()) > 16384 or page.get_width()*page.get_height() > 16777216:
                raise ValueError("Reference too large")
            with closing(page.render(scale=1)) as bmp:
                expected = bmp.to_pil().convert("RGB")
            candidate = Image.open(output / f"{data['Number']}.png").convert("RGB")
            data["referenceSize"] = list(expected.size)
            data["referencePixels"] = hashlib.sha256(expected.tobytes()).hexdigest()
            expected.save(output / f"{data['Number']}-reference.png")
            w, h = max(candidate.width, expected.width), max(candidate.height, expected.height)
            if w*h > 16777216:
                raise ValueError("Comparison canvas too large")
            def pad(im):
                canvas = Image.new("RGB", (w, h), "white")
                canvas.paste(im)
                return canvas
            a, b = pad(expected), pad(candidate)
            diff = ImageChops.difference(a, b)
            data["meanRGBError"] = sum(ImageStat.Stat(diff).mean)/3
            # Avoid rewarding an empty preview just because most pixels are white.
            mask = ImageChops.darker(a, b).convert("L").point(lambda x: 255 if x < 245 else 0)
            if not mask.getbbox() or min(a.convert("L").getextrema()) >= 245 or min(b.convert("L").getextrema()) >= 245:
                raise ValueError("Missing or blank reference")
            data["inkError"] = sum(ImageStat.Stat(diff, mask).mean)/3
            diff.save(output / f"{data['Number']}-diff.png")
            page.close()
    model["textF1"] = f1(Counter(actual), Counter(text)) if text else None
    model["order"] = difflib.SequenceMatcher(None, text, actual, autojunk=False).ratio() if text else None
    return model


def review(output, report):
    """Write a local visual comparison even when a baseline check will fail."""
    with (output / "index.html").open("w", encoding="utf-8") as page:
        page.write("""<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Docling · Office comparison</title>
<style>
body{margin:0 auto;padding:1rem;max-width:92rem;background:#f3f5f7;color:#17283f;font:16px system-ui}
h1{font-size:1.55rem}h2{font-size:1.1rem;overflow-wrap:anywhere}
article{margin:2rem 0}section{margin:1rem 0;padding:1rem;background:white;border:1px solid #d5dee6}
header{display:flex;align-items:center;gap:1rem;flex-wrap:wrap;font-variant-numeric:tabular-nums}
header label{margin-left:auto}input{vertical-align:middle;accent-color:#036c67}
figure{margin:1rem 0 0;position:relative;background:white;outline:1px solid #d5dee6}
figure img{display:block;position:absolute;top:0;left:0;height:auto}
figure div{position:absolute;inset:0;background:#fff;clip-path:inset(0 0 0 var(--cut,50%))}
figure i{position:absolute;left:var(--cut,50%);height:100%;border-left:1px solid #007b79}
details{margin-top:1rem}summary{cursor:pointer;color:#006563}details img{max-width:100%}
</style><h1>Docling · Office comparison</h1>
<p>Drag the divider to compare the reference on the left with Docling on the right.
Errors are mean absolute channel differences on a scale of 0 to 255.</p>""")
        for name, row in report.items():
            page.write(f"<article><h2>{escape(name)}</h2>")
            for data in row["pages"]:
                number = data["Number"]
                prefix = f"{quote(name, safe='')}/{number}"
                rw, rh = data["referenceSize"]
                width, height = max(rw, data["Width"]), max(rh, data["Height"])
                page.write(f"""<section><header><strong>Page {number}</strong>
<span>RGB {data['meanRGBError']:.3f}</span><span>Ink {data['inkError']:.2f}</span>
<label>Divider <input type="range" min="0" max="100" value="50"></label></header>
<figure style="max-width:{width}px;aspect-ratio:{width}/{height}">
<img loading="lazy" src="{prefix}-reference.png" alt="Reference" style="width:{100*rw/width}%">
<div><img loading="lazy" src="{prefix}.png" alt="Docling" style="width:{100*data['Width']/width}%"></div>
<i></i></figure><details><summary>Pixel differences</summary>
<img loading="lazy" src="{prefix}-diff.png" alt="Absolute RGB differences"></details></section>""")
            page.write("</article>")
        page.write("""<script>
for (const input of document.querySelectorAll('input')) {
    const figure = input.closest('section').querySelector('figure');
    input.oninput = () => figure.style.setProperty('--cut', input.value + '%');
}
</script></html>""")


def check_baseline(old, report):
    if old.keys() != report.keys():
        raise SystemExit("Changed document set")
    for key, row in report.items():
        prior = old[key]
        if prior.get("sourceDigest", row["sourceDigest"]) != row["sourceDigest"]:
            raise SystemExit(f"Changed input bytes in {key}")
        if prior.get("fontDigests", row["fontDigests"]) != row["fontDigests"]:
            raise SystemExit(f"Changed font set in {key}")
        if len(prior["pages"]) != len(row["pages"]):
            raise SystemExit(f"Changed page count in {key}")
        def worse(before, after):
            return (before is None) != (after is None) or (before is not None and after < before-0.001)
        if any(worse(prior[k], row[k]) for k in ("textF1", "order", "tableCellF1")):
            raise SystemExit(f"Extraction regression in {key}")
        for a, b in zip(prior["pages"], row["pages"], strict=True):
            if a.get("referencePixels", b["referencePixels"]) != b["referencePixels"]:
                raise SystemExit(f"Changed reference pixels in {key}, page {b['Number']}")
            if (a["referenceSize"] != b["referenceSize"] or (a["Width"], a["Height"]) != (b["Width"], b["Height"]) or
                    ("pageTextF1" in a and worse(a["pageTextF1"], b["pageTextF1"])) or
                    worse(a["imageIoU"], b["imageIoU"]) or
                    b["meanRGBError"] > a["meanRGBError"]+0.1 or b["inkError"] > a["inkError"]+1):
                raise SystemExit(f"Visual regression in {key}, page {b['Number']}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", type=Path)
    parser.add_argument("reference", type=Path, help="directory with same-stem PDFs from one engine")
    parser.add_argument("output", type=Path)
    parser.add_argument("--font", action="append", default=[], metavar="FAMILY=FILE", help="local TrueType face, repeatable")
    parser.add_argument("--no-build", action="store_true")
    parser.add_argument("--baseline", type=Path, help="previous metrics.json for the same engine")
    args = parser.parse_args()
    fonts = {}
    for pair in args.font:
        family, sep, path = pair.partition("=")
        if not family or not sep or family in fonts or not Path(path).is_file():
            parser.error("Provide each font once as FAMILY=FILE")
        with Path(path).open("rb") as stream:
            fonts[family] = hashlib.file_digest(stream, "sha256").hexdigest()
    files = sorted(p for p in args.inputs.iterdir() if p.suffix in (".xlsx", ".docx", ".pptx")
                   and not p.name.startswith("~"))
    if not files or len(set(p.stem for p in files)) != len(files):
        parser.error("Provide Office files with unique stems")
    project = Path(__file__).resolve().parent
    if not args.no_build:
        subprocess.run(["dotnet", "build", project, "-c", "Release"], check=True)
    args.output.mkdir(parents=True, exist_ok=False)
    report = {}
    for source in files:
        dest = args.output / source.name
        subprocess.run(["dotnet", project / "bin/Release/net10.0/DoclingQuality.dll", source, dest, *args.font],
                       timeout=90, check=True)
        report[source.name] = compare(source, args.reference / (source.stem+".pdf"), dest)
        report[source.name]["fontDigests"] = fonts
    review(args.output, report)
    (args.output / "metrics.json").write_text(json.dumps(report, indent=2)+"\n")
    for key, row in report.items():
        print(key, "text", row["textF1"], "order", row["order"], "tables", row["tableCellF1"],
              "RGB error", [round(p["meanRGBError"], 3) for p in row["pages"]])
    if args.baseline:
        old = json.loads(args.baseline.read_text())
        check_baseline(old, report)


if __name__ == "__main__":
    main()
