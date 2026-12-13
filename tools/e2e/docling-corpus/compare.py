"""Offline, opt-in differential run. Only pass trusted public fixtures."""
import argparse
import collections
import hashlib
import importlib.metadata
import pathlib
import re
import unicodedata

parser = argparse.ArgumentParser()
parser.add_argument("cache", type=pathlib.Path)
parser.add_argument("roots", nargs="*", type=pathlib.Path)
parser.add_argument("--candidate", type=pathlib.Path)
args = parser.parse_args()
args.cache.mkdir(parents=True, exist_ok=True)
if not args.candidate:
    from docling.document_converter import DocumentConverter, NativePdfFormatOption
    from docling.datamodel.base_models import InputFormat
    converter = DocumentConverter(format_options={InputFormat.PDF: NativePdfFormatOption()})
    print("docling", importlib.metadata.version("docling"))
    failures = 0
    count = 0
    for root in args.roots:
        for path in sorted(root.rglob("*")):
            if path.suffix.lower() not in {".pdf", ".md", ".html", ".csv", ".docx", ".pptx", ".xlsx"} or path.name.endswith(".expected.md"):
                continue
            key = hashlib.sha256(path.read_bytes()).hexdigest().upper() + path.suffix.lower()
            try:
                doc = converter.convert(path).document
                (args.cache / key).write_text(doc.export_to_markdown(), encoding="utf-8")
                count += 1
            except Exception as error:
                print(path, type(error).__name__)
                failures += 1
    print(count, "converted,", failures, "failed")
    raise SystemExit(int(failures > 0 or count == 0))

def words(text):
    return collections.Counter(re.findall(r"\w+", unicodedata.normalize("NFC", text).casefold()))

exact = total = common = expected = actual = missing = 0
scores = []
formats = collections.defaultdict(collections.Counter)
for path in sorted(args.cache.glob("*.*")):
    target = args.candidate / path.name
    if not target.is_file():
        missing += 1
        continue
    a, b = (p.read_text(encoding="utf-8").strip() for p in (path, target))
    x, y = words(a), words(b)
    matches = (x & y).total()
    scores.append((2 * matches / (x.total() + y.total()) if x or y else 1, path.name))
    formats[path.suffix].update(files=1, exact=int(a == b), common=matches, expected=x.total(), actual=y.total())
    expected += x.total()
    actual += y.total()
    common += matches
    exact += int(a == b)
    total += 1
for ext, values in sorted(formats.items()):
    print(ext, values["files"], "exact", values["exact"],
          "precision", round(values["common"]/max(1, values["actual"]), 4),
          "recall", round(values["common"]/max(1, values["expected"]), 4))
for score, name in sorted(scores)[:10]:
    print(f"{score:.3f}", name)
print(f"{total} compared, {missing} missing, {exact} exact")
print(f"Word multiset precision {common/max(actual,1):.4f}, recall {common/max(expected,1):.4f}")
raise SystemExit(int(missing > 0 or total == 0))
