"""Generate a local test-only detached signature. The temporary key is discarded."""
from pathlib import Path
import argparse
import datetime
import hashlib
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--chain", action="store_true", help="generate only the intermediate CA example")
parser.add_argument("--evidence", action="store_true", help="generate time stamp and revocation tests")
parser.add_argument("--archive", action="store_true", help="generate OCSP and a timestamped DSS revision")
parser.add_argument("--renewal", action="store_true", help="generate a CAdES signature and two successive document timestamps")
parser.add_argument("--pss", action="store_true", help="generate a separate RSA-PSS renewal with SHA-384 ESSCertIDv2")
args = parser.parse_args()
if args.pss:
    args.renewal = True
pss = ["-sigopt","rsa_padding_mode:pss","-sigopt","rsa_pss_saltlen:digest"] if args.pss else []
if args.renewal:
    args.archive = True
if args.archive:
    args.evidence = True
chain = args.chain or args.evidence
capacity = 16384 if args.evidence else 8192 if chain else 4096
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
if args.renewal:
    date = "D:00000000000000Z"
    objects[-1] = objects[-1].replace("/adbe.pkcs7.detached",f"/ETSI.CAdES.detached /M ({date})")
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
    def save(name,data):
        if args.renewal:
            if name not in ("archive-root.der","renewal.pdf","renewal-edited.pdf"):
                return
            name = name.replace("archive-root","renewal-root")
            if args.pss:
                if "edited" in name:
                    return
                name = name.replace("renewal","pss")
        elif args.archive and name not in ("archive-root.der","archive.pdf","good-ocsp.der","revoked-ocsp.der","parent-ocsp.der"):
            return
        Path(__file__).with_name("signed-"+name).write_bytes(data)

    def crl(authority,filename,revoke=False):
        Path(work,"ca.cnf").write_text(f"""[ca]
default_ca = local
[local]
database = index
certificate = {authority}.pem
private_key = {authority}.key
default_md = sha256
default_crl_days = 30
crlnumber = number
""")
        if revoke:
            openssl("ca","-config","ca.cnf","-revoke","signer.pem")
        openssl("ca","-config","ca.cnf","-gencrl","-out","list.pem",*pss)
        openssl("crl","-in","list.pem","-verify","-CAfile",authority+".pem","-noout")
        save(filename,openssl("crl","-in","list.pem","-outform","DER"))

    def ocsp(authority,subject,filename,revoked=False):
        extra = ["-resp_key_id"] if args.pss else []
        # Include two distinct statuses under the same issuer. A verifier
        # must select the matching serial and check the whole signed object.
        if args.pss and authority == "root":
            extra.extend(["-cert","peer.pem"])
        Path(work,"index").write_text("")
        openssl("ca","-config","ca.cnf","-revoke" if revoked else "-valid",subject+".pem")
        if args.pss and authority == "root":
            openssl("ca","-config","ca.cnf","-revoke","peer.pem")
        openssl("ocsp","-index","index","-rsigner",authority+".pem","-rkey",authority+".key",
            "-CA",authority+".pem","-issuer",authority+".pem","-sha256","-cert",subject+".pem","-no_nonce",
            "-resp_no_certs","-ndays","30","-respout","response",*extra,*[i.replace("-sigopt","-rsigopt") for i in pss])
        openssl("ocsp","-respin","response","-issuer",authority+".pem","-sha256","-cert",subject+".pem",
                "-no_nonce","-VAfile",authority+".pem","-CAfile","root.pem")
        response = Path(work,"response").read_bytes()
        save(filename,response)
        return response

    def archive(signed,good,parent):
        # A second revision attaches the DSS and covers it with a document time stamp.
        pdf = bytearray(signed)
        offsets = {}
        def add(i,data):
            offsets[i] = len(pdf)
            pdf.extend(f"{i} 0 obj\n".encode()+data+b"\nendobj\n")
        def stream(data):
            return f"<< /Length {len(data)} >>\nstream\n".encode()+data+b"\nendstream"
        add(1,b"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 11 0 R] /SigFlags 3 >> /DSS 7 0 R >>")
        add(7,b"<< /OCSPs [8 0 R 9 0 R] /CRLs [10 0 R] /Certs [13 0 R] >>")
        add(8,stream(good))
        add(9,stream(parent))
        add(10,stream(openssl("crl","-in","list.pem","-outform","DER")))
        add(11,b"<< /FT /Sig /T (archive) /V 12 0 R >>")
        add(12,b"<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 "
               b"/ByteRange [0 111111 222222 333333] /Contents <"+b"0"*capacity+b"> >>")
        add(13,stream(openssl("x509","-in","issuer.pem","-outform","DER")))
        pointer = len(pdf)
        pdf.extend(b"xref\n")
        for i,offset in offsets.items():
            pdf.extend(f"{i} 1\n{offset:010} 00000 n \n".encode())
        prev = int(signed.split(b"startxref\n")[-1].splitlines()[0])
        pdf.extend(f"trailer\n<< /Size 14 /Root 1 0 R /Prev {prev} >>\nstartxref\n{pointer}\n%%EOF\n".encode())
        start = pdf.index(b"/Contents <",offsets[12])+10
        end = start+capacity+2
        pdf = pdf.replace(b"111111 222222 333333",f"{start:06} {end:06} {len(pdf)-end:06}".encode())
        token = stamp(pdf[:start]+pdf[end:])
        assert len(token)*2 <= capacity
        pdf[start+1:end-1] = token.hex().ljust(capacity,"0").encode()
        if not args.renewal:
            save("archive.pdf",pdf)
            return
        prev = pointer
        previous = bytes(pdf)
        for edited in (False,True):
            pdf = bytearray(previous)
            offsets.clear()
            add(1,b"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 11 0 R 14 0 R] /SigFlags 3 >> /DSS 7 0 R >>")
            if edited:
                add(5,stream(ops.replace("100","200").encode()))
            add(14,b"<< /FT /Sig /T (renewal) /V 15 0 R >>")
            add(15,b"<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 "
                   b"/ByteRange [0 111111 222222 333333] /Contents <"+b"0"*capacity+b"> >>")
            pointer = len(pdf)
            pdf.extend(b"xref\n")
            for i,offset in offsets.items():
                pdf.extend(f"{i} 1\n{offset:010} 00000 n \n".encode())
            pdf.extend(f"trailer\n<< /Size 16 /Root 1 0 R /Prev {prev} >>\nstartxref\n{pointer}\n%%EOF\n".encode())
            start = pdf.index(b"/Contents <",offsets[15])+10
            end = start+capacity+2
            pdf = pdf.replace(b"111111 222222 333333",f"{start:06} {end:06} {len(pdf)-end:06}".encode())
            token = stamp(pdf[:start]+pdf[end:])
            assert len(token)*2 <= capacity
            pdf[start+1:end-1] = token.hex().ljust(capacity,"0").encode()
            save("renewal-edited.pdf" if edited else "renewal.pdf",pdf)

    def stamp(data):
        if not Path(work,"serial").exists():
            Path(work,"serial").write_text("01\n")
        Path(work,"ts.cnf").write_text(f"""[tsa]
default_tsa = test
[test]
serial = serial
signer_cert = tsa.pem
signer_key = tsa.key
certs = issuer.pem
signer_digest = sha256
default_policy = 1.2.3.4.5
digests = sha256
ordering = no
tsa_name = {"yes" if args.pss else "no"}
ess_cert_id_chain = no
ess_cert_id_alg = {"sha512" if args.pss else "sha256"}
""")
        Path(work,"message").write_bytes(data)
        openssl("ts","-query","-data","message","-cert","-sha256","-out","request.tsq")
        token = openssl("ts","-reply","-config","ts.cnf","-queryfile","request.tsq","-token_out")
        Path(work,"token").write_bytes(token)
        openssl("ts","-verify","-token_in","-in","token","-CAfile","root.pem","-untrusted","issuer.pem","-data","message")
        return token

    # Extend the sole SignerInfo with a signatureTimeStampToken unsigned attribute.
    def timestamp_cms(cms):
        def wrap(tag,value):
            size = len(value).to_bytes((len(value).bit_length()+7)//8,"big")
            prefix = bytes([len(value)]) if len(value)<128 else bytes([128+len(size)])+size
            return bytes([tag])+prefix+value
        def split(data):
            fields = []
            while data:
                count = data[1]-128 if data[1]>=128 else 0
                size = int.from_bytes(data[2:2+count],"big") if count else data[1]
                fields.append((data[0],data[2+count:2+count+size]))
                data = data[2+count+size:]
            return fields
        def extend(data,path):
            fields = split(data)
            if path:
                tag,inner = fields[path[0]]
                fields[path[0]] = (tag,extend(inner,path[1:]))
            else:
                assert fields[-1][0] == 4
                if args.renewal:
                    # Bind the signer with ESSCertIDv2. PDF /M supplies the
                    # claimed time, so remove the CMS signingTime attribute.
                    assert fields[3][0] == 0xa0
                    attrs = [wrap(tag,value) for tag,value in split(fields[3][1])
                             if not value.startswith(bytes.fromhex("06092a864886f70d010905"))]
                    cert = openssl("x509","-in","signer.pem","-outform","DER")
                    ess = (bytes.fromhex("300b0609608648016503040202")+wrap(4,hashlib.sha384(cert).digest())
                           if args.pss else wrap(4,hashlib.sha256(cert).digest()))
                    binding = wrap(0x30,wrap(0x30,wrap(0x30,ess)))
                    attrs.append(wrap(0x30,bytes.fromhex("060b2a864886f70d010910022f")+wrap(0x31,binding)))
                    encoded = b"".join(sorted(attrs))
                    fields[3] = (0xa0,encoded)
                    fields[-1] = (4,openssl("dgst","-sha256","-sign","signer.key",*pss,data=wrap(0x31,encoded)))
                attr = bytes.fromhex("060b2a864886f70d010910020e")+wrap(0x31,stamp(fields[-1][1]))
                fields.append((0xa1,wrap(0x30,attr)))
            return b"".join(wrap(tag,value) for tag,value in fields)
        return extend(cms,[0,1,0,-1,0])

    if chain:
        ca_usage = "keyCertSign,cRLSign" + (",digitalSignature" if args.archive else "")
        openssl("req","-new","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test Root",
                "-days","3650","-keyout","root.key","-out","root.pem","-addext","basicConstraints=critical,CA:TRUE,pathlen:1",
                "-addext","keyUsage=critical,"+ca_usage)
        def issue(name,parent,serial,constraints,usage):
            openssl("req","-new","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test "+name,
                    "-keyout",name+".key","-out","request")
            Path(work,"ext").write_text(f"basicConstraints=critical,{constraints}\nkeyUsage=critical,{usage}\n")
            openssl("x509","-req","-in","request","-CA",parent+".pem","-CAkey",parent+".key","-set_serial",serial,
                    "-extfile","ext","-days","1825","-out",name+".pem",*pss)
        if args.pss:
            issue("peer","root","9","CA:FALSE","digitalSignature")
        issue("issuer","root","2","CA:TRUE,pathlen:0",ca_usage)
        issue("signer","issuer","3","CA:FALSE","digitalSignature")
        openssl("verify","-CAfile","root.pem","-untrusted","issuer.pem","signer.pem")
        if args.evidence:
            issue("tsa","issuer","4","CA:FALSE","digitalSignature\nextendedKeyUsage=critical,timeStamping")
            Path(work,"index").write_text("")
            Path(work,"number").write_text("01\n")
            crl("root","root-crl.der")
            crl("issuer","issuer-crl.der")
            if args.archive:
                save("archive-root.der",openssl("x509","-in","root.pem","-outform","DER"))
                parent = ocsp("root","issuer","parent-ocsp.der")
                good = ocsp("issuer","signer","good-ocsp.der")
                ocsp("issuer","signer","revoked-ocsp.der",True)
            else:
                crl("issuer","revoked-crl.der",True)
            header = b"/Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached "
            doc = body.replace(header,b"/Type/DocTimeStamp/Filter/Adobe.PPKLite/SubFilter/ETSI.RFC3161".ljust(len(header)))
            assert len(doc)==len(body)
            token = stamp(doc[:a]+doc[b:])
            save("timestamp.pdf",doc[:a+1]+token.hex().ljust(capacity,"0").encode()+doc[b-1:])
        save("evidence-root.der" if args.evidence else "root.der",openssl("x509","-in","root.pem","-outform","DER"))
        cases = [("signed-stamped" if args.evidence else "signed-chain","sha256",["-certfile","issuer.pem"])]
    else:
        openssl("req","-new","-x509","-newkey","rsa:2048","-nodes","-subj","/CN=Docling Test Only",
                "-days","3650","-keyout","signer.key","-out","signer.pem")
        cases = [("signed","sha256",[]),("signed384","sha384",[]),("signed512","sha512",["-noattr"])]
    if args.renewal:
        # Issue all certificates before recording the claimed signing time.
        # Key generation can cross a second boundary on slower hosts.
        issued = datetime.datetime.now(datetime.timezone.utc).strftime("D:%Y%m%d%H%M%SZ")
        body = body.replace(date.encode(),issued.encode(),1)
        content = body[:a]+body[b:]
    Path(work,"content").write_bytes(content)
    for name,algorithm,extra in cases:
        cms = openssl("cms","-sign","-binary","-nosmimecap","-md",algorithm,"-signer","signer.pem",
                      "-inkey","signer.key","-outform","DER",*extra,*[i.replace("-sigopt","-keyopt") for i in pss],data=content)
        if args.evidence:
            cms = timestamp_cms(cms)
        assert openssl("cms","-verify","-binary","-inform","DER","-content","content","-noverify",data=cms) == content
        assert len(cms)*2 <= capacity
        signed = body[:a+1]+cms.hex().ljust(capacity,"0").encode()+body[b-1:]
        if args.archive:
            archive(signed,good,parent)
        else:
            Path(__file__).with_name(name+".pdf").write_bytes(signed)
