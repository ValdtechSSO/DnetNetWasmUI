import eu.europa.esig.dss.model.InMemoryDocument;
import java.nio.file.Files;
import java.nio.charset.StandardCharsets;
import eu.europa.esig.dss.spi.DSSUtils;
import eu.europa.esig.dss.spi.validation.CommonCertificateVerifier;
import eu.europa.esig.dss.spi.x509.CommonTrustedCertificateSource;
import eu.europa.esig.dss.validation.SignedDocumentValidator;
import java.nio.file.Path;
import java.time.temporal.ChronoUnit;
import java.util.Date;

// Offline differential check on repository fixtures only. Do not fetch trust
// lists, OCSP or CRLs. The CA and historical date match the managed tests.
class ArchiveCheck {
    public static void main(String[] args) throws Exception {
        var corpus = Path.of(args[0]);
        for (String file : new String[]{"signed-renewal.pdf", "signed-renewal-edited.pdf", "signed-pss.pdf", "damaged.pdf"}) {
            var root = DSSUtils.loadCertificate(corpus.resolve(file.equals("signed-pss.pdf")
                ? "signed-pss-root.der" : "signed-renewal-root.der").toFile());
            var trust = new CommonTrustedCertificateSource();
            trust.addCertificate(root);
            boolean damaged = file.equals("damaged.pdf");
            var bytes = Files.readAllBytes(corpus.resolve(damaged ? "signed-renewal.pdf" : file));
            if (damaged) {
                int position = new String(bytes, StandardCharsets.ISO_8859_1).indexOf("Receipt 100");
                if (position < 0) throw new AssertionError("Missing test payload");
                bytes[position] ^= 1;
            }
            var verifier = new CommonCertificateVerifier();
            verifier.setTrustedCertSources(trust);
            var validator = SignedDocumentValidator.fromDocument(new InMemoryDocument(bytes, file));
            validator.setCertificateVerifier(verifier);
            validator.setValidationTime(Date.from(root.getNotBefore().toInstant().plus(1, ChronoUnit.DAYS)));
            var reports = validator.validateDocument();
            var simple = reports.getSimpleReport();
            var diagnostic = reports.getDiagnosticData();
            var id = simple.getFirstSignatureId();
            System.out.printf("%s %s %s %s B=%s T=%s timestamps=%d%n", file,
                simple.getSignatureFormat(id), simple.getIndication(id), simple.getSubIndication(id),
                diagnostic.isBLevelTechnicallyValid(id), diagnostic.isTLevelTechnicallyValid(id),
                diagnostic.getNonEvidenceRecordTimestamps().size());
            if (simple.getSignatureIdList().size() != 1 ||
                diagnostic.getNonEvidenceRecordTimestamps().size() != 3 ||
                diagnostic.isBLevelTechnicallyValid(id) == damaged ||
                !diagnostic.isTLevelTechnicallyValid(id) ||
                (!damaged && (!"PAdES-BASELINE-LTA".equals(simple.getSignatureFormat(id).toString()) ||
                              !"TOTAL_PASSED".equals(simple.getIndication(id).name()))) ||
                (damaged && (!"TOTAL_FAILED".equals(simple.getIndication(id).name()) || !"HASH_FAILURE".equals(simple.getSubIndication(id).name()))))
                throw new AssertionError(file + " unexpected DSS result " + simple.getIndication(id));

        }
    }
}
