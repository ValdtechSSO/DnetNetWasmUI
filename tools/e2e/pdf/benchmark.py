"""Cold first-page comparison. Run from the repository root after --business."""
import hashlib
import json
import os
from pathlib import Path
import platform
import resource
import statistics
import subprocess
import sys
import tempfile
import time

# A fresh supervisor for each invocation isolates the child high-water mark.
if sys.argv[1:2] == ["--measure"]:
    start = time.perf_counter()
    subprocess.run(sys.argv[2:], check=True, stdout=subprocess.PIPE, timeout=90)
    ms = (time.perf_counter() - start) * 1000
    peak = resource.getrusage(resource.RUSAGE_CHILDREN).ru_maxrss
    print(json.dumps([round(ms, 2), round(peak / (1048576 if sys.platform == "darwin" else 1024), 2)]))
    sys.exit()

if sys.argv[1:2] == ["--pdfium"]:
    import pypdfium2 as pdfium
    with pdfium.PdfDocument(sys.argv[2]) as pdf:
        pdf[0].render(scale=1, draw_annots=True).to_pil().save(sys.argv[3])
    sys.exit()

from PIL import Image, ImageChops, ImageStat
from pypdfium2.version import PDFIUM_INFO

results = Path("artifacts/pdf/quality")
cache = Path(os.getenv("DNET_PDF_PUBLIC_CACHE", "artifacts/pdf/public"))
dll = Path("tools/e2e/pdf/bin/Release/net10.0/PdfInterop.dll")
report = dict(os=platform.platform(), python=platform.python_version(), pdfium=str(PDFIUM_INFO),
              poppler=subprocess.check_output(["pdftoppm", "-v"], stderr=subprocess.STDOUT, text=True).splitlines()[0],
              dotnet=subprocess.check_output(["dotnet", "--list-runtimes"], text=True).splitlines(),
              assembly_sha256=hashlib.sha256(dll.read_bytes()).hexdigest(), dpi=72, page=1, runs=3, rows=[])


def padded(image, size):
    canvas = Image.new("RGB", size, "white")
    canvas.paste(image)
    return canvas


for doc in json.loads((results / "business.json").read_text()):
    src = cache / (doc["name"] + ".pdf")
    if doc["error"] or hashlib.sha256(src.read_bytes()).hexdigest() != doc["sha256"]:
        raise ValueError(f"Unverified fixture {src}")
    with tempfile.TemporaryDirectory() as work:
        engines = {
            "Dnet": ["dotnet", dll, "--render-first", src, "Dnet.png"],
            "PDFium": [sys.executable, __file__, "--pdfium", src, "PDFium.png"],
            "Poppler": ["pdftoppm", "-cropbox", "-singlefile", "-r", "72", "-png", src, "Poppler"]
        }
        samples = {key: [] for key in engines}
        order = list(engines)
        images = {}
        for i in range(report["runs"]):
            for key in order[i:] + order[:i]:
                command = engines[key].copy()
                command[-1] = str(Path(work) / command[-1])
                target = Path(work) / (key + ".png")
                target.unlink(missing_ok=True)
                samples[key].append(json.loads(subprocess.check_output([sys.executable, __file__, "--measure", *command])))
                with Image.open(target) as img:
                    images[key] = img.convert("RGB")
        reference = images["PDFium"]
        for key in engines:
            image = images[key]
            size = tuple(map(max, image.size, reference.size))
            difference = ImageChops.difference(padded(image, size), padded(reference, size))
            mae = round(statistics.mean(ImageStat.Stat(difference).mean), 3)
            ms, rss = map(statistics.median, zip(*samples[key]))
            row = dict(name=doc["name"], sha256=doc["sha256"], engine=key, pixels=image.size,
                       ms=ms, peak_mib=rss, png_bytes=(Path(work) / (key + ".png")).stat().st_size,
                       mae=mae, samples_ms_mib=samples[key])
            report["rows"].append(row)
            print(doc["name"], key, ms, rss, mae, image.size, flush=True)
if len(report["rows"]) != 21:
    raise ValueError("Missing fixtures")
(results / "benchmark.json").write_text(json.dumps(report, indent=2) + "\n")
