using Dnet.Docling;
using Dnet.Pdf;
using System.Xml.Linq;

// Only consume the local DSS results produced by the isolated fixture runner.
// This checks the cross-validator binding. DSS has already checked the schema.
internal static class PadesChecks
{
    internal static void Verify(byte[] pdf,PdfArchivePolicy policy,string directory)
    {
        string Read(string name)=>File.ReadAllText(Path.Combine(directory,name+".xml"));
        string xml=Read("etsi");
        PdfPadesLtaResult Check(string data)=>PdfDocument.ValidatePadesLta(pdf,"approval",policy,_=>data);
        var report=Check(xml);
        if (!report.Passed) throw new InvalidDataException($"LTA comparison failed. {report.Issue}");
        Console.WriteLine($"PDF SHA256 {report.PdfSha256} ETSI XML SHA256 {report.ReportSha256}");
        if (Check(Read("modified")).Passed || Check(Read("missing-root")).Passed)
            throw new InvalidDataException("A negative DSS report passed.");
        XNamespace vr="http://uri.etsi.org/19102/v1.4.1#";
        XNamespace ds="http://www.w3.org/2000/09/xmldsig#";
        void Reject(Action<XElement> change,string expected)
        {
            var root=XElement.Parse(xml);
            change(root);
            string? issue=Check(root.ToString()).Issue;
            if (issue!=expected) throw new InvalidDataException($"Expected {expected}, received {issue}.");
        }
        Reject(root=>root.Descendants(vr+"SignatureValidationProcessID").First().Value="urn:etsi:019102:validationprocess:BASIC",
            "external-process");
        Reject(root=>root.Descendants(ds+"SignatureValue").First().Value="AA==","external-approval-mismatch");
        Reject(root=>root.Descendants(vr+"ByteRange").First().Value="0 1 2 3","external-approval-mismatch");
        Reject(root=>root.Descendants(vr+"DocTimeStamp").First().Remove(),"external-timestamp-count");
        Reject(root=>
        {
            var references=root.Descendants(vr+"DocTimeStamp").Select(e=>e.Element(vr+"AttributeObject")!.Attribute("VOReference")!).ToArray();
            references[1].Value=references[0].Value;
        },"external-timestamp-reference");
        Reject(root=>root.Descendants(vr+"ValidationObject").First(e=>
            e.Element(vr+"ObjectType")?.Value=="urn:etsi:019102:validationObject:timestamp")
            .Descendants(ds+"DigestValue").First().Value="AA==","external-timestamp-mismatch");
        Reject(root=>root.Descendants(vr+"ValidationObject").First(e=>
            e.Element(vr+"ObjectType")?.Value=="urn:etsi:019102:validationObject:timestamp")
            .Element(vr+"ValidationReport")!.Element(vr+"SignatureValidationStatus")!.Element(vr+"MainIndication")!.Value="urn:etsi:019102:mainindication:indeterminate","external-timestamp");
        void Malformed(string data)
        {
            try { Check(data); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted malformed report.");
        }
        var copy=XElement.Parse(xml);
        copy.Add(new XElement(copy.Element(vr+"SignatureValidationReport")!));
        Malformed(copy.ToString());
        Malformed("<!DOCTYPE ValidationReport>"+XElement.Parse(xml));
        Malformed(xml[..(xml.Length/2)]);
        Console.WriteLine("DSS LTA cross-check passed. Modified, missing trust, seven inconsistent and three malformed reports rejected.");
    }
}
