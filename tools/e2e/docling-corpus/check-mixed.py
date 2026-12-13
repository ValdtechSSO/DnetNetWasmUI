"""Compare 256 generated files against the frozen Python Docling reference."""
import argparse
import hashlib
from pathlib import Path
import subprocess
import sys
import tempfile

corpus = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument("--inputs", type=Path, help="existing output of mixed.py")
parser.add_argument("--reference", type=Path, help="independent compare.py cache, instead of the frozen digest list")
parser.add_argument("--record", type=Path, help="new digest list from --reference only")
args = parser.parse_args()
if args.record and not args.reference:
    parser.error("Recording requires a Python reference cache.")

def digest(file):
    return hashlib.sha256(file.read_text(encoding="utf-8").strip().encode("utf-8")).hexdigest()

with tempfile.TemporaryDirectory() as work:
    inputs = args.inputs or Path(work, "inputs")
    if not args.inputs:
        subprocess.run([sys.executable, corpus / "mixed.py", inputs], check=True)
    names = [f"case-{i:04}.{ext}" for i in range(64) for ext in ("docx","pdf","pptx","xlsx")]
    if sorted(p.name for p in inputs.iterdir() if p.is_file()) != names:
        raise SystemExit("Expected the complete mixed.py corpus.")
    # ZIP metadata changes between generations. Associate the expected result
    # with a stable case name, and find the actual export by content hash.
    keys = {name: hashlib.sha256((inputs / name).read_bytes()).hexdigest().upper() +
            Path(name).suffix for name in names}
    if args.reference:
        expected = {name: digest(args.reference / key) for name, key in keys.items()}
    else:
        rows = (corpus / "mixed-reference.tsv").read_text(encoding="ascii").splitlines()
        expected = dict(row.split("\t") for row in rows)
        if len(rows) != len(names) or sorted(expected) != names:
            raise SystemExit("Incomplete Python reference.")
    if args.record:
        with args.record.open("x", encoding="ascii", newline="\n") as out:
            for name in names:
                print(name, expected[name], sep="\t", file=out)
    actual = Path(work, "exports")
    subprocess.run(["dotnet", "run", "--project", corpus, "-c", "Release", "--",
                    "--docling-markdown", "--emit-markdown", actual, inputs],
                   check=True, stdout=subprocess.DEVNULL)
    failed = [name for name, key in keys.items() if digest(actual / key) != expected[name]]
    if failed:
        raise SystemExit("Python Docling Markdown mismatch in " + ", ".join(failed))
    print(f"Python Docling Markdown agreement and C# round trips passed for {len(names)} inputs.")
