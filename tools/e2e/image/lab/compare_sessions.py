"""Compare two audited DnetImageLab directories on identical sets of functions."""
import csv
import json
from pathlib import Path
from statistics import median
import sys


def load(root, batch):
    with (root / "functions.csv").open(newline="") as src:
        rows = {r["Function"]: r for r in csv.DictReader(src) if r["Batch"] == batch and r["Metric"] == "total"}
    if len(rows) != 148:
        raise ValueError(f"{root}/{batch}: expected 148 audited functions")
    meta = json.loads((root / (batch + ".json")).read_text())
    return meta, rows


def compare(before, after, suffix, writer):
    sets = []
    for browser in ("chromium", "webkit"):
        batch = browser + suffix
        old, a = load(before, batch)
        new, b = load(after, batch)
        for key in ("name", "version", "arch", "os", "cpu", "runs", "fixture"):
            if old.get(key) != new.get(key):
                raise ValueError(f"{batch}: {key} changed")
        for path in ("dolomitas.jpg", "compare.mjs", "benchmark.mjs", "measure.mjs", "operations.mjs",
                     "canvas.mjs", "verification.mjs", "reference/photon_rs.js", "reference/photon_rs_bg.wasm"):
            if old["hashes"][path] != new["hashes"][path]:
                raise ValueError(f"{batch}: {path} changed")
        if a.keys() != b.keys():
            raise ValueError(f"{batch}: different catalogues")
        for name in sorted(a):
            first, last = a[name], b[name]
            writer.writerow([batch, name, first["Outcome"], last["Outcome"],
                             first["C# ms/call"], last["C# ms/call"], first["Rust ms/call"], last["Rust ms/call"]])
        sets.extend((a, b))

    # Intersect across both browsers AND both sessions. Keep close results.
    names = {name for name in sets[0] if all(rows[name]["Eligible Rust/C#"] for rows in sets)}
    strict = {name for name in names if all(float(rows[name][metric]) >= 5
              for rows in sets for metric in ("Rust ms/call", "C# ms/call"))}
    for mode, keys in [("block", names), ("per call", strict)]:
        if not keys:
            continue
        ratios = [median(float(rows[k]["Eligible Rust/C#"]) for k in keys) for rows in sets]
        print(suffix, mode, len(keys), "Chromium before/after, WebKit before/after",
              *(f"{r:.3f}" for r in ratios))


if __name__ == "__main__":
    baseline, candidate = map(Path, sys.argv[1:])
    with (candidate / "changes.csv").open("w", newline="") as file:
        output = csv.writer(file)
        output.writerow(["Batch", "Function", "Old outcome", "New outcome", "Old C# ms/call",
                         "New C# ms/call", "Old Rust ms/call", "New Rust ms/call"])
        for suffix in ("-10", "-10-other"):
            compare(baseline, candidate, suffix, output)
