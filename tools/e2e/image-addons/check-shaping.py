"""Compare single-direction glyph IDs from run.sh against a local HarfBuzz shared library."""
import ctypes as ct
import ctypes.util
import json
import os
from pathlib import Path

repo = Path(__file__).resolve().parents[3]
output = repo / "artifacts/image-addons"
library = os.environ.get("HARFBUZZ_LIBRARY") or ctypes.util.find_library("harfbuzz")
if not library:
    raise SystemExit("Set HARFBUZZ_LIBRARY to a local HarfBuzz library")
hb = ct.CDLL(library)
ptr, uint = ct.c_void_p, ct.c_uint32


def bind(name, result, *args):
    func = getattr(hb, "hb_" + name)
    func.argtypes = args
    func.restype = result
    return func


blob_new = bind("blob_create_from_file_or_fail", ptr, ct.c_char_p)
face_new = bind("face_create", ptr, ptr, uint)
font_new = bind("font_create", ptr, ptr)
ot_funcs = bind("ot_font_set_funcs", None, ptr)
buffer_new = bind("buffer_create", ptr)
add = bind("buffer_add_utf8", None, ptr, ct.c_char_p, ct.c_int, uint, ct.c_int)
guess = bind("buffer_guess_segment_properties", None, ptr)
shape = bind("shape", None, ptr, ptr, ptr, uint)
infos = bind("buffer_get_glyph_infos", ct.POINTER(uint), ptr, ct.POINTER(uint))
destroy = {k: bind(k + "_destroy", None, ptr) for k in ("blob", "face", "font", "buffer")}


def reference(font, text):
    buffer = buffer_new()
    try:
        add(buffer, text.encode(), -1, 0, -1)
        guess(buffer)
        shape(font, buffer, None, 0)
        count = uint()
        data = infos(buffer, ct.byref(count))
        # hb_glyph_info_t contains five 32-bit words. Its first field is the glyph ID.
        return [data[5 * i] for i in range(count.value)]
    finally:
        destroy["buffer"](buffer)


failed = 0
paths = [repo / "src/Dnet.Image/Roboto-Regular.ttf"]
paths.extend(Path(p) for p in os.environ.get("DNET_IMAGE_RTL_TTF", "").split(os.pathsep) if p)
for path in paths:
    blob = blob_new(os.fsencode(path))
    if not blob:
        raise SystemExit(f"Cannot load {path}")
    face = face_new(blob, 0)
    font = font_new(face)
    try:
        ot_funcs(font)
        samples, second = [json.loads((output / f"{browser}-{path.stem}.json").read_text())
                           for browser in ("chromium", "webkit")]
        if not samples or samples != second:
            raise SystemExit(f"Missing samples or browser mismatch for {path.name}")
        count = 0
        for text, actual in samples.items():
            expected = reference(font, text)
            if actual != expected:
                print(path.name, repr(text), "expected", expected, "got", actual)
                failed += 1
            else:
                count += 1
        print(path.name, f"{count}/{len(samples)} sequences match HarfBuzz")
    finally:
        destroy["font"](font)
        destroy["face"](face)
        destroy["blob"](blob)
if failed:
    raise SystemExit(1)
