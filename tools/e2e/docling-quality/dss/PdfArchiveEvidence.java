import eu.europa.esig.dss.enumerations.Indication;
import eu.europa.esig.dss.enumerations.SignatureLevel;
import eu.europa.esig.dss.enumerations.TimestampType;
import eu.europa.esig.dss.enumerations.ValidationLevel;
import eu.europa.esig.dss.model.InMemoryDocument;
import eu.europa.esig.dss.spi.DSSUtils;
import eu.europa.esig.dss.spi.validation.CommonCertificateVerifier;
import eu.europa.esig.dss.spi.x509.CommonTrustedCertificateSource;
import eu.europa.esig.dss.validation.SignedDocumentValidator;
import eu.europa.esig.validationreport.ValidationReportFacade;
import eu.europa.esig.validationreport.enums.SignatureValidationProcessID;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.charset.StandardCharsets;
import java.util.Date;

// Run only on the synthetic approvals copied and checked by check_pades.py.
// No trusted-list, AIA, OCSP or CRL download sources. The supplied roots
// establish test trust only. Report qualification separately from validity.
class PdfArchiveEvidence {
    enum Case { ORIGINAL, MODIFIED, NO_TSA_ROOT }

    public static void main(String[] args) throws Exception {
        Path dir=Path.of(args[0]);
        var now=new Date();
        for (Case test:Case.values()) validate(dir,now,test);
    }

    private static void validate(Path dir,Date now,Case test) throws Exception {
        var trust=new CommonTrustedCertificateSource();
        trust.addCertificate(DSSUtils.loadCertificate(dir.resolve("root.der").toFile()));
        if (test!=Case.NO_TSA_ROOT)
            trust.addCertificate(DSSUtils.loadCertificate(dir.resolve("tsa.der").toFile()));
        var bytes=Files.readAllBytes(dir.resolve("renewed.pdf"));
        if (test==Case.MODIFIED) {
            int offset=new String(bytes,StandardCharsets.ISO_8859_1).indexOf("3831373336");
            if (offset<0) throw new AssertionError("Missing signed test payload");
            bytes[offset+9]='7';
        }
        var verifier=new CommonCertificateVerifier();
        verifier.setTrustedCertSources(trust);
        var validator=SignedDocumentValidator.fromDocument(new InMemoryDocument(bytes,"renewed.pdf"));
        validator.setCertificateVerifier(verifier);
        validator.setValidationTime(now);
        validator.setValidationLevel(ValidationLevel.ARCHIVAL_DATA);
        validator.setEnableEtsiValidationReport(true);
        var reports=validator.validateDocument();
        var simple=reports.getSimpleReport();
        var diagnostic=reports.getDiagnosticData();
        if (simple.getSignatureIdList().size()!=1) throw new AssertionError("Expected one approval");
        var id=simple.getFirstSignatureId();
        var timestamps=simple.getSignatureTimestamps(id);
        var status=simple.getIndication(id);
        long passed=timestamps.stream().filter(t->t.getIndication()==Indication.PASSED).count();
        System.out.printf("%s %s %s %s validTimestamps=%d qualification=%s%n",test,
            simple.getSignatureFormat(id),status,simple.getSubIndication(id),passed,simple.getSignatureQualification(id));

        var xml=reports.getXmlValidationReport();
        // Reparse the serialized TS 119 102-2 report with schema validation enabled.
        var signatures=ValidationReportFacade.newFacade().unmarshall(xml,true).getSignatureValidationReport();
        if (signatures.size()!=1 || signatures.get(0).getSignatureValidationStatus().getMainIndication()!=status)
            throw new AssertionError("Inconsistent ETSI validation report");
        if (test==Case.ORIGINAL) {
            Files.writeString(dir.resolve("etsi.xml"),xml);
            Files.writeString(dir.resolve("detailed.xml"),reports.getXmlDetailedReport());
            Files.writeString(dir.resolve("diagnostic.xml"),reports.getXmlDiagnosticData());
            Files.writeString(dir.resolve("simple.xml"),reports.getXmlSimpleReport());
            if (status!=Indication.TOTAL_PASSED || simple.getSignatureFormat(id)!=SignatureLevel.PAdES_BASELINE_LTA ||
                !diagnostic.isBLevelTechnicallyValid(id) || !diagnostic.isTLevelTechnicallyValid(id) ||
                signatures.get(0).getSignatureValidationProcess().getSignatureValidationProcessID()!=SignatureValidationProcessID.LTA ||
                timestamps.size()!=3 || passed!=3 ||
                diagnostic.getTimestampsByType(TimestampType.SIGNATURE_TIMESTAMP).size()!=1 ||
                diagnostic.getTimestampsByType(TimestampType.DOCUMENT_TIMESTAMP).size()!=2)
                throw new AssertionError("Incomplete LTA evidence");
        } else {
            if (test==Case.MODIFIED && (status!=Indication.TOTAL_FAILED ||
                !"HASH_FAILURE".equals(String.valueOf(simple.getSubIndication(id)))))
                throw new AssertionError("Expected hash failure");
            if (test==Case.NO_TSA_ROOT && passed!=0)
                throw new AssertionError("Trusted timestamps without the TSA anchor");
            Files.writeString(dir.resolve(test==Case.MODIFIED ? "modified.xml" : "missing-root.xml"),xml);
        }
    }
}
