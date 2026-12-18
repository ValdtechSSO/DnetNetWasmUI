"""Independent offline AdES-LTA check for the temporary root and generated PDF."""
import asyncio
import sys
from io import BytesIO
from pathlib import Path

from asn1crypto import x509
from pyhanko.pdf_utils.reader import PdfFileReader
from pyhanko.sign.validation import ades, policy_decl as policy
from pyhanko_certvalidator.policy_decl import (
    CertRevTrustPolicy, RevocationCheckingPolicy, RevocationCheckingRule,
)
from pyhanko_certvalidator.registry import SimpleTrustManager

roots = [x509.Certificate.load(Path("root.der").read_bytes())]
if len(sys.argv) > 1:
    if len(sys.argv) != 2 or sys.argv[1] not in {"g4.der", "usertrust.der", "r6.der"}:
        raise ValueError("Unexpected timestamp trust anchor")
    roots.append(x509.Certificate.load(Path(sys.argv[1]).read_bytes()))
rule = RevocationCheckingRule.CRL_REQUIRED
certs = policy.CertValidationPolicySpec(
    trust_manager=SimpleTrustManager.build(trust_roots=roots),
    revinfo_policy=CertRevTrustPolicy(RevocationCheckingPolicy(rule, rule)),
)
spec = policy.PdfSignatureValidationSpec(policy.SignatureValidationSpec(
    cert_validation_policy=certs,
    revinfo_gathering_policy=policy.RevocationInfoGatheringSpec(
        online_fetching_rule=policy.RevinfoOnlineFetchingRule.LOCAL_ONLY,
    ),
))
with open("renewed.pdf", "rb") as stream:
    reader = PdfFileReader(stream)
    assert len(reader.embedded_timestamp_signatures) == 2
    sig, = reader.embedded_regular_signatures
    result = asyncio.run(ades.ades_lta_validation(sig, spec))
    if result.ades_subindic != ades.AdESPassed.OK:
        print(result.api_status.pretty_print_details())
        raise RuntimeError(f"{result.ades_subindic} {result.failure_msg}")
    assert result.oldest_evidence_record_timestamp is not None
    assert result.signature_timestamp_status.ades_subindic == ades.AdESPassed.OK
    assert result.api_status.bottom_line
    print("pyHanko AdES-LTA", result.ades_subindic.name)

# Keep the content stream length intact and alter only the signed payload.
original = Path("renewed.pdf").read_bytes()
edited = original.replace(b"3831373336", b"3831373337", 1)
assert edited != original
damaged, = PdfFileReader(BytesIO(edited)).embedded_regular_signatures
bad = asyncio.run(ades.ades_lta_validation(damaged, spec))
if bad.ades_subindic == ades.AdESPassed.OK:
    raise RuntimeError("The edited signature unexpectedly passed validation")
print("pyHanko rejected edited content", bad.ades_subindic.name)
