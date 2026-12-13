"""Compare trusted Office inputs with two sets of local PDF exports and time the AOT worker."""
import argparse
from pathlib import Path
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("inputs", type=Path)
parser.add_argument("microsoft", type=Path, help="Word, Excel and PowerPoint PDFs")
parser.add_argument("libreoffice", type=Path, help="Writer, Calc and Impress PDFs")
parser.add_argument("output", type=Path, help="new directory for both comparisons and wasm.json")
parser.add_argument("--baseline", type=Path, help="previous output directory")
parser.add_argument("--font", action="append", default=[], metavar="FAMILY=FILE")
parser.add_argument("--no-build", action="store_true", help="reuse the published Lab and Release test and quality builds")
args = parser.parse_args()
engines = {"microsoft": args.microsoft, "libreoffice": args.libreoffice}
if args.microsoft.resolve() == args.libreoffice.resolve():
    parser.error("Use separate reference directories")
for ext in ("docx", "xlsx", "pptx"):
    files = [p for p in args.inputs.glob("*."+ext) if not p.name.startswith("~") and p.is_file()]
    if not files:
        parser.error("Missing "+ext+" input")
    for path in files:
        for folder in engines.values():
            pdf = folder / (path.stem+".pdf")
            if not pdf.is_file():
                parser.error(f"Missing reference {pdf}")

args.output.mkdir(parents=True, exist_ok=False)
if not args.no_build:
    subprocess.run(["bash", root / "samples/Dnet.NetWasm.DoclingLab/test.sh"], check=True)
    subprocess.run(["dotnet", "build", here, "-c", "Release"], check=True)
for name, folder in engines.items():
    cmd = [sys.executable, here / "visual.py", args.inputs, folder, args.output / name, "--no-build"]
    if args.baseline:
        cmd.extend(["--baseline", args.baseline / name / "metrics.json"])
    for face in args.font:
        cmd.extend(["--font", face])
    subprocess.run(cmd, check=True)
subprocess.run(["node", here / "office-wasm.mjs", args.inputs, args.output / "wasm.json"], check=True)
