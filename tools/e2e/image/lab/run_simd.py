"""Measure three Photon binaries against one DnetImageLab publish, one browser at a time."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import threading

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[1]))
from serve_static import create_server

WASM = "reference/photon_rs_bg.wasm"
JS = "reference/photon_rs.js"
# Reverse the sequence between browsers and alternate it for the smaller image.
ORDER = {
    "chromium-10": ("control", "simd", "npm"),
    "webkit-10": ("npm", "simd", "control"),
    "chromium-10-other": ("simd", "control", "npm"),
    "webkit-10-other": ("npm", "control", "simd"),
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def describe(path, simd):
    """Count static instructions, not just the module's declared target features."""
    tool = os.environ.get("WASM_TOOLS", "wasm-tools")
    subprocess.run([tool, "validate", path], check=True)
    result = subprocess.run([tool, "validate", "--features=-simd,-relaxed-simd", path],
                            capture_output=True, text=True)
    if bool(result.returncode) != simd or (simd and "simd" not in result.stderr.lower()):
        raise ValueError(f"{path}: unexpected validation result {result.stderr}")
    wat = subprocess.check_output([tool, "print", path])
    count = len(re.findall(rb"^ +(?:i8x16|i16x8|i32x4|i64x2|v128|f32x4|f64x2)\.", wat, re.M))
    if bool(count) != simd:
        raise ValueError(f"{path}: unexpected vector instruction count {count}")
    return {"sha256": sha(path), "bytes": path.stat().st_size, "vector_instructions": count}


def capture(site, report, batch):
    server = create_server(str(site), 0)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    try:
        env = dict(os.environ, IMAGE_BATCH=batch, IMAGE_REPORT=str(report),
                   URL_LAB=f"http://127.0.0.1:{server.server_port}/")
        subprocess.run(["node", HERE / "run.mjs"], env=env, check=True)
    finally:
        server.shutdown()
        thread.join()
        server.server_close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("site", type=Path)
    parser.add_argument("builds", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--resume", action="store_true", help="Keep completed captures after checking their hashes")
    args = parser.parse_args()
    binaries = {"npm": HERE.parent / WASM}
    for v in ("control", "simd"):
        binaries[v] = args.builds / v / Path(WASM).name
        if sha(args.builds / v / Path(JS).name) != sha(args.site / JS):
            raise ValueError(f"{v}: generated JS differs from the original adapter")
    if len(set(map(sha, binaries.values()))) != 3:
        raise ValueError("Expected three different Rust modules")
    if sha(args.site / JS) != sha(HERE.parent / JS):
        raise ValueError("Start from an unmodified lab publish")
    index = (args.site / "index.html").read_text()
    if index.count('data-photon-build="simd"') != 1:
        raise ValueError("Missing SIMD build label in lab publish")
    manifest = {v: describe(path, v == "simd") for v, path in binaries.items()}
    manifest["net"] = describe(args.site / "browser/DnetImageLab.wasm", True)
    args.output.mkdir(parents=True, exist_ok=True)
    stamp = args.output / "modules.json"
    if stamp.exists() and json.loads(stamp.read_text()) != manifest:
        raise ValueError("Different binaries. Use a fresh output directory.")
    stamp.write_text(json.dumps(manifest, indent=2) + "\n")
    os.environ["SERVE_QUIET"] = "1"
    with tempfile.TemporaryDirectory() as temp:
        site = Path(temp) / "lab"
        shutil.copytree(args.site, site)
        for v in binaries:
            report = args.output / v
            report.mkdir(parents=True, exist_ok=args.resume)
            if not (report / "rgba.png").exists():
                subprocess.run(["node", HERE / "fixture.mjs"], env=dict(os.environ, IMAGE_REPORT=str(report)), check=True)
        for batch, variants in ORDER.items():
            for v in variants:
                report = args.output / v
                meta = report / (batch + ".json")
                shutil.copyfile(binaries[v], site / WASM)
                (site / "index.html").write_text(index.replace('data-photon-build="simd"', f'data-photon-build="{v}"'))
                if not (args.resume and meta.exists() and meta.with_suffix(".csv").exists()):
                    print(f"Starting {v} {batch}", flush=True)
                    capture(site, report, batch)
                hashes = json.loads(meta.read_text())["hashes"]
                for key in set(hashes) | {WASM, JS, "browser/DnetImageLab.wasm", "dolomitas.jpg"}:
                    asset = (site / key).resolve()
                    if not asset.is_relative_to(site.resolve()) or hashes.get(key) != sha(asset):
                        raise ValueError(f"{v} {batch}: unexpected {key}")
                if meta.with_suffix(".csv").stat().st_size == 0:
                    raise ValueError(f"{v} {batch}: empty capture")
    subprocess.run([sys.executable, "-B", HERE / "compare_simd.py", args.output], check=True)


if __name__ == "__main__":
    main()
