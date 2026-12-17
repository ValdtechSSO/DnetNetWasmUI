"""Independently decrypt the disposable public-key fixtures with pyHanko."""
from pyhanko.pdf_utils.crypt.api import AuthStatus
from pyhanko.pdf_utils.crypt.permissions import PubKeyPermissions
from pyhanko.pdf_utils.crypt.pubkey import SimpleEnvelopeKeyDecrypter
from pyhanko.pdf_utils.reader import PdfFileReader

for name in ("test", "second", "other"):
    key = SimpleEnvelopeKeyDecrypter.load(name + ".key", name + ".pem")
    with open("recipients.pdf", "rb") as source:
        reader = PdfFileReader(source)
        result = reader.decrypt_pubkey(key)
        if name == "other":
            if result.status != AuthStatus.FAILED:
                raise ValueError("Non-recipient authenticated")
            continue
        flags = result.permission_flags
        if result.status == AuthStatus.FAILED or PubKeyPermissions.ALLOW_PRINTING not in flags or \
                PubKeyPermissions.ALLOW_CONTENT_EXTRACTION in flags:
            raise ValueError("Unexpected recipient rights")
        if reader.root["/Pages"]["/Count"] != 3 or reader.trailer_view["/Info"]["/Title"] != "Private report":
            raise ValueError((reader.root["/Pages"]["/Count"],reader.trailer_view["/Info"]["/Title"]))
        if reader.root["/Pages"]["/Kids"][0].get_object()["/Contents"][0].get_object().data == b"":
            raise ValueError("Missing decrypted stream")
print("pyHanko decrypted both recipients and rejected a third certificate.")
