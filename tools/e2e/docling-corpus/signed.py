"""Generate a local test-only detached signature. The temporary key is discarded."""
from pathlib import Path
import argparse
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--chain", action="store_true", help="generate only the intermediate CA example")
chain = parser.parse_args().chain
capacity = 8192 if chain else 4096
ops = "BT /F1 14 Tf 40 400 Td (Receipt 100) Tj ET"
objects = [
    "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
    "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 360 480] /Contents 5 0 R /Annots [4 0 R] "
    "/Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>",
    "<< /Subtype /Widget /Rect [0 0 0 0] /FT /Sig /T (approval) /V 6 0 R /P 3 0 R >>",
    f"<< /Length {len(ops)} >>\nstream\n{ops}\nendstream",
    "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached "
    "/ByteRange [0 111111 222222 333333] /Contents <" + "0"*capacity + "> >>",
]
body = "%PDF-1.7\n"
xref = "xref\n0 7\n0000000000 65535 f\r\n"
for i, obj in enumerate(objects,1):
    xref += f"{len(body):010} 00000 n\r\n"
    body += f"{i} 0 obj\n{obj}\nendobj\n"
body += xref + f"trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n{len(body)}\n%%EOF\n"
a = body.index("/Contents <")+10
b = a+capacity+2
body = body.replace("111111 222222 333333",f"{a:06} {b:06} {len(body)-b:06}").encode("ascii")
content = body[:a]+body[b:]
with tempfile.TemporaryDirectory() as work:
    def openssl(*args, data=None):
        return subprocess.run(["openssl",*args],cwd=work,input=data,stdout=subprocess.PIPE,
                              stderr=subprocess.PIPE,check=True).stdout
    if chain:
        openssl("req","-new","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test Root",
                "-days","3650","-keyout","root.key","-out","root.pem","-addext","basicConstraints=critical,CA:TRUE,pathlen:1",
                "-addext","keyUsage=critical,keyCertSign,cRLSign")
        def issue(name,parent,serial,constraints,usage):
            openssl("req","-new","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test "+name,
                    "-keyout",name+".key","-out","request")
            Path(work,"ext").write_text(f"basicConstraints=critical,{constraints}\nkeyUsage=critical,{usage}\n")
            openssl("x509","-req","-in","request","-CA",parent+".pem","-CAkey",parent+".key","-set_serial",serial,
                    "-extfile","ext","-days","1825","-out",name+".pem")
        issue("issuer","root","2","CA:TRUE,pathlen:0","keyCertSign,cRLSign")
        issue("signer","issuer","3","CA:FALSE","digitalSignature")
        openssl("verify","-CAfile","root.pem","-untrusted","issuer.pem","signer.pem")
        Path(__file__).with_name("signed-root.der").write_bytes(openssl("x509","-in","root.pem","-outform","DER"))
        cases = [("signed-chain","sha256",["-certfile","issuer.pem"])]
    else:
        openssl("req","-new","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test Only",
                "-days","3650","-keyout","signer.key","-out","signer.pem")
        cases = [("signed","sha256",[]),("signed384","sha384",[]),("signed512","sha512",["-noattr"])]
    Path(work,"content").write_bytes(content)
    for name,algorithm,extra in cases:
        cms = openssl("cms","-sign","-binary","-nosmimecap","-md",algorithm,"-signer","signer.pem",
                      "-inkey","signer.key","-outform","DER",*extra,data=content)
        assert openssl("cms","-verify","-binary","-inform","DER","-content","content","-noverify",data=cms) == content
        assert len(cms)*2 <= capacity
        Path(__file__).with_name(name+".pdf").write_bytes(body[:a+1]+cms.hex().ljust(capacity,"0").encode()+body[b-1:])
