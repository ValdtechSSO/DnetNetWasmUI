"""Reproduce the small daily check or the complete pre-release run. No network by default."""
import argparse
import base64
from collections import Counter
import concurrent.futures
import hashlib
import json
from pathlib import Path
import re
import statistics
import subprocess
import tempfile
from urllib.parse import urlsplit

here = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("cache", type=Path)
parser.add_argument("--full", action="store_true", help="all 1,000 inputs instead of 24")
parser.add_argument("--fetch", action="store_true", help="download missing public files after inspecting public.tsv")
parser.add_argument("--report", type=Path)
args = parser.parse_args()
args.cache.mkdir(parents=True, exist_ok=True)
rows = [line.split("\t") for line in (here / "public.tsv").read_text().splitlines()]
quick = [row for row in rows if row[0] == "quick"]
if (len(rows) != 1000 or len({r[2] for r in rows}) != 1000 or
        Counter(r[3] for r in quick) != {f".{e}": 3 for e in "pdf docx xlsx pptx md html txt csv".split()}):
    raise SystemExit("Incomplete or duplicate corpus")
selection = rows if args.full else quick
extensions = {r[3] for r in quick}
office = {r[2] for r in rows if r[3] in (".docx", ".xlsx", ".pptx")}
layout = {}
for line in (here / "public-office.tsv").read_text().splitlines():
    digest, pages, images, tables, blocks, chunks, warnings = line.split("\t")
    if digest in layout:
        raise SystemExit(f"Duplicate Office baseline for {digest}")
    layout[digest] = (int(pages), int(images), int(tables), int(blocks), int(chunks), warnings)
if layout.keys() != office:
    raise SystemExit("Office baseline and public manifest differ")

def prepare(row):
    tier, expected, digest, suffix, url = row
    if (tier not in ("quick", "full") or not re.fullmatch("[0-9a-f]{64}", digest) or
            not re.fullmatch("[0-9A-F]{64}", expected) or suffix not in extensions or
            urlsplit(url).netloc not in ("raw.githubusercontent.com", "www.rfc-editor.org") or
            not url.startswith("https://") or not url.lower().endswith(suffix)):
        raise ValueError("Invalid manifest entry")
    file = args.cache / (digest + suffix)
    if not file.exists():
        if not args.fetch:
            raise SystemExit(f"Missing {file.name}. Use --fetch to populate the cache.")
        data = subprocess.check_output(["curl", "--fail", "--silent", "--show-error", "--retry", "2",
                                        "--max-time", "40", "--max-filesize", "6000000", "--", url])
        if hashlib.sha256(data).hexdigest() != digest:
            raise SystemExit(f"Source changed for {file.name}")
        with file.open("xb") as target:
            target.write(data)
    if file.stat().st_size > 6000000 or hashlib.sha256(file.read_bytes()).hexdigest() != digest:
        raise SystemExit(f"Corrupt cache entry {file.name}")
    return file

with concurrent.futures.ThreadPoolExecutor(4) as pool:
    inputs = list(pool.map(prepare, selection))
# Stage only the exact manifest set, even when the cache also holds the full corpus.
with tempfile.TemporaryDirectory() as tmp:
    for source in inputs:
        Path(tmp, source.name).write_bytes(source.read_bytes())
    output = subprocess.check_output(["dotnet", "run", "--project", here.parent / "docling-corpus",
                                      "-c", "Release", "--", "--metrics", tmp], text=True, timeout=600)
records = []
differences = []
for line in output.splitlines():
    fields = line.split("\t")
    if fields[0] == "metrics":
        records.append(dict(zip(("ordinal", "us", "allocatedBytes", "pages", "images", "tables", "warnings"),
                                map(int, fields[1:]), strict=True)))
        records[-1]["warningCodes"] = []
    elif fields[0] == "warning":
        if len(fields) != 3 or not records or records[-1]["ordinal"] != int(fields[1]):
            raise SystemExit("Unexpected warning record")
        code = base64.b64decode(fields[2], validate=True).decode("utf-8")
        if not re.fullmatch(r"[a-z0-9-]{1,64}", code):
            raise SystemExit("Invalid compatibility code")
        records[-1]["warningCodes"].append(code)
    elif fields[0] == "peak":
        peak, sampled = map(int, fields[1:])
    elif fields[0].isdigit():
        i, ext, blocks, chunks, digest = fields
        row = selection[len(records)-1]
        if (int(i) != len(records) or records[-1]["ordinal"] != int(i) or
                ext != row[3] or "sha256" in records[-1]):
            raise SystemExit(f"Unexpected conversion at input {i}")
        if digest != row[1]:
            differences.append(f"Input {i} ({row[2]}{ext}) expected {row[1]}, got {digest}")
        records[-1].update(sha256=row[2], extension=ext, blocks=int(blocks), chunks=int(chunks))
if (len(records) != len(selection) or [r.get("sha256") for r in records] != sorted(r[2] for r in selection)):
    raise SystemExit("Missing or reordered results")
if any(r["warnings"] != len(r["warningCodes"]) for r in records):
    raise SystemExit("Incomplete compatibility warnings")
for record in records:
    expected = layout.get(record["sha256"])
    if expected is None:
        continue
    actual = (record["pages"], record["images"], record["tables"], record["blocks"], record["chunks"],
              ",".join(sorted(record["warningCodes"])) or "-")
    if actual != expected:
        differences.append(f"Office input {record['ordinal']} ({record['sha256']}) expected {expected}, got {actual}")
if differences:
    raise SystemExit(f"{len(differences)} unexpected corpus outputs\n" + "\n".join(differences))
warnings = Counter(code for r in records for code in r["warningCodes"])
if args.report:
    args.report.write_text(json.dumps(dict(processPeakBytes=peak or None, sampledMaxBytes=sampled,
                                          warningCounts=warnings, conversions=records), indent=2)+"\n")
print(f"{sum(bool(r['warnings']) for r in records)} inputs with compatibility warnings", dict(warnings))
print(f"{len(records)} verified inputs, median conversion {statistics.median(r['us'] for r in records)/1000:.2f} ms, "
      f"max sampled RSS {sampled/1048576:.1f} MiB")
