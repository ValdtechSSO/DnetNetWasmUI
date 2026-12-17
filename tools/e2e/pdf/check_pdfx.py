#!/usr/bin/env python3
"""Check an unchanged PDF/X-4 file with Kura and prove the check catches missing XMP."""
from hashlib import sha256
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile


def check(path, expected):
    digest = sha256(path.read_bytes()).hexdigest()
    result = subprocess.run([os.environ["DNET_KURA"], "--check", "--level", "x4", str(path)],
                            capture_output=True, text=True, timeout=120)
    if result.returncode not in (0, 1):
        raise RuntimeError(result.stderr or result.stdout)
    report = json.loads(result.stdout)
    if (report["mode"] != "check" or report["level"] != "x4" or report["ok"] is not True
            or report["compliant"] is not expected or result.returncode != int(not expected)
            or (report["findings"] == 0) != expected or sha256(path.read_bytes()).hexdigest() != digest):
        raise RuntimeError(report)
    if not expected and not any(i["code"] == "XMP_NONCONFORMING" and "RenditionClass" in i["detail"]
                                for i in report["issues"]):
        raise RuntimeError(report)
    report.update(file=path.name, sha256=digest)
    return report


source = Path(sys.argv[1])
passed = check(source, True)
with tempfile.TemporaryDirectory() as directory:
    damaged = Path(directory) / ("missing-rendition-" + source.name)
    original = source.read_bytes()
    marker = b"xmpMM:RenditionClass="
    if original.count(marker) != 1:
        raise RuntimeError("The test expects a single uncompressed XMP rendition attribute.")
    damaged.write_bytes(original.replace(marker, b"xmpMM:AbsentProperty="))
    rejected = check(damaged, False)
print(json.dumps({"accepted": passed, "negative_control": rejected}, ensure_ascii=False))
if output := os.environ.get("DNET_PDFX_REPORT_DIR"):
    folder = Path(output)
    if not folder.is_absolute():
        raise ValueError("DNET_PDFX_REPORT_DIR must be absolute")
    folder.mkdir(parents=True, exist_ok=True)
    (folder / source.name).write_bytes(original)
    (folder / (source.name + ".json")).write_text(json.dumps(
        {"accepted": passed, "negative_control": rejected}, indent=2) + "\n", encoding="utf-8")
