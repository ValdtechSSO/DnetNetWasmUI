"""Independent OpenSSL check of the renewal and RSA-PSS test fixtures only."""
from datetime import datetime, timezone
from pathlib import Path
import re
import subprocess
import tempfile

corpus = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory() as work:
    pem = Path(work, "ca.pem")
    content = Path(work, "content")
    signature = Path(work, "signature")
    for name in ("signed-renewal.pdf", "signed-renewal-edited.pdf", "signed-pss.pdf"):
        root = corpus / ("signed-pss-root.der" if name == "signed-pss.pdf" else "signed-renewal-root.der")
        # Use the fixture issuance date so CI remains reproducible after expiry.
        date = subprocess.check_output(["openssl", "x509", "-in", root, "-inform", "DER", "-noout", "-startdate"])
        start = datetime.strptime(date.decode("ascii").strip(), "notBefore=%b %d %H:%M:%S %Y GMT")
        at = int(start.replace(tzinfo=timezone.utc).timestamp()) + 86400
        subprocess.run(["openssl", "x509", "-in", root, "-inform", "DER", "-out", pem], check=True)
        pdf = (corpus / name).read_bytes()
        ranges = re.findall(rb"/ByteRange \[0 (\d+) (\d+) (\d+)\]", pdf)
        if len(ranges) != 3:
            raise SystemExit("Expected one signer and two timestamps")
        previous = 0
        for i, row in enumerate(ranges):
            gap, end, size = map(int, row)
            if not previous < gap < end < end+size <= len(pdf) or pdf[gap:gap+1] != b"<" or pdf[end-1:end] != b">":
                raise SystemExit("Unexpected fixture revision")
            previous = end+size
            data = pdf[:gap] + pdf[end:previous]
            content.write_bytes(data)
            signature.write_bytes(bytes.fromhex(pdf[gap+1:end-1].decode("ascii")))
            cmd = (["openssl", "cms", "-verify", "-binary", "-inform", "DER", "-content", content, "-purpose", "any"]
                   if i == 0 else ["openssl", "ts", "-verify", "-token_in", "-data", content])
            cmd += ["-in", signature, "-CAfile", pem, "-attime", str(at)]
            subprocess.run(cmd, check=True, stdout=subprocess.DEVNULL)
            content.write_bytes(data + b"x")
            if subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0:
                raise SystemExit("OpenSSL accepted altered content")
        if previous != len(pdf):
            raise SystemExit("Last timestamp does not cover the complete fixture")
        print(name, "passed OpenSSL signature and timestamp checks including negative controls")
