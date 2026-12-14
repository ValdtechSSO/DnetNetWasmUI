"""Re-audit DnetImageLab CSVs and pair Photon timings by function, browser, input and metric."""
import csv
import json
from pathlib import Path
from statistics import median
import subprocess
import sys
from analyze import classify

VARIANTS = ("npm", "control", "simd")
BATCHES = ("chromium-10", "webkit-10", "chromium-10-other", "webkit-10-other")
WASM = "reference/photon_rs_bg.wasm"
RUST = "Rust ms/call"
NET = "C# ms/call"


def check_environment(root, modules, batch):
    previous = None
    for v in VARIANTS:
        meta = json.loads((root / v / f"{batch}.json").read_text())
        hashes = meta["hashes"]
        if hashes.pop(WASM) != modules[v]["sha256"] or hashes["browser/DnetImageLab.wasm"] != modules["net"]["sha256"]:
            raise ValueError(f"{v}/{batch}: wrong Wasm module")
        if meta["name"] != batch.split("-")[0] or ("fixture" in meta) != batch.endswith("-other"):
            raise ValueError(f"{v}/{batch}: wrong browser or input")
        env = (hashes, *(meta[k] for k in ("name", "version", "arch", "os", "cpu", "runs")), meta.get("fixture"))
        if previous is not None and previous != env:
            raise ValueError(f"{v}/{batch}: machine, browser, assets or fixture changed")
        previous = env


def compare(rows):
    # Use one common cohort. Do not divide two aggregate scores with different denominators.
    def effect(engine):
        times = [float(r[engine]) for r in rows]
        return 100 * (times[2] / times[1] - 1) if times[1] and times[2] else None

    paired = all(r["Eligible Rust/C#"] for r in rows)
    # This second cohort uses only Rust to set the time floor, regardless of C# speed or batching.
    stable = all(r["Parity"] == "exact" and r["Function"] not in ("run", "to_image_data")
                 and r[RUST] and float(r[RUST]) >= 5 for r in rows)
    if not (paired or stable):
        return paired, stable, None, None
    return paired, stable, effect(RUST), effect(NET)


def summarize(pairs):
    def med(values):
        values = [v for v in values if v is not None]
        return median(values) if values else None

    result = {}
    for i, key in enumerate(("common", "rust_5ms_per_call")):
        selected = [(rows, stats) for rows, stats in pairs if stats[i]]
        result[key] = {
            "n": len(selected),
            "rust_time_change_pct": med(stats[2] for _, stats in selected),
            "csharp_time_change_pct": med(stats[3] for _, stats in selected),
        }
        if i == 0:
            result[key]["rust_over_csharp"] = {
                v: med(float(rows[j]["Eligible Rust/C#"]) for rows, _ in selected)
                for j, v in enumerate(VARIANTS)
            }
    return result


def direct(root, batch, names, modules):
    pair = json.loads((root / f"{batch}-rust-pair.json").read_text())
    meta = json.loads((root / "control" / f"{batch}.json").read_text())
    if (pair["batch"] != batch or pair["version"] != meta["version"] or
            pair["input"] != meta.get("fixture", meta["hashes"]["dolomitas.jpg"]) or
            any(pair[v] != modules[v]["sha256"] for v in ("control", "simd"))):
        raise ValueError(f"{batch}: unexpected Rust pair configuration")
    if len(pair["rows"]) != 142 or {r["id"] for r in pair["rows"]} != names:
        raise ValueError(f"{batch}: unexpected Rust-only catalogue")
    result = {}
    for r in pair["rows"]:
        calls = r["calls"]
        if not 1 <= calls <= 64 or len(r["samples"]) != 10 or any(len(s) != 2 for s in r["samples"]):
            raise ValueError(f"{batch}: incomplete Rust pair for {r['id']}")
        for metric in ("total", "kernel"):
            times = [median(s[i][metric] for s in r["samples"]) for i in range(2)]
            # The normal scorer names the first and second slots 'rust' and 'net'.
            verdict, ratio = classify(r["id"], "exact", times, calls)
            label = {"rust": "control", "net": "simd"}.get(verdict, verdict)
            result[metric, r["id"]] = [calls, *(t / calls / 1e6 for t in times), label,
                                        100 * (1 / ratio - 1) if ratio else None]
    return result


def direct_summary(rows):
    ranked = [r for r in rows if r[-1] is not None]
    changes = [r[-1] for r in ranked]
    long = [r[-1] for r in ranked if min(r[1], r[2]) >= 5]
    return dict(n=len(changes), **{v: sum(r[3] == v for r in ranked) for v in ("simd", "control", "close")},
                rust_time_change_pct=median(changes) if changes else None,
                long_n=len(long), long_change_pct=median(long) if long else None)


def main(root):
    modules = json.loads((root / "modules.json").read_text())
    if len({modules[v]["sha256"] for v in VARIANTS}) != 3:
        raise ValueError("Duplicate Rust binaries")
    for v in (*VARIANTS, "net"):
        if (modules[v]["vector_instructions"] > 0) != (v in ("simd", "net")):
            raise ValueError(f"Incorrect SIMD configuration for {v}")
    data = {}
    for v in VARIANTS:
        folder = root / v
        subprocess.run([sys.executable, Path(__file__).with_name("analyze.py"), folder], check=True)
        with (folder / "functions.csv").open(newline="") as src:
            data[v] = {(r["Batch"], r["Metric"], r["Function"]): r for r in csv.DictReader(src)}
        if data[v].keys() != data["npm"].keys() or len(data[v]) != len(BATCHES) * 148 * 2:
            raise ValueError(f"{v}: incomplete or inconsistent catalogue")
    report = {}
    with (root / "paired.csv").open("w", newline="") as out:
        writer = csv.writer(out)
        fields = (RUST, NET, "Parity", "Outcome", "Calls/round")
        writer.writerow(["Batch", "Metric", "Function", *[v + " " + f for v in VARIANTS for f in fields],
                         "Common", "Rust >=5ms/call", "Rust SIMD change %", "C# control drift %"])
        for batch in BATCHES:
            check_environment(root, modules, batch)
            report[batch] = {}
            for metric in ("total", "kernel"):
                pairs = []
                for key in sorted(k for k in data["npm"] if k[:2] == (batch, metric)):
                    rows = [data[v][key] for v in VARIANTS]
                    stats = compare(rows)
                    pairs.append((rows, stats))
                    writer.writerow([*key, *(r[f] for r in rows for f in fields), *stats])
                report[batch][metric] = summarize(pairs)
                print(batch, metric, report[batch][metric])
    (root / "paired.json").write_text(json.dumps(report, indent=2) + "\n")
    if any(root.glob("*-rust-pair.json")):
        results = {}
        with (root / "direct.csv").open("w", newline="") as out:
            writer = csv.writer(out)
            writer.writerow(["Batch", "Metric", "Function", "Calls/round", "Control ms", "SIMD ms",
                             "Faster", "SIMD change %"])
            for batch in BATCHES:
                names = {name for (b, metric, name), r in data["control"].items()
                         if b == batch and metric == "total" and r["Outcome"] not in ("scope", "parity")}
                rows = direct(root, batch, names, modules)
                for key, row in rows.items():
                    writer.writerow([batch, *key, *row])
                results[batch] = {m: direct_summary([r for (metric, _), r in rows.items() if metric == m])
                                  for m in ("total", "kernel")}
                print(batch, "direct", results[batch])
        (root / "direct.json").write_text(json.dumps(results, indent=2) + "\n")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
