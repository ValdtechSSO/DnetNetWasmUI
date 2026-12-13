"""Compare local GFM spec examples. The generated fragments are never opened in a browser."""
import argparse
import base64
from collections import Counter
import hashlib
from pathlib import Path
import re
import subprocess
import tempfile

from bs4 import BeautifulSoup


def normalize(fragment):
    # Compare emitted markup with consistent serialization of void tags,
    # quotation marks and newlines between adjacent tags.
    fragment = re.sub(r"<(br|hr|img|input)\b([^>]*?)\s*/>", r"<\1\2>", fragment.strip())
    fragment = re.sub(r">\n+<", "><", fragment)
    return fragment.replace("&#39;", "'").replace("&quot;", '"')


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("spec", type=Path, help="Local HTML copy of https://github.github.com/gfm/")
parser.add_argument("--require-all", action="store_true", help="Fail on a mismatch in the section profile")
args = parser.parse_args()
data = args.spec.read_bytes()
print("Spec SHA-256", hashlib.sha256(data).hexdigest())
page = BeautifulSoup(data.decode("utf-8"), "html.parser")
cases = {}
mismatches = {"safe": [], "trusted": [], "section": []}
counts = Counter()
with tempfile.TemporaryDirectory() as tmp:
    inputs = Path(tmp) / "inputs.tsv"
    results = Path(tmp) / "results.tsv"
    with inputs.open("w", encoding="utf-8") as rows:
        for example in page.select("div.example"):
            md = example.select_one("code.language-markdown")
            html = example.select_one("code.language-html")
            if md is None or html is None:
                raise ValueError("Missing input or expected HTML")
            number = example["id"].split("-")[-1]
            section = example.find_previous(["h2", "h3", "h4"]).get_text(strip=True)
            if number in cases:
                raise ValueError("Duplicate example " + number)
            # The base HTML and autolink chapters illustrate behavior before
            # their respective extensions. All other sections use both.
            profile = "html" if section.endswith("HTML blocks") else (
                "autolink" if section.endswith("Autolinks") else "gfm")
            counts[profile] += 1
            cases[number] = normalize(html.get_text().replace("→", "\t"))
            source = md.get_text().replace("→", "\t").encode()
            print(number, profile, base64.b64encode(source).decode(), sep="\t", file=rows)
    if not cases:
        raise ValueError("No spec examples found")
    subprocess.run(["dotnet", "run", "--project", str(Path(__file__).resolve().parent),
                    "-c", "Release", "--", "--gfm", str(inputs), str(results)], check=True)
    total = len(cases)
    for row in results.read_text(encoding="utf-8").splitlines():
        number, *outputs = row.split("\t")
        expected = cases.pop(number)
        if len(outputs) != len(mismatches):
            raise ValueError("Missing output for example " + number)
        for profile, encoded in zip(mismatches, outputs):
            if normalize(base64.b64decode(encoded, validate=True).decode()) != expected:
                mismatches[profile].append(number)
    if cases:
        raise ValueError("Missing examples")
print("Section profiles", dict(counts))
for name, failures in mismatches.items():
    print(name, f"{total-len(failures)}/{total}", "mismatches", ",".join(failures) or "none")
if args.require_all and mismatches["section"]:
    raise SystemExit(1)
