"""Join independent reports for the current PDF sources. Never infer a desktop pass."""
import argparse
import json
import math
import subprocess
import sys
import tempfile
from pathlib import Path

from check_strategic import ROOT, SAMPLES, digest, mae_limit, source_id


def require(condition, detail):
    if not condition:
        raise ValueError(f"Invalid PDF evidence: {detail}")


def load(path):
    return json.loads(path.read_text(encoding="utf-8"))


def corpus(folder, source, windows=False):
    manifest = folder / "manifest.json"
    data = load(manifest)
    require(data["source"] == source, "different source revision")
    if windows:
        require(data["system"] == "Windows", "native Windows report required")
    require(all(data.get(key) for key in ("system", "machine", "qpdf", "pdfium", "poppler", "pypdf")), "engine versions")
    docs = data["documents"]
    require(docs.keys() == SAMPLES.keys(), "incomplete corpus")
    for name, (count, _) in SAMPLES.items():
        doc = docs[name]
        require(doc["sha256"] == digest(folder / f"{name}.pdf"), f"{name} digest")
        require(len(doc["pages"]) == count, f"{name} page count")
        for page in doc["pages"]:
            require(set(page) == {"72", "144"}, "resolution coverage")
            for dpi, raster in page.items():
                scale = int(dpi)//72
                size = (400, 500) if name in ("shared", "original") else (595, 842)
                require(raster["size"] == [x*scale for x in size], f"{name} dimensions")
                ink = raster["ink"]
                require(len(ink) == 2 and min(ink) > 40 and max(ink) < min(ink)*3, f"{name} ink")
                require(0 <= raster["mae"] < mae_limit(name, scale), f"{name} raster difference")
    if proof := data["ua2"]:
        require(proof["standard"] == "ua2" and proof["Passed"] is True and proof["Engine"].startswith("veraPDF ")
                and proof["Sha256"].lower() == docs["accessible"]["sha256"]
                and proof["InternalFindings"] == proof["ExternalIssues"] == [], "PDF/UA-2 validation")
    return dict(system=data["system"], manifest=digest(manifest), ua2=data["ua2"])


def forms(path, source, system):
    report = load(path)
    require(report["system"] == system and report["source"] == source, "forms platform or sources")
    expected = {(sample + ".pdf", dpi) for sample in ("interactive", "embedded", "clipped", "clipped-unicode")
                for dpi in ((72, 96, 120, 144, 216) if sample.startswith("clipped") else (72, 144))}
    rows = report["comparisons"]
    require(len(rows) == len(expected) and {(r["sample"], r["dpi"]) for r in rows} == expected, "forms coverage")
    for row in rows:
        error = row["default_mae"]
        require(row["poppler_exact"] is True and row["lcd_mae"] == 0 and math.isfinite(error) and
                0 <= error < 2 and (not row["sample"].startswith("clipped") or error == 0), "forms metrics")
    return digest(path)


def collect(portable, windows=None, pro_save=None):
    source = source_id()
    host = corpus(portable, source)
    host["forms"] = forms(portable.parent / "forms.json", source, host["system"])
    evidence = dict(source=source, portable=host)
    pending = []
    if not host["ua2"]:
        pending.append("veraPDF UA-2")
    if windows:
        native = corpus(windows, source, windows=True)
        native["forms"] = forms(windows.parent / "pdf-windows.json", source, "Windows")
        evidence["windows"] = native
    else:
        pending.append("Windows")
    if pro_save:
        # Re-run the existing desktop verifier on the actual PDF, including the
        # event, field and independent visual checks. A JSON assertion alone is insufficient.
        with tempfile.TemporaryDirectory() as work:
            report = Path(work) / "pro.json"
            subprocess.run([sys.executable, ROOT / "tools/e2e/pdf/check_forms.py",
                            pro_save.resolve(), "--pro-win", "--report", report], cwd=ROOT, check=True)
            result = load(report)
            require(result["source"] == source and result["save_sha256"] == digest(pro_save), "Acrobat save")
            evidence["acrobat"] = result
    else:
        pending.append("Acrobat Pro on Windows")
    evidence["pending"] = pending
    return evidence


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("portable", type=Path, help="strategic directory next to forms.json")
    parser.add_argument("--windows", type=Path, help="Windows strategic directory next to pdf-windows.json")
    parser.add_argument("--pro-save", type=Path, help="original approved PDF saved in Acrobat Pro on Windows")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--require-all", action="store_true")
    args = parser.parse_args()
    result = collect(args.portable, args.windows, args.pro_save)
    args.output.write_text(json.dumps(result, indent=2), encoding="utf-8")
    print("Pending checks:", ", ".join(result["pending"]) or "none")
    if args.require_all and result["pending"]:
        sys.exit(1)
