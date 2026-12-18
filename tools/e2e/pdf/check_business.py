"""Verify the source and compact copies independently of Dnet's parser."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import pypdfium2 as pdfium

source, results, compact = map(Path, sys.argv[1:])
report = json.loads((results / "business.json").read_text())
assert len(report) == 7
compared = 0
for item in report:
    name = item["name"] + ".pdf"
    assert not item["error"] and hashlib.sha256((source / name).read_bytes()).hexdigest() == item["sha256"]
    with pdfium.PdfDocument(source / name) as original:
        assert len(original) == item["pages"]
        if item["mode"] == "protected":
            assert not (compact / name).exists()
            continue
        subprocess.run(["qpdf", "--check", compact / name], check=True)
        with pdfium.PdfDocument(compact / name) as copy:
            assert len(copy) == len(original)
            for i in range(len(original)):
                left, right = original[i], copy[i]
                assert left.get_size() == right.get_size(), (name, i)
                scale = 256 / max(left.get_size())
                a, b = [p.render(scale=scale, draw_annots=True).to_pil().convert("RGB") for p in (left, right)]
                assert a.size == b.size and a.tobytes() == b.tobytes(), (name, i)
                left.close()
                right.close()
                compared += 1
assert compared == 239
print(f"Business documents checked by PDFium, {compared} matching thumbnails after compaction")
