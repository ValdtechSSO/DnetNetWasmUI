"""Offline differential check. Only staged, pinned corpus files and deterministic variants."""
from collections import Counter
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile

import pypdfium2 as pdfium
from PIL import Image, ImageChops, ImageStat


def compare(image, other):
    if max(abs(x-y) for x, y in zip(image.size, other.size)) > 1:
        raise ValueError(f"Geometry mismatch {image.size} / {other.size}")
    if other.size != image.size:
        other = other.resize(image.size, Image.Resampling.BILINEAR)
    # RGB mean absolute error in [0,1]. Text smoothing differs between the engines.
    return round(sum(ImageStat.Stat(ImageChops.difference(image, other)).mean) / 765, 6)


def measure(item, root, baseline):
    name = item["name"]
    src = root / (name + ".pdf")
    if hashlib.sha256(src.read_bytes()).hexdigest() != item["sha256"]:
        raise ValueError("Source changed during comparison")
    if item["issue"] == "structure.rebuilt":
        # Both external readers may reject a missing trailer. Record their
        # actual verdicts, then compare against the paired, complete input.
        try:
            with pdfium.PdfDocument(src) as damaged:
                item["pdfiumOpened"] = len(damaged) == 1
        except pdfium.PdfiumError:
            item["pdfiumOpened"] = False
        probe = subprocess.run(["pdftoppm", "-singlefile", "-r", "72", str(src)],
                               capture_output=True, timeout=15)
        item["popplerOpened"] = probe.returncode == 0 and bool(probe.stdout)
        item["reference"] = f"variant-{int(name.split('-')[1])-6:03}"
        src = root / (item["reference"] + ".pdf")
    with tempfile.TemporaryDirectory() as work, pdfium.PdfDocument(src) as doc:
        doc.init_forms()
        prefix = Path(work) / "p"
        result = subprocess.run(["pdftoppm", "-cropbox", "-r", "72", "-png", str(src), str(prefix)],
                                capture_output=True, timeout=90, check=True)
        outputs = sorted(Path(work).glob("p-*.png"), key=lambda p: int(p.stem[2:]))
        if len(outputs) != item["pages"] or len(doc) != item["pages"]:
            raise ValueError(f"{name} page count mismatch")
        item["popplerWarnings"] = len(result.stderr.splitlines())
        for i, path in enumerate(outputs):
            with Image.open(root / f"{name}-{i+1}.png") as file:
                image = file.convert("RGB")
            with Image.open(path) as file:
                poppler = file.convert("RGB")
            page = doc[i]
            bmp = page.render(scale=1, may_draw_forms=True)
            reference = bmp.to_pil().convert("RGB").copy()
            bmp.close()
            page.close()
            variant = item["mode"] == "variant"
            if variant and image.tobytes() != baseline:
                raise ValueError(f"{name} changed intact marks")
            raw = [compare(image, ref) for ref in (reference, poppler)]
            # Downsample all three 72 dpi rasters with the same filter. Direct
            # low-resolution rendering uses engine-specific text hinting.
            for raster in (image, reference, poppler):
                raster.thumbnail((160, 160), Image.Resampling.LANCZOS)
            scores = [compare(image, ref) for ref in (reference, poppler)]
            yield dict(page=i+1, pdfium=scores[0], poppler=scores[1], raw72=raw,
                       passed=max(raw + scores) <= (0.01 if variant else 0.10))


def main(root, target, group):
    rows = json.loads((root / "manifest.json").read_text())
    counts = Counter(item["mode"] for item in rows)
    if counts != {"public": 11 if group == "business" else 4, "variant": 84}:
        raise ValueError("Unexpected corpus size")
    with Image.open(root / "variant-001-1.png") as clean:
        expected = clean.convert("RGB")
        if expected.getpixel((40, 40)) != (255, 0, 0) or expected.getpixel((120, 40)) != (0, 0, 255):
            raise ValueError("Missing control marks")
        baseline = expected.tobytes()
    failed = []
    for item in rows:
        try:
            item["scores"] = list(measure(item, root, baseline))
            if not all(score["passed"] for score in item["scores"]):
                failed.append(item["name"])
        except (ValueError, OSError, subprocess.SubprocessError, pdfium.PdfiumError) as error:
            item["error"] = str(error)[:300]
            failed.append(item["name"])
    target.write_text(json.dumps(dict(documents=rows, failures=failed), indent=2)+"\n")
    print(f"Reader corpus: {len(rows)} inputs, {sum(x['pages'] for x in rows)} pages, {len(failed)} failures")
    if failed:
        raise SystemExit(f"Review {target}: " + ", ".join(failed))


if __name__ == "__main__":
    main(Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3])
