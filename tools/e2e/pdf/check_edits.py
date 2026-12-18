"""Inspect the synthetic DNET_PDF_EDIT_SAMPLES directory independently of Dnet.Pdf."""
from pathlib import Path
import sys

from pypdf import PdfReader


def check(folder):
    if (folder / "multilingual.pdf").exists():
        localized = PdfReader(folder / "multilingual.pdf")
        assert localized.metadata.title == "Review" and localized.metadata.author == "Ana"
        xmp = localized.xmp_metadata
        assert xmp.dc_title["es"] == "Revisión" and xmp.dc_description["el"] == "Αρχείο"
        assert xmp.dc_creator == ["Ana", "José"]
        print("Multilingual metadata and ordered authors verified.")
    if (folder / "interactive-web.pdf").exists():
        for name, value in [("interactive-web.pdf", "Invoice"), ("interactive-updated.pdf", "Updated")]:
            fields = PdfReader(folder / name).get_fields()
            assert fields["name"]["/V"] == value
            assert fields["city"]["/V"] == "Paris"
            assert fields["paid"]["/V"] == "/Yes"
        original = PdfReader(folder / "merged-forms.pdf").get_fields()
        linear = PdfReader(folder / "merged-web.pdf").get_fields()
        assert {k: v.get("/V") for k, v in original.items()} == {k: v.get("/V") for k, v in linear.items()}
        print("Editable and hierarchical web forms verified.")
    if (folder / "dossier.pdf").exists():
        dossier = PdfReader(folder / "dossier.pdf")
        assert dossier.page_labels == ["i", "ii", "A-7", "A-8"]
        assert dossier.metadata.title == "Dossier & revisión" and dossier.metadata.author == "Equipo PDF"
        assert dossier.xmp_metadata.dc_title["x-default"] == dossier.metadata.title
        assert dossier.xmp_metadata.dc_creator == ["Equipo PDF"]
        assert list(dossier.attachments) == ["retained.txt"]
        assert dossier.attachments["retained.txt"] == [b"Dnet.Pdf"]
        outline = dossier.root_object["/Outlines"]
        assert outline["/Count"] == 3 and outline["/First"]["/First"]["/Count"] == -1
        print("Dossier labels, metadata, attachments and outline verified.")
    forms = PdfReader(folder / "merged-forms.pdf")
    fields = forms.get_fields()
    assert fields["billing.office"]["/V"] == fields["office"]["/V"] == "MAD"
    assert fields["billing.office"].indirect_reference != fields["office"].indirect_reference
    form = forms.root_object["/AcroForm"]
    assert set(form["/DR"]["/Font"]) == {"/Helv", "/Merge1"}
    assert "/Merge1" in form["/Fields"][-1].get_object()["/DA"]

    tags = PdfReader(folder / "merged-tags.pdf")
    tree = tags.root_object["/StructTreeRoot"]
    nodes = tree["/K"]["/K"]
    pairs = tree["/ParentTree"]["/Nums"]
    assert len(tags.pages) == tree["/ParentTreeNextKey"] == 2 and len(pairs) == 4
    for i, page in enumerate(tags.pages):
        assert page["/StructParents"] == pairs[i*2] == i
        for mcid, ref in enumerate(pairs[2*i+1].get_object()):
            child = ref.get_object()
            assert child["/Pg"].indirect_reference == page.indirect_reference and child["/K"] == mcid
            assert ref in nodes and child["/P"].indirect_reference == tree["/K"].indirect_reference

    layers = PdfReader(folder / "merged-layers.pdf")
    config = layers.root_object["/OCProperties"]
    assert len(config["/OCGs"]) == len(config["/D"]["/OFF"]) == 2
    for i, page in enumerate(layers.pages):
        ref = page["/Resources"]["/Properties"]["/L"].indirect_reference
        assert ref == config["/D"]["/OFF"][i] == config["/OCGs"][i]

    clean = PdfReader(folder / "vector-redaction.pdf")
    text = clean.pages[0].extract_text()
    assert "SECRET" not in text and "KEEP" in text and "OLD" in text
    assert not clean.pages[0].images and "/Prev" not in clean.trailer
    assert "Αθήνα" in PdfReader(folder / "paragraph-edit.pdf").pages[0].extract_text()
    if (folder / "visible.pdf").exists():
        signed = PdfReader(folder / "visible.pdf")
        field = signed.root_object["/AcroForm"]["/Fields"][-1].get_object()
        assert field["/FT"] == "/Sig" and field["/T"] == "review"
        assert field["/Rect"] == [18, 18, 158, 42]
        assert field["/P"].indirect_reference == signed.pages[0].indirect_reference
        assert b"5265766965776564" in field["/AP"]["/N"].get_data()
        assert sum(field["/V"]["/ByteRange"][2:]) == (folder / "visible.pdf").stat().st_size
        print("Visible approval structure checked.")
    print("Forms, tags, layers, paragraph and vector redaction checked.")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run checks with assertions enabled")
    check(Path(sys.argv[1]))
