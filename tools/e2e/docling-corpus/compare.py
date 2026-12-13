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
parser.add_argument("--min-word-f1", type=float, default=0.0, help="Required minimum word multiset F1 for every input")
parser.add_argument("--require-exact", action="store_true", help="Require every trimmed Markdown result to match")
args = parser.parse_args()
if not 0 <= args.min_word_f1 <= 1 or (not args.candidate and (args.min_word_f1 or args.require_exact)):
    parser.error("Use --candidate and a word F1 threshold between 0 and 1")
args.cache.mkdir(parents=True, exist_ok=True)
if not args.candidate:
    from docling.document_converter import DocumentConverter, NativePdfFormatOption
    from docling.datamodel.base_models import InputFormat
    converter = DocumentConverter(format_options={InputFormat.PDF: NativePdfFormatOption()})
    print("docling", importlib.metadata.version("docling"))
    (args.cache / "json").mkdir(exist_ok=True)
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
                (args.cache / "json" / (key + ".json")).write_text(doc.model_dump_json(exclude_none=True), encoding="utf-8")
                count += 1
            except Exception as error:
                print(path, type(error).__name__)
                failures += 1
    print(count, "converted,", failures, "failed")
    raise SystemExit(int(failures > 0 or count == 0))

def words(text):
    return collections.Counter(re.findall(r"\w+", unicodedata.normalize("NFC", text).casefold()))

from docling_core.types.doc import DoclingDocument
from pydantic import ValidationError

exact = total = common = expected = actual = missing = invalid = 0
scores = []
formats = collections.defaultdict(collections.Counter)
for path in sorted(args.cache.glob("*.*")):
    target = args.candidate / path.name
    if not target.is_file():
        missing += 1
        continue
    try:
        DoclingDocument.model_validate_json((args.candidate / "json" / (path.name + ".json")).read_bytes())
    except (ValidationError, FileNotFoundError) as error:
        if invalid < 5:
            print("Invalid JSON", path.name, error.errors()[0]["loc"] if isinstance(error, ValidationError) else "missing")
        invalid += 1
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
print(f"{total} compared, {missing} missing, {invalid} invalid JSON, {exact} exact")
print(f"Word multiset precision {common/max(actual,1):.4f}, recall {common/max(expected,1):.4f}")
below = sum(score < args.min_word_f1 for score, _ in scores)
if below:
    print(f"{below} inputs below minimum word F1 {args.min_word_f1}")
raise SystemExit(int(missing > 0 or invalid > 0 or total == 0 or below > 0 or (args.require_exact and exact != total)))
