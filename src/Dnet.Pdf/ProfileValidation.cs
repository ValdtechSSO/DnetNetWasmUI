using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Dnet.Pdf;

/// <summary>Combined automated preflight on an exact input snapshot. ExternalIssues contains failed rule IDs.
/// Passing does not establish semantic accessibility, print suitability or legal certification.</summary>
public sealed record PdfProfileResult(PdfOutputProfile Profile,string Sha256,string Engine,
    IReadOnlyList<PdfFinding> InternalFindings,IReadOnlyList<string> ExternalIssues)
{
    /// <summary>Both the editor's profile checks and the external machine checks passed.</summary>
    public bool Passed => InternalFindings.Count==0 && ExternalIssues.Count==0;
}

/// <summary>A trusted host runs the specified profile on the supplied bytes, without repairing or converting them.
/// Return a single-job veraPDF XML report for archival and accessibility profiles, or Kura check JSON for X-4.</summary>
public delegate string PdfProfileValidator(ReadOnlyMemory<byte> snapshot,PdfOutputProfile profile);

public sealed partial class PdfDocument
{
    /// <summary>Combines structural inspection and a mandatory independent validator. The application supplies a
    /// trusted host, independent of the PDF. Incomplete, contradictory or wrong-profile evidence throws.</summary>
    public static PdfProfileResult ValidateProfile(ReadOnlySpan<byte> pdf,PdfOutputProfile profile,PdfProfileValidator validate)
    {
        ArgumentNullException.ThrowIfNull(validate);
        if (pdf.Length>MaxBytes) throw Invalid();
        var snapshot=pdf.ToArray();
        var findings=Open(snapshot).InspectProfile(profile);
        string digest=Convert.ToHexStringLower(SHA256.HashData(snapshot));
        string report=validate(snapshot,profile);
        if (report is not {Length:>0 and <=8388608} || Convert.ToHexStringLower(SHA256.HashData(snapshot))!=digest)
            throw new InvalidDataException("Missing, oversized or mismatched validation evidence.");
        var issues=new List<string>();
        string engine;
        if (profile==PdfOutputProfile.PrintX4)
        {
            using var json=JsonDocument.Parse(report,new JsonDocumentOptions{MaxDepth=32});
            // Reject ambiguous reports instead of selecting the last duplicate member.
            static JsonElement Member(JsonElement element,string name)
            {
                JsonElement value=default;
                foreach (var member in element.EnumerateObject())
                {
                    if (!member.NameEquals(name)) continue;
                    if (value.ValueKind!=JsonValueKind.Undefined) throw Invalid();
                    value=member.Value;
                }
                return value.ValueKind==JsonValueKind.Undefined ? throw Invalid() : value;
            }
            var result=json.RootElement;
            engine=Member(result,"engine").GetString() ?? throw Invalid();
            if (!engine.StartsWith("BentoPDF Kura Engine ",StringComparison.Ordinal) || !Member(result,"ok").GetBoolean() ||
                Member(result,"mode").GetString()!="check" || Member(result,"level").GetString()!="x4")
                throw Invalid();
            foreach (var issue in Member(result,"issues").EnumerateArray())
                issues.Add(Member(issue,"code").GetString() ?? throw Invalid());
            if (Member(result,"findings").GetInt32()!=issues.Count ||
                Member(result,"compliant").GetBoolean()!=(issues.Count==0)) throw Invalid();
        }
        else
        {
            using var text=new StringReader(report);
            using var reader=XmlReader.Create(text,new XmlReaderSettings
                { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8388608 });
            var root=XElement.Load(reader);
            static XElement One(XElement parent,string key)
            {
                var values=parent.Elements(key).Take(2).ToArray();
                return values.Length==1 ? values[0] : throw Invalid();
            }
            static string Attribute(XElement e,string key) => (string?)e.Attribute(key) ?? throw Invalid();
            static int Count(XElement e,string key) =>
                int.TryParse(Attribute(e,key),NumberStyles.None,CultureInfo.InvariantCulture,out int n) ? n : throw Invalid();
            var expected=profile switch
            {
                PdfOutputProfile.Archive2A=>"PDF/A-2A",
                PdfOutputProfile.Archive2B=>"PDF/A-2B",
                PdfOutputProfile.Accessible1=>"PDF/UA-1",
                PdfOutputProfile.Accessible2=>"PDF/UA-2 + Tagged PDF",
                _=>throw Invalid()
            };
            var job=One(One(root,"jobs"),"job");
            var validation=One(job,"validationReport");
            var summary=One(root,"batchSummary");
            var totals=One(summary,"validationReports");
            var details=One(validation,"details");
            bool passed=Attribute(validation,"isCompliant") switch {"true"=>true,"false"=>false,_=>throw Invalid()};
            if (root.Name!="report" || Count(One(job,"item"),"size")!=snapshot.Length ||
                Attribute(validation,"jobEndStatus")!="normal" ||
                !string.Equals(Attribute(validation,"profileName"),expected+" validation profile",StringComparison.OrdinalIgnoreCase) ||
                Count(summary,"totalJobs")!=1 || Count(summary,"failedToParse")!=0 || Count(summary,"encrypted")!=0 ||
                Count(summary,"outOfMemory")!=0 || Count(summary,"veraExceptions")!=0 || Count(totals,"failedJobs")!=0 ||
                Count(totals,"compliant")!=(passed ? 1 : 0) || Count(totals,"nonCompliant")!=(passed ? 0 : 1) ||
                (long)Count(details,"passedRules")+Count(details,"failedRules")<=0 || (Count(details,"failedChecks")==0)!=passed)
                throw Invalid();
            foreach (var rule in details.Elements("rule").Where(e=>Attribute(e,"status")=="failed"))
                issues.Add(Attribute(rule,"specification")+" "+Attribute(rule,"clause")+" #"+Attribute(rule,"testNumber"));
            if ((issues.Count==0)!=passed || Count(details,"failedRules")!=issues.Count) throw Invalid();
            engine="veraPDF "+Attribute(One(root,"buildInformation").Elements("releaseDetails")
                .Single(e=>Attribute(e,"id")=="core"),"version");
        }
        return new(profile,digest,engine,findings,issues.AsReadOnly());
    }
}
