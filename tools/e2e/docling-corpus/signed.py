"""Generate a local test-only detached signature. The temporary key is discarded."""
from pathlib import Path
import subprocess
import tempfile

ops = "BT /F1 14 Tf 40 400 Td (Receipt 100) Tj ET"
objects = [
    "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
    "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 360 480] /Contents 5 0 R /Annots [4 0 R] "
    "/Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>",
    "<< /Subtype /Widget /Rect [0 0 0 0] /FT /Sig /T (approval) /V 6 0 R /P 3 0 R >>",
    f"<< /Length {len(ops)} >>\nstream\n{ops}\nendstream",
    "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached "
    "/ByteRange [0 111111 222222 333333] /Contents <" + "0"*4096 + "> >>",
]
body = "%PDF-1.7\n"
xref = "xref\n0 7\n0000000000 65535 f\r\n"
for i, obj in enumerate(objects,1):
    xref += f"{len(body):010} 00000 n\r\n"
    body += f"{i} 0 obj\n{obj}\nendobj\n"
body += xref + f"trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n{len(body)}\n%%EOF\n"
a = body.index("/Contents <")+10
b = a+4098
body = body.replace("111111 222222 333333",f"{a:06} {b:06} {len(body)-b:06}").encode("ascii")
content = body[:a]+body[b:]
with tempfile.TemporaryDirectory() as work:
    def openssl(*args, data=None):
        return subprocess.run(["openssl",*args],cwd=work,input=data,stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE,check=True).stdout
    openssl("req","-new","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test Only",
            "-days","3650","-keyout","key.pem","-out","cert.pem")
    Path(work,"content").write_bytes(content)
    for name,algorithm,extra in (("signed","sha256",[]),("signed384","sha384",[]),("signed512","sha512",["-noattr"])):
        cms = openssl("cms","-sign","-binary","-nosmimecap","-md",algorithm,"-signer","cert.pem",
                      "-inkey","key.pem","-outform","DER",*extra,data=content)
        assert openssl("cms","-verify","-binary","-inform","DER","-content","content","-noverify",data=cms) == content
        assert len(cms) <= 2048
        Path(__file__).with_name(name+".pdf").write_bytes(body[:a+1]+cms.hex().ljust(4096,"0").encode()+body[b-1:])
