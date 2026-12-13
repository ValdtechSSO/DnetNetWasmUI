"""Audit raw DnetImageLab exports with the Python standard library, independently of the JS scorer."""
import collections
import csv
import hashlib
import json
import math
from pathlib import Path
import statistics
import sys

ROOT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("artifacts/image/review")
METRICS = {"total": "Total", "kernel": "Operation"}
ENGINES = ("Rust", "NetWasm")
OUTCOMES = ("rust", "net", "close", "scope", "parity", "resolution", "missing")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def classify(name, status, times, calls):
    if status != "exact":
        return "parity", None
    if name in ("run", "to_image_data"):
        return "scope", None
    if None in times:
        return "missing", None
    rust, net = times
    if min(times) < 5_000_000:
        return "resolution", None
    gap = abs(rust - net)
    if gap <= 100_000 * calls or gap * 20 <= min(times):
        return "close", rust / net
    return ("rust" if rust < net else "net"), rust / net


def audit_function(name, rows, runs):
    pair = {}
    calls = int(rows[0]["Calls"])
    status = rows[0]["Status"]
    require(1 <= calls <= 64 and status != "error", (name, status, calls))
    for row in rows:
        key = (row["Engine"], int(row["Round"]))
        require(key not in pair, (name, "duplicate", key))
        require(int(row["Calls"]) == calls and row["Status"] == status, (name, "inconsistent block"))
        require(not row["Error"], (name, row["Error"]))
        pair[key] = row
    require(set(pair) == {(e, r) for e in ENGINES for r in range(1, runs + 1)}, (name, "incomplete"))
    if "Wasm before warmup (bytes)" in rows[0]:
        for engine in ENGINES:
            previous = 0
            before, warm = None, None
            for r in range(1, runs + 1):
                row = pair[engine, r]
                require(row["Context"] in ("page", "worker"), (name, "context"))
                fields = [row[f"Wasm {stage} (bytes)"] for stage in ("before warmup", "after warmup", "after block")]
                if engine == "Rust" and status == "trap":
                    require(not any(fields), (name, "unexpected Rust sample"))
                    continue
                start, ready, end = map(int, fields)
                require(0 < start <= ready <= end and end >= previous, (name, engine, r, "memory order"))
                require(all(size % 65536 == 0 for size in (start, ready, end)), (name, "Wasm pages"))
                require(r == 1 or (start, ready) == (before, warm), (name, "warm-up changed"))
                before, warm, previous = start, ready, end
    checks = collections.Counter()
    for r in range(1, runs + 1):
        a, b = [pair[e, r] for e in ENGINES]
        first = "net only" if status == "trap" else "rust" if r % 2 else "net"
        require(a["First engine"] == b["First engine"] == first, (name, "order", r))
        require(a["Round checks"] == b["Round checks"], (name, "parity disagrees", r))
        counts = json.loads(a["Round checks"])
        require(sum(counts.values()) == calls and all(n > 0 for n in counts.values()), (name, "unchecked call", r))
        checks.update(counts)
        for row in (a, b):
            for field in METRICS.values():
                block = row[field + " block (ns)"]
                absent = row is a and (status == "trap" or (name == "selective_greyscale" and field == "Total"))
                require(bool(block) != absent, (name, r, row["Engine"], field))
                if block:
                    require(int(block) >= 0, (name, "negative time"))
                    per_call = float(row[field + " (ms/call)"])
                    require(abs(per_call - int(block) / calls / 1e6) < 5.01e-10, (name, "normalization"))
            if row["Total block (ns)"]:
                require(int(row["Total block (ns)"]) >= int(row["Operation block (ns)"]), (name, "clock order"))
    observed = "mismatch" if checks["mismatch"] else "ties" if checks["ties"] else next(iter(checks))
    require(observed == status and set(checks) <= {"exact", status}, (name, checks, status))
    require(status not in ("mismatch", "error"), (name, status, rows[0]["First failure"]))
    return calls, status, checks


def audit(path, detail):
    meta = json.loads(path.with_suffix(".json").read_text())
    require(not meta["errors"] and meta["runs"] == 10, path)
    if "fixture" in meta:
        require(digest(ROOT / "rgba.png") == meta["fixture"], "fixture changed")
    by_name = collections.defaultdict(list)
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            by_name[row["Function"]].append(row)
    require(len(by_name) == 148, (path, "expected 148 functions"))
    counts, checks = collections.Counter(), collections.Counter()
    outcomes = {key: collections.Counter() for key in METRICS}
    ratios = {key: [] for key in METRICS}
    stable = {key: {} for key in METRICS}
    for name, rows in sorted(by_name.items()):
        calls, status, verified = audit_function(name, rows, meta["runs"])
        counts[status] += 1
        checks.update(verified)
        for key, field in METRICS.items():
            samples = [[int(row[field + " block (ns)"]) for row in rows
                        if row["Engine"] == engine and row[field + " block (ns)"]] for engine in ENGINES]
            medians = [statistics.median(s) if len(s) == meta["runs"] else None for s in samples]
            outcome, ratio = classify(name, status, medians, calls)
            require(all(r[field + " verdict"] == outcome for r in rows), (name, key, outcome))
            outcomes[key][outcome] += 1
            if ratio is not None:
                ratios[key].append(ratio)
                if min(medians) >= 5_000_000 * calls:
                    stable[key][name] = ratio
            detail.writerow([path.stem, name, key, status, calls, sum(verified.values()),
                             *[x / (calls * 1e6) if x is not None else "" for x in medians], outcome, ratio])
    result = {"functions": counts, "checks": checks}
    for key in METRICS:
        metrics = {outcome: outcomes[key][outcome] for outcome in OUTCOMES}
        metrics["n"] = len(ratios[key])
        metrics["ratio"] = statistics.median(ratios[key]) if ratios[key] else None
        for field, value in metrics.items():
            actual = meta[key + "Scores"][field]
            require(actual == value or (isinstance(value, float) and math.isclose(actual, value)), (path, key, field))
        metrics["per_call_5ms"] = stable[key]
        result[key] = metrics
        print(path.stem, key, metrics["n"], "eligible", outcomes[key], "ratio", metrics["ratio"])
    print(path.stem, counts, checks)
    return result, set(by_name), meta["hashes"]


def main():
    report = {}
    names = hashes = None
    with (ROOT / "functions.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["Batch", "Function", "Metric", "Parity", "Calls/round", "Checks", "Rust ms/call",
                         "C# ms/call", "Outcome", "Eligible Rust/C#"])
        for path in sorted(ROOT.glob("*-10*.csv")):
            item, functions, responses = audit(path, writer)
            report[path.stem] = item
            require(names is None or names == functions, "Different catalogues")
            require(hashes is None or hashes == responses, "Different served assets")
            names, hashes = functions, responses
    require(bool(report), "No CSV files")
    (ROOT / "results.json").write_text(json.dumps(report, indent=2) + "\n")
    for suffix in ("-10", "-10-other"):
        pair = [report[b + suffix]["total"]["per_call_5ms"] for b in ("chromium", "webkit") if b + suffix in report]
        if len(pair) == 2:
            common = set(pair[0]) & set(pair[1])
            print(suffix, len(common), "common functions at least 5 ms/call",
                  [statistics.median(p[k] for k in common) for p in pair] if common else [])


if __name__ == "__main__":
    main()
