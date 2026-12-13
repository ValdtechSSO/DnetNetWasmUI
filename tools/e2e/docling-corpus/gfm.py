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


# The base chapters show the output *without* the extension they introduce
# later. Keep the literal comparison intact and independently pin the HTML
# with both extensions on. Regenerate from cmarkgfm, never from Docling.
extension_sha256 = {
    "140": "23fd088ec95d5d1c042afb4341991c914103f416f7b8dce6400463ae5aa4cad7",
    "141": "4d30882b0ca6220e7eddcd6e8780dc159e6c3938f0ef7c19e2b01bdef9b9f240",
    "142": "ad5c1f983c75b3a5a1f9e2fe3bbba52b12c0b3a0ab848499bf33f23cc4663b0b",
    "145": "c6414d9039a2ec4a7ebbd4e2fb90fa522ea79b89ac9741dda391a625c62fdc4f",
    "147": "5a726ac8392867ad8d86a56114a62f76ed3b0b93f33d68b2b8b774e0a8e93095",
    "617": "5d75dfc6bbc3b6e89bc51105b3dce0ad33a489385c0e9d6aed8e29e0136b9414",
    "620": "6e424370fafc3bdbad0cb5b54ca32a6d9c8c37619950835747a785fd42caf4d4",
    "621": "f68edffb84bc5c07a0b6dc49adc249e2b0e2bc0ee9f7105a062780ce6aa3ff8d",
}


def verify_reference(number, source, profile, expected):
    from cmarkgfm.cmark import Options, markdown_to_html_with_extensions

    def render(extensions):
        return normalize(markdown_to_html_with_extensions(
            source.decode(), options=Options.CMARK_OPT_UNSAFE, extensions=extensions))

    base = render(["autolink"] if profile == "html" else ["tagfilter"])
    extended = render(["tagfilter", "autolink"])
    digest = hashlib.sha256(extended.encode()).hexdigest()
    if base != expected or digest != extension_sha256[number]:
        raise SystemExit(f"cmark-gfm reference changed for {number}, extended SHA-256 {digest}")


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("spec", type=Path, help="Local HTML copy of https://github.github.com/gfm/")
parser.add_argument("--require-all", action="store_true", help="Fail on a mismatch in the section profile")
parser.add_argument("--official", action="store_true", help="Require the pinned 677-example GFM suite and reject regressions in all profiles")
parser.add_argument("--verify-cmark", action="store_true", help="Compare every example with the cmarkgfm preset and recheck extension results (implies --official)")
args = parser.parse_args()
if args.verify_cmark:
    args.official = True
data = args.spec.read_bytes()
digest = hashlib.sha256(data).hexdigest()
print("Spec SHA-256", digest)
if args.official and digest != "b153d814fdfc8624bb6da7449162c1cd707a637f7d1c1b636eb44b9cf63fa220":
    raise SystemExit("Unrecognized GFM snapshot. Review the examples before updating the baseline.")
page = BeautifulSoup(data.decode("utf-8"), "html.parser")
cases = {}
mismatches = {"safe": [], "trusted": [], "section": []}
counts = Counter()
extension_failures = []
cmark_expected = {}
cmark_failures = []
# SHA-256 of concatenated per-fragment SHA-256 digests in spec order.
# cmarkgfm 2025.10.22, github_flavored_markdown_to_html with raw HTML.
preset_hash = hashlib.sha256()
preset_reference = "1e17179f249d61a2125639e3e137df97d065a7894ca2302a28063efb07f5cc31"
if args.verify_cmark:
    from cmarkgfm import github_flavored_markdown_to_html
    from cmarkgfm.cmark import Options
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
            if args.verify_cmark:
                cmark_expected[number] = normalize(github_flavored_markdown_to_html(
                    source.decode(), options=Options.CMARK_OPT_UNSAFE))
            if args.verify_cmark and number in extension_sha256:
                verify_reference(number, source, profile, cases[number])
            print(number, profile, base64.b64encode(source).decode(), sep="\t", file=rows)
    if not cases:
        raise ValueError("No spec examples found")
    subprocess.run(["dotnet", "run", "--project", str(Path(__file__).resolve().parent),
                    "-c", "Release", "--", "--gfm", str(inputs), str(results)], check=True)
    total = len(cases)
    for row in results.read_text(encoding="utf-8").splitlines():
        number, *outputs = row.split("\t")
        expected = cases.pop(number)
        if len(outputs) != len(mismatches)+1:
            raise ValueError("Missing output for example " + number)
        preset = normalize(base64.b64decode(outputs.pop(), validate=True).decode())
        preset_hash.update(hashlib.sha256(preset.encode()).digest())
        if args.verify_cmark and preset != cmark_expected[number]:
            cmark_failures.append(number)
        for profile, encoded in zip(mismatches, outputs):
            actual = normalize(base64.b64decode(encoded, validate=True).decode())
            if actual != expected:
                mismatches[profile].append(number)
            if args.official and profile == "trusted" and number in extension_sha256:
                if hashlib.sha256(actual.encode()).hexdigest() != extension_sha256[number]:
                    extension_failures.append(number)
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
if args.official:
    size = len(extension_sha256)
    print("Both extensions vs cmark-gfm", f"{size-len(extension_failures)}/{size}",
          "mismatches", ",".join(extension_failures) or "none")
    if total != 677 or not set(mismatches["safe"]) <= safe_baseline:
        raise SystemExit("GFM conversion regression")
    if extension_failures or set(mismatches["trusted"]) != extension_sha256.keys():
        raise SystemExit("Unexpected trusted HTML with extensions enabled")
if args.verify_cmark:
    print("cmark-gfm preset", f"{total-len(cmark_failures)}/{total}", "mismatches", ",".join(cmark_failures) or "none")
    if cmark_failures:
        raise SystemExit("cmark-gfm preset regression")
if args.official and preset_hash.hexdigest() != preset_reference:
    raise SystemExit("cmark-gfm preset digest changed. Use --verify-cmark to locate the examples.")
if (args.require_all or args.official) and mismatches["section"]:
    raise SystemExit(1)
