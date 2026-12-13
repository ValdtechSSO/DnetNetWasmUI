"""Measure Office previews against local PDF exports, without opening files in a desktop app."""
import argparse
from contextlib import closing
from collections import Counter
import difflib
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
    actual = words(model.pop("text"))
    model["tableCellF1"] = f1(cells(tables(source)), cells(model.pop("tables")))
    text = []
    with pdfium.PdfDocument(reference) as doc:
        if len(doc) != len(model["pages"]):
            raise ValueError(f"{source.name} page count {len(model['pages'])} vs {len(doc)}")
        for page, data in zip(doc, model["pages"], strict=True):
            with closing(page.get_textpage()) as layer:
                text.extend(words(layer.get_text_bounded()))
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", type=Path)
    parser.add_argument("reference", type=Path, help="directory with same-stem PDFs from one engine")
    parser.add_argument("output", type=Path)
    parser.add_argument("--font", action="append", default=[], metavar="FAMILY=FILE", help="local TrueType face, repeatable")
    parser.add_argument("--no-build", action="store_true")
    parser.add_argument("--baseline", type=Path, help="previous metrics.json for the same engine")
    args = parser.parse_args()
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
    (args.output / "metrics.json").write_text(json.dumps(report, indent=2)+"\n")
    for key, row in report.items():
        print(key, "text", row["textF1"], "order", row["order"], "tables", row["tableCellF1"],
              "RGB error", [round(p["meanRGBError"], 3) for p in row["pages"]])
    if args.baseline:
        old = json.loads(args.baseline.read_text())
        if old.keys() != report.keys():
            raise SystemExit("Changed document set")
        for key, row in report.items():
            prior = old[key]
            def worse(before, after):
                return (before is None) != (after is None) or (before is not None and after < before-0.001)
            if any(worse(prior[k], row[k]) for k in ("textF1", "order", "tableCellF1")):
                raise SystemExit(f"Extraction regression in {key}")
            for a, b in zip(prior["pages"], row["pages"], strict=True):
                if (a["referenceSize"] != b["referenceSize"] or (a["Width"], a["Height"]) != (b["Width"], b["Height"]) or
                        worse(a["imageIoU"], b["imageIoU"]) or
                        b["meanRGBError"] > a["meanRGBError"]+0.1 or b["inkError"] > a["inkError"]+1):
                    raise SystemExit(f"Visual regression in {key}, page {b['Number']}")


if __name__ == "__main__":
    main()
