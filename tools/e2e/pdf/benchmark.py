"""Cold first-page comparison. Run from the repository root after --business."""
import argparse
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
        options = dict(force_bitmap_format=pdfium.raw.FPDFBitmap_BGRA, rev_byteorder=True) if len(sys.argv)>4 else {}
        pdf[0].render(scale=1, draw_annots=True, **options).to_pil().save(sys.argv[-1])
    sys.exit()

from PIL import Image, ImageChops, ImageStat
from pypdfium2.version import PDFIUM_INFO

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--native", type=Path, help="published PdfRender executable, also measure single-page JIT")
parser.add_argument("--pdfium-native", type=Path, help="native PDFium comparison executable linked to pypdfium2's library")
parser.add_argument("--baseline", type=Path, help="previous Release PdfInterop.dll, with dependencies alongside")
parser.add_argument("--runs", type=int, default=3)
parser.add_argument("--require-parity", action="store_true", help="fail if native medians exceed either reference")
args = parser.parse_args()
if args.runs < 3 or (args.require_parity and not args.pdfium_native) or (args.pdfium_native and not args.native):
    parser.error("Use at least three runs and provide --native and --pdfium-native for the parity gate")

results = Path("artifacts/pdf/quality")
cache = Path(os.getenv("DNET_PDF_PUBLIC_CACHE", "artifacts/pdf/public"))
dll = Path("tools/e2e/pdf/bin/Release/net10.0/PdfInterop.dll")
report = dict(os=platform.platform(), python=platform.python_version(), pdfium=str(PDFIUM_INFO),
              poppler=subprocess.check_output(["pdftoppm", "-v"], stderr=subprocess.STDOUT, text=True).splitlines()[0],
              dotnet=subprocess.check_output(["dotnet", "--list-runtimes"], text=True).splitlines(),
              assembly_sha256=hashlib.sha256(dll.read_bytes()).hexdigest(), dpi=72, page=1, runs=args.runs, rows=[])
if args.native:
    report["native_sha256"] = hashlib.sha256(args.native.read_bytes()).hexdigest()
if args.pdfium_native:
    report["pdfium_native_sha256"] = hashlib.sha256(args.pdfium_native.read_bytes()).hexdigest()
if args.baseline:
    report["baseline_sha256"] = hashlib.sha256(args.baseline.read_bytes()).hexdigest()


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
        if args.native:
            engines["DnetPage"] = ["dotnet", dll, "--render-page", src, "DnetPage.png"]
            engines["DnetAOT"] = [args.native.resolve(), src, "DnetAOT.png"]
        if args.baseline:
            engines["DnetBefore"] = ["dotnet", args.baseline, "--render-first", src, "DnetBefore.png"]
        if args.pdfium_native:
            engines["PDFium"].insert(-1, "--rgba")
            engines["PDFiumNative"] = [args.pdfium_native.resolve(), src, "PDFiumNative.png"]
        samples = {key: [] for key in engines}
        original = None
        pdfium_pixels = None
        order = list(engines)
        images = {}
        for i in range(report["runs"]):
            offset = i % len(order)
            for key in order[offset:] + order[:offset]:
                command = engines[key].copy()
                command[-1] = str(Path(work) / command[-1])
                target = Path(work) / (key + ".png")
                target.unlink(missing_ok=True)
                samples[key].append(json.loads(subprocess.check_output([sys.executable, __file__, "--measure", *command])))
                with Image.open(target) as img:
                    images[key] = img.convert("RGB")
                    if key.startswith("Dnet"):
                        pixels = (img.size, hashlib.sha256(img.convert("RGBA").tobytes()).hexdigest())
                        if original is None:
                            original = pixels
                        if pixels != original:
                            raise ValueError(f"{src} {key} RGBA mismatch against the first Dnet run")
                    elif key.startswith("PDFium"):
                        pixels = (img.size, hashlib.sha256(images[key].tobytes()).hexdigest())
                        if pdfium_pixels is None:
                            pdfium_pixels = pixels
                        if pixels != pdfium_pixels:
                            raise ValueError(f"{src} {key} RGB mismatch against PDFium")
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
            if key.startswith("Dnet"):
                row["rgba_sha256"] = original[1]
            report["rows"].append(row)
            print(doc["name"], key, ms, rss, mae, image.size, flush=True)
if len(report["rows"]) != 7 * len(engines):
    raise ValueError("Missing fixtures")
summary = {}
for key in engines:
    rows = [r for r in report["rows"] if r["engine"] == key]
    summary[key] = {m: statistics.median(r[m] for r in rows) for m in ("ms", "peak_mib", "png_bytes", "mae")}
    print(key, summary[key])
report["medians"] = summary
filename = "benchmark-page.json" if args.native else "benchmark.json"
(results / filename).write_text(json.dumps(report, indent=2) + "\n")
if args.require_parity:
    for metric in ("ms", "peak_mib"):
        for engine in ("PDFiumNative", "Poppler"):
            if summary["DnetAOT"][metric] > summary[engine][metric]:
                raise SystemExit(f"Native median {metric} exceeded {engine}")
