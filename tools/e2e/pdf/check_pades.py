"""Offline cross-check of Dnet.Pdf's three synthetic, renewed PAdES profiles.

Use only fresh output of PdfInterop. This is a technical fixture test, not a
qualified trust service. Neither the supplied test roots nor an XML file from
a PDF are suitable trust inputs for an operational application.
"""
import argparse
import hashlib
from importlib.metadata import version
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

from asn1crypto import cms, crl, ocsp, x509
from pyhanko.pdf_utils.reader import PdfFileReader

HERE = Path(__file__).resolve().parent
DSS = HERE.parent / "docling-quality/dss"
ROOTS = {"digicert": "g4", "globalsign": "r6", "sectigo": "usertrust"}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def profile(pdf):
    """Selected EN 319 142-1 table 1 requirements for this generator's subset."""
    with pdf.open("rb") as stream:
        reader = PdfFileReader(stream)
        signatures = reader.embedded_signatures
        require([sig.field_name for sig in signatures] == ["approval", "archive", "renewal"], "Unexpected signature sequence")
        previous = set()
        for index, sig in enumerate(signatures):
            dictionary = sig.sig_object
            expected = ("/DocTimeStamp", "/ETSI.RFC3161") if index else ("/Sig", "/ETSI.CAdES.detached")
            require((dictionary["/Type"], dictionary["/SubFilter"]) == expected, "Wrong signature dictionary")
            require("/Filter" in dictionary and "/Cert" not in dictionary, "Invalid signature handler or redundant certificate")
            coverage = "ENTIRE_FILE" if index == 2 else "ENTIRE_REVISION"
            require(sig.evaluate_signature_coverage().name == coverage, "Inexact signed revision")
            content = cms.ContentInfo.load(sig.pkcs7_content)
            encoded = content.dump()
            require(not any(sig.pkcs7_content[len(encoded):]) and encoded == content.dump(force=True),
                    "Noncanonical CMS or timestamp DER")
            if not index:
                require("/M" in dictionary and sig.signed_data["encap_content_info"]["content_type"].native == "data",
                        "Missing approval time or wrong content type")
                attrs = [a["type"].native for a in sig.signer_info["signed_attrs"]]
                require(sorted(attrs) == ["content_type", "message_digest", "signing_certificate_v2"],
                        "Unexpected approval attributes")
                require([a["type"].native for a in sig.signer_info["unsigned_attrs"]] == ["signature_time_stamp_token"],
                        "Missing signature timestamp")
                continue
            # Reopen the store as it stood at each seal, never from a later revision.
            store = reader.get_historical_resolver(sig.signed_revision).root["/DSS"]
            evidence = set()
            required = {"/Certs": x509.Certificate, "/CRLs": crl.CertificateList}
            if "/OCSPs" in store or pdf.parent.name == "globalsign":
                required["/OCSPs"] = ocsp.OCSPResponse
            for key, decoder in required.items():
                require(len(store[key]) > 0, "Missing validation material")
                for obj in store[key]:
                    raw = obj.get_object().data
                    require(decoder.load(raw, strict=True).dump(force=True) == raw, "Noncanonical evidence DER")
                    require(raw not in evidence, "Duplicate evidence")
                    evidence.add(raw)
            require(previous <= evidence, "Evidence disappeared during renewal")
            previous = evidence


def run(cmd, cwd):
    result = subprocess.run(cmd, check=False, cwd=cwd, text=True, stdout=subprocess.PIPE)
    print(result.stdout.strip(), flush=True)
    require(result.returncode == 0, f"{cmd[0]} exited with status {result.returncode}")
    return result.stdout


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("fixtures", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--classpath", type=Path, required=True, help="Classpath built from the pinned Docling DSS pom")
    args = parser.parse_args()
    require(not args.output.exists(), "Use a new report directory")
    args.output.parent.mkdir(exist_ok=True, parents=True)
    cp = args.classpath.read_text().strip()
    require("dss-validation-6.5.1.jar" in cp, "Use the pinned DSS 6.5.1 classpath")
    dll = HERE / "bin/Release/net10.0/PdfInterop.dll"
    summary = {"dss": "6.5.1", "pyhanko": version("pyhanko"), "trust": "Explicit synthetic signer and pinned TSA roots only",
               "scope": "Technical validation of test fixtures. No trusted list, qualified identity or certification.",
               "issuers": {}}
    with tempfile.TemporaryDirectory(dir=args.output.parent.resolve()) as tmp:
        stage = Path(tmp)
        classes = stage / "classes"
        classes.mkdir()
        run(["javac", "-proc:none", "-cp", cp, "-d", classes, DSS / "PdfArchiveEvidence.java"], stage)
        bundle = stage / "reports"
        for issuer, root in ROOTS.items():
            dest = bundle / issuer
            dest.mkdir(parents=True)
            for suffix in ("renewed.pdf", "root.der", root + ".der"):
                shutil.copyfile(args.fixtures / (issuer + "-" + suffix), dest / suffix)
            pdf = dest / "renewed.pdf"
            print(issuer, flush=True)
            profile(pdf)
            py = run([sys.executable, HERE / "check_lta.py", root + ".der"], dest)
            require("pyHanko AdES-LTA OK" in py and "HASH_FAILURE" in py, "Missing pyHanko control")
            shutil.copyfile(dest / (root + ".der"), dest / "tsa.der")
            dss = run(["java", "-Djava.awt.headless=true", "-cp", str(classes) + os.pathsep + cp,
                       "PdfArchiveEvidence", dest], dest)
            (dest / "tsa.der").unlink()
            managed = run(["dotnet", dll, "--verify-tsa", issuer, args.fixtures.resolve(), dest], dest)
            require("PDF SHA256 " + digest(pdf) + " ETSI XML SHA256 " + digest(dest / "etsi.xml") in managed,
                    "Report or document changed during comparison")
            for suffix in ("root.der", root + ".der"):
                require(digest(dest / suffix) == digest(args.fixtures / (issuer + "-" + suffix)), "Root changed")
            (dest / "checks.txt").write_text(py + dss + managed, encoding="utf-8")
            simple = ET.parse(dest / "simple.xml").getroot()
            signature = simple.find("{*}Signature")
            summary["issuers"][issuer] = {
                "validationTime": simple.attrib["ValidationTime"],
                "format": signature.attrib["SignatureFormat"],
                "indication": signature.findtext("{*}Indication"),
                "qualification": signature.findtext("{*}SignatureLevel"),
                "qualificationErrors": [e.attrib["Key"] for e in signature.findall("{*}QualificationDetails/{*}Error")],
                "warnings": [e.attrib["Key"] for e in signature.findall("{*}AdESValidationDetails/{*}Warning")],
                "timestamps": [e.text for e in signature.findall("{*}Timestamps/{*}Timestamp/{*}Indication")],
                "sha256": {p.name: digest(p) for p in sorted(dest.iterdir())}}
        (bundle / "manifest.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
        bundle.rename(args.output)


if __name__ == "__main__":
    main()
