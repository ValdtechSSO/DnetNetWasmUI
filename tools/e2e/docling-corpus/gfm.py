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
parser.add_argument("--official", action="store_true", help="Require the pinned 677-example GFM suite and reject regressions in all profiles")
args = parser.parse_args()
data = args.spec.read_bytes()
digest = hashlib.sha256(data).hexdigest()
print("Spec SHA-256", digest)
if args.official and digest != "b153d814fdfc8624bb6da7449162c1cd707a637f7d1c1b636eb44b9cf63fa220":
    raise SystemExit("Unrecognized GFM snapshot. Review the examples before updating the baseline.")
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
# Some expected fragments intentionally preserve active HTML. The safe
# exporter escapes it. Fail if a previously matching example regresses.
safe_baseline = set(("118,119,120,121,122,123,124,125,126,127,128,129,130,131,132,133,134,135,136,137,138,139,140,141,142,143,144,145,146,147,148,149,150,151,152,153,154,155,156,157,158,159,160,170,279,280,288,289,317,327,"
                     "354,484,485,486,501,504,509,526,529,533,540,545,581,582,583,584,585,586,587,588,589,590,591,592,593,594,"
                     "595,596,597,598,600,605,607,608,610,617,620,621,636,637,638,639,640,646,648,651,652,653,654,655,657,667,668").split(","))
if args.official and (total != 677 or not set(mismatches["safe"]) <= safe_baseline or
                      not set(mismatches["trusted"]) <= {"140","141","142","145","147","617","620","621"}):
    raise SystemExit("GFM conversion regression")
if (args.require_all or args.official) and mismatches["section"]:
    raise SystemExit(1)
