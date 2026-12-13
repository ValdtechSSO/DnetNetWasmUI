"""Generate controlled fixtures, export locally with LibreOffice, and run the visual checks."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

from pptx import Presentation
from pptx.util import Inches

here = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("work", type=Path, help="new directory for fixtures, exports and measurements")
parser.add_argument("--no-build", action="store_true")
args = parser.parse_args()
work = args.work.resolve()
work.mkdir(parents=True, exist_ok=False)
inputs = work / "inputs"
inputs.mkdir()
with tempfile.TemporaryDirectory() as tmp:
    mixed = Path(tmp, "mixed")
    subprocess.run([sys.executable, here.parent / "docling-corpus/mixed.py", mixed, "--count", "2"], check=True)
    for ext in ("docx", "xlsx", "pptx"):
        shutil.copyfile(mixed / f"case-0001.{ext}", inputs / f"Docling-check-{ext}.{ext}")
    deck = Presentation()
    page = deck.slides.add_slide(deck.slide_layouts[6])
    png = here.parents[2] / "samples/Dnet.NetWasm.Examples/wwwroot/img/sample.png"
    page.shapes.add_picture(str(png), Inches(1), Inches(2), Inches(4), Inches(2.5))
    deck.save(inputs / "placement.pptx")
    # Only open our own generated inputs. Never open external corpus documents here.
    reference = work / "reference"
    reference.mkdir()
    subprocess.run(["soffice", "-env:UserInstallation="+Path(tmp, "profile").as_uri(), "--headless",
                    "--convert-to", "pdf", "--outdir", reference, *sorted(inputs.iterdir())],
                   check=True, timeout=120)
output = work / "results"
subprocess.run([sys.executable, here / "visual.py", inputs, reference, output] +
               (["--no-build"] if args.no_build else []), check=True)
metrics = json.loads((output / "metrics.json").read_text())
for name, record in metrics.items():
    if name == "placement.pptx":
        if (record["pages"][0]["imageIoU"] or 0) < .98:
            raise SystemExit("Incorrect picture placement")
    elif (record["textF1"] or 0) < .90 or record["order"] < .90:
        raise SystemExit(f"Text or reading-order regression in {name}")
    if name.endswith((".docx", ".xlsx")) and record["tableCellF1"] != 1:
        raise SystemExit(f"Unexpected table contents in {name}")
    if any(page["meanRGBError"] > 5 or page["inkError"] > 165 for page in record["pages"]):
        raise SystemExit(f"Preview error outside the smoke-test limits in {name}")
