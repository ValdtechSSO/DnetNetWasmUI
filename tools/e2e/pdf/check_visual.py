"""Compare each PDF to its source inside each renderer. Run from the repository root."""
from pathlib import Path
import subprocess
import sys
import tempfile

import pypdfium2 as pdfium
from reportlab.pdfgen.canvas import Canvas

tools = Path(__file__).resolve().parent
repo = tools.parents[2]


def publishing(path):
    pdf = Canvas(str(path), pagesize=(360, 240), pageCompression=1, invariant=1)
    pdf.setFillColorRGB(.04, .1, .2)
    pdf.rect(0, 0, 360, 240, fill=1, stroke=0)
    pdf.setFillColorRGB(1, 1, 1)
    pdf.setFont("Helvetica-Bold", 20)
    pdf.drawString(22, 198, "Revenue by quarter")
    pdf.setFont("Helvetica", 12)
    for i, value in enumerate((35, 57, 78, 105)):
        x = 28 + i * 81
        pdf.setFillColorRGB(.1, .8, .7)
        pdf.roundRect(x, 52, 50, value, 4, fill=1, stroke=0)
        pdf.setFillColorRGB(1, 1, 1)
        pdf.drawCentredString(x+25, 30, f"Q{i+1}")
    pdf.showPage()
    pdf.translate(180, 118)
    pdf.rotate(22)
    pdf.setFillColorCMYK(.8, .3, 0, .1)
    pdf.circle(-35, 0, 70, fill=1, stroke=0)
    pdf.setFillAlpha(.65)
    pdf.setFillColorRGB(.9, .4, .1)
    pdf.circle(35, 0, 70, fill=1, stroke=0)
    pdf.save()


def poppler(path, page, scale):
    return subprocess.check_output(["pdftoppm", "-cropbox", "-singlefile", "-r", str(scale*72),
                                    "-f", str(page), "-l", str(page), str(path)], timeout=30)


def check(folder, quartz):
    failed = []
    counts = {"PDFium": 0, "Poppler": 0}
    if quartz:
        counts["Quartz"] = 0

    def record(engine, page, scale, changed):
        counts[engine] += 1
        if changed:
            failed.append((engine, name, page, 72*scale, changed))

    originals = sorted(folder.glob("*.original.pdf"))
    for source in originals:
        name = source.name.split(".")[0]
        dest = folder / (name+".output.pdf")
        subprocess.run(["qpdf", "--check", str(dest)], check=True, stdout=subprocess.DEVNULL)
        with pdfium.PdfDocument(source) as a, pdfium.PdfDocument(dest) as b:
            if len(a) != len(b) or not len(a):
                raise ValueError(f"{name}: page count changed")
            for i in range(len(a)):
                left, right = a[i], b[i]
                if left.get_size() != right.get_size() or left.get_rotation() != right.get_rotation():
                    raise ValueError(f"{name}: geometry changed on page {i+1}")
                for scale in (1, 2):
                    for engine in ("PDFium", "Poppler"):
                        if engine == "PDFium":
                            u, v = [bytes(p.render(scale=scale, draw_annots=True).buffer) for p in (left, right)]
                        else:
                            u, v = [poppler(path, i+1, scale) for path in (source, dest)]
                        if not u or len(u) != len(v):
                            raise ValueError(f"{name}: missing or mismatched {engine} raster")
                        record(engine, i+1, scale, 0 if u == v else sum(x != y for x,y in zip(u,v)))
            if quartz:
                rows = subprocess.check_output([quartz, source, dest], text=True, timeout=60).splitlines()
                if len(rows) != len(a)*2:
                    raise ValueError("Incomplete Quartz comparison")
                for row in rows:
                    record("Quartz", *map(int, row.split()))
    print(f"{len(originals)} documents, comparisons {counts}")
    for engine, name, page, dpi, changed in failed:
        print(f"{engine} {name} page {page} at {dpi} dpi: {changed} differing channels")
    if failed or not originals:
        raise SystemExit("Visual comparison failed")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="pdf-visual-") as directory:
        folder = Path(directory)
        publishing(folder / "publishing.pdf")
        quartz = None
        if sys.platform == "darwin":
            quartz = folder / "quartz"
            subprocess.run(["swiftc", "-O", tools / "compare_quartz.swift", "-o", quartz], check=True)
        subprocess.run(["dotnet", "run", "--project", tools, "-c", "Release", "--",
                        "--visual", folder], cwd=repo, check=True)
        check(folder, quartz)
