"""Negative controls run on copies of the just-generated local evidence."""
import json
import shutil
import sys
import tempfile
from pathlib import Path

from release_evidence import collect, load


def rejected(action, message):
    try:
        action()
    except ValueError as error:
        if message in str(error):
            return
        raise
    raise RuntimeError(f"Incorrectly accepted {message}")


def test(source, work):
    folder = work / "strategic"
    shutil.copytree(source, folder)
    forms = work / "forms.json"
    shutil.copyfile(source.parent / "forms.json", forms)
    result = collect(folder)
    if not {"Windows", "Acrobat Pro on Windows"}.issubset(result["pending"]):
        raise RuntimeError("Missing desktop evidence counted as successful")
    if result["portable"]["system"] != "Windows":
        rejected(lambda: collect(folder, folder), "native Windows")
    manifest = folder / "manifest.json"
    for reason, mutate in (
        ("different source", lambda d: d.update(source="old")),
        ("incomplete corpus", lambda d: d["documents"].pop("invoice")),
        ("raster difference", lambda d: d["documents"]["shared"]["pages"][0]["72"].update(mae=42)),
        ("resolution coverage", lambda d: d["documents"]["report"]["pages"][0].pop("144")),
    ):
        data = load(source / "manifest.json")
        mutate(data)
        manifest.write_text(json.dumps(data), encoding="utf-8")
        rejected(lambda: collect(folder), reason)
    shutil.copyfile(source / "manifest.json", manifest)
    data = load(forms)
    data["comparisons"].pop()
    forms.write_text(json.dumps(data), encoding="utf-8")
    rejected(lambda: collect(folder), "forms coverage")
    shutil.copyfile(source.parent / "forms.json", forms)
    with (folder / "shared.pdf").open("ab") as output:
        output.write(b"changed")
    rejected(lambda: collect(folder), "shared digest")
    print("Release evidence negative controls passed.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as work:
        test(Path(sys.argv[1]), Path(work))
