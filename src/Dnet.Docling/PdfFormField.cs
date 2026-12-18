using System.Security.Cryptography;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

/// <summary>One editable PDF field. Kind is text, multiline, choice, combo, checkbox or radio.
/// Options map export values to display labels. A zero maximum length means no PDF limit was specified.</summary>
public sealed record PdfFormField(string Name,string Kind,string Value,int MaxLength,IReadOnlyDictionary<string,string> Options);

internal sealed partial class PdfReader
{
    private readonly List<PdfFormField> editable = [];
    private readonly HashSet<string> applied = [];
    private readonly HashSet<Dict> changed = [];
    private readonly HashSet<string> fieldNames = [];
    private int signatureBudget = 128*1024*1024;

    private string? PrepareField(Dict field,string key,string? value,
        IReadOnlyDictionary<string,string>? replacements,ref int budget)
    {
        object? Attribute(string name)
        {
            Dict? owner = field;
            for (int i = 0; i < 32 && owner != null; i++,owner = Optional(owner.Get("/Parent")) as Dict)
                if (Optional(owner.Get(name)) is { } item) return item;
            return null;
        }
        int.TryParse(Attribute("/Ff") as string,out int flags);
        if ((flags&1) != 0 || !fieldNames.Add(key)) return value;
        string? kind = Attribute("/FT") switch
        {
            "/Tx" when (flags&(8192|1048576)) == 0 => (flags&4096) == 0 ? "text" : "multiline",
            "/Btn" when (flags&65536) == 0 => (flags&32768) == 0 ? "checkbox" : "radio",
            "/Ch" when (flags&2097152) == 0 => (flags&393216) == 393216 ? "combo" : "choice",
            _ => null
        };
        if (kind == null || value?.Length > 4096) return value;
        if (Optional(field.Get("/Kids")) is List<object> children && children.Any(child =>
            Optional(child) is Dict dict && dict.ContainsKey("/T"))) return value;
        var options = new Dictionary<string,string>();
        if (kind is "choice" or "combo" && Attribute("/Opt") is List<object> choices)
        {
            if (choices.Count > 4096) return value;
            foreach (var item in choices)
            {
                object? option = Optional(item);
                string? code, label;
                if (option is List<object> pair && pair is [var a,var b])
                    (code,label) = (FieldText(Optional(a)),FieldText(Optional(b)));
                else code = label = FieldText(option);
                if (code == null || label == null || (budget -= code.Length+label.Length+1) < 0) return value;
                options.TryAdd(code,label);
            }
        }
        bool button = kind is "checkbox" or "radio";
        if (button)
        {
            options["Off"] = "Off";
            void States(Dict widget)
            {
                var ap = Optional(widget.Get("/AP")) as Dict;
                if (Optional(ap?.Get("/N")) is Dict { Offset: 0 } normal)
                    foreach (var name in normal.Keys)
                        if (options.Count <= 256 && name.StartsWith('/') && name.Length <= 256)
                            options.TryAdd(name[1..],name[1..]);
            }
            States(field);
            if (Optional(field.Get("/Kids")) is List<object> kids)
                foreach (var kid in kids.Take(256)) if (Optional(kid) is Dict widget) States(widget);
            if (options.Count == 1 && kind == "checkbox") options[value is null or "Off" or "" ? "Yes" : value] = "Yes";
            if (options.Count == 1 || (budget -= options.Keys.Sum(key => key.Length+1)) < 0) return value;
        }
        if (kind == "choice" && options.Count == 0) return value;
        int.TryParse(Attribute("/MaxLen") as string,out int max);
        max = Math.Max(0,max);
        string current = value ?? FieldText(Attribute("/DV")) ?? (button ? "Off" : "");
        if (replacements != null && replacements.TryGetValue(key,out var replacement))
        {
            if (replacement == null || replacement.Length > 4096 || (budget -= replacement.Length) < 0 || max > 0 && replacement.EnumerateRunes().Count() > max ||
                (button || kind == "choice") && !options.ContainsKey(replacement))
                throw new ArgumentException("Invalid PDF field value.",nameof(replacements));
            applied.Add(key);
            value = current = replacement;
            field["/V"] = button ? "/"+replacement : FieldString(replacement);
            field.Remove("/I");
            changed.Add(field);
        }
        if (current.Length <= 4096 && (budget -= current.Length+1) >= 0)
            editable.Add(new(key,kind,current,max,new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(options)));
        return value;
    }

    private static string FieldString(string text) => text.StartsWith("\u00fe\u00ff",StringComparison.Ordinal)
        ? "(\u00fe\u00ff"+System.Text.Encoding.Latin1.GetString(System.Text.Encoding.BigEndianUnicode.GetBytes(text)) : "("+text;

    // Bind dataset leaves by full SOM paths. Never evaluate scripts or
    // expressions, or follow external data connections.
    private Dictionary<string,string> ReadXfa(Dict form,out Part? template,bool datasetsOnly)
    {
        var values = new Dictionary<string,string>();
        template = null;
        var xfa = Optional(form.Get("/XFA"));
        int budget = 2*1024*1024;
        Part? data = null;
        try
        {
            if (xfa is List<object> packets)
            {
                for (int i = 0; i+1 < packets.Count && i < 256; i += 2)
                {
                    // A fixed AcroForm already has a page tree. Only bound values
                    // can affect its appearance, not the dynamic XFA template.
                    string? packet=FieldText(Optional(packets[i]));
                    if (packet!="datasets" && (datasetsOnly || packet!="template") ||
                        Optional(packets[i+1]) is not Dict { Offset: > 0 } stream) continue;
                    var tree = Part.Parse(ReadStream(stream,ref budget).ToArray());
                    template ??= tree.All("template").FirstOrDefault();
                    data ??= tree.All("datasets").FirstOrDefault()?.Child("data");
                }
            }
            else if (xfa is Dict { Offset: > 0 } stream)
            {
                var tree = Part.Parse(ReadStream(stream,ref budget).ToArray());
                template = tree.All("template").FirstOrDefault();
                data = tree.All("datasets").FirstOrDefault()?.Child("data");
            }
            if (data != null) Visit(data,"","");
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            template = null;
            values.Clear();
        }
        return values;

        void Visit(Part parent,string prefix,string indexed)
        {
            var indices = new Dictionary<string,int>();
            foreach (var child in parent.Children)
            {
                if (child.Name == "#") continue;
                int index = indices.GetValueOrDefault(child.Name);
                indices[child.Name] = index+1;
                string path = prefix+child.Name, full = indexed+child.Name+"["+index+"]";
                if (full.Length > 1024 || values.Count >= 10000 || (budget -= full.Length) < 0) return;
                if (child.Children.Any(c => c.Name != "#")) Visit(child,path+".",full+".");
                else if (child.Text() is { Length: <= 4096 } text)
                {
                    values.TryAdd(path,text);
                    values.TryAdd(full,text);
                }
            }
        }
    }

    private HashSet<string>? validationReferences;

    private void ReadDss(Dict catalog,Action<string,ReadOnlyMemory<byte>> add)
    {
        if (Optional(catalog.Get("/DSS")) is not Dict store) return;
        int budget = 8*1024*1024, count = 0;
        var seen = new HashSet<Dict>();
        void ReadEntries(Dict owner,string name,string type,string prefix)
        {
            if (Optional(owner.Get(name)) is not List<object> array) return;
            int entries = 0;
            foreach (var item in array)
            {
                if (++count > 64) throw new InvalidDataException("Too many PDF evidence entries.");
                if (Optional(item) is not Dict { Offset: > 0 } stream) continue;
                if (seen.Add(stream))
                {
                    var bytes = ReadStream(stream,ref budget);
                    if (bytes.IsEmpty) continue;
                    add(type,bytes);
                }
                entries++;
            }
            metadata[prefix+name[1..]] = entries.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        foreach (string type in new[] { "/Certs","/CRLs","/OCSPs" })
            ReadEntries(store,type,type,"dss.");

        if (Optional(store.Get("/VRI")) is not Dict references) return;
        if (references.Count > 64) throw new InvalidDataException("Too many PDF validation references.");
        validationReferences = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (key,item) in references)
        {
            if (key.Length != 41 || key[0] != '/' || !key.Skip(1).All(char.IsAsciiHexDigit) ||
                Optional(item) is not Dict entry || !validationReferences.Add(key[1..])) continue;
            // A VRI entry only locates candidate material. Certificate paths,
            // signatures, issuer binding and freshness still have to verify.
            string prefix = "dss.vri."+key[1..]+".";
            ReadEntries(entry,"/Cert","/Certs",prefix);
            ReadEntries(entry,"/CRL","/CRLs",prefix);
            ReadEntries(entry,"/OCSP","/OCSPs",prefix);
        }
        metadata["dss.vri"] = validationReferences.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // Check the exact source token before verifying the signed ranges.
    // Integrity and certificate trust are separate properties.
    private sealed record SignedRange(string Key,int Gap,int End,bool Timestamp,DateTimeOffset? Time,bool Profile);
    private List<SignedRange>? verifiedRanges;

    // Link authenticated ranges only after duplicate names have been rejected.
    // The later timestamp must cover the earlier revision in its entirety,
    // including the earlier signature value, with no trailing unsealed bytes.
    private void LinkTimestamps(int length)
    {
        if (verifiedRanges == null) return;
        foreach (var stamp in verifiedRanges)
        {
            if (!stamp.Timestamp || stamp.End != length ||
                metadata.GetValueOrDefault(stamp.Key+".chain") != "trusted" ||
                metadata.GetValueOrDefault(stamp.Key+".revocation") != "good" ||
                metadata.GetValueOrDefault(stamp.Key+".timestamp") != "verified") continue;
            foreach (var earlier in verifiedRanges)
                if (earlier.End <= stamp.Gap && metadata.GetValueOrDefault(earlier.Key+".integrity") == "verified")
                    metadata[earlier.Key+".coveredByTimestamp"] = stamp.Key["signature.".Length..];
        }
    }

    private int cmsBudget = 32;
    private readonly HashSet<Dict> documentStamps = [];
    private int approvalCount;
    private static bool IsStamp(Dict signature) =>
        signature.Get("/Type") is "/DocTimeStamp" || signature.Get("/SubFilter") is "/ETSI.RFC3161";
    private void RecordSignature(string name,Dict signature)
    {
        if (IsStamp(signature)) documentStamps.Add(signature);
        else approvalCount++;
        string key = "signature."+name;
        // A shared qualified name would mix the results of different signers.
        if (!metadata.TryAdd(key+".coverage","invalid"))
        {
            metadata[key+".coverage"] = "invalid";
            metadata[key+".integrity"] = "invalid";
            metadata.Remove(key+".coveredEnd");
            metadata.Remove(key+".vri");
            metadata.Remove(key+".sha256");
            metadata.Remove(key+".certificateSha256");
            metadata.Remove(key+".chain");
            metadata.Remove(key+".revocation");
            foreach (string suffix in new[] { ".timestamp", ".timestampUtc", ".timestampChain", ".timestampRevocation", ".timestampCertificateSha256" })
                metadata.Remove(key+suffix);
            return;
        }
        metadata[key+".integrity"] = "unchecked";
        var data = signedInput ?? bytes;
        if (Optional(signature.Get("/ByteRange")) is not List<object> ranges ||
            ranges is not ["0",string first,string second,string last] || !int.TryParse(first,out int a) ||
            !int.TryParse(second,out int b) || !int.TryParse(last,out int n) || a <= 0 || b <= a+1L || b > data.Length ||
            n <= 0 || n > data.Length-b || signature.ContentsEnd != b || data[a] != '<' || data[b-1] != '>' ||
            Optional(signature.Get("/Contents")) is not string { Length: > 1 } contents || contents[0] != '(') return;
        if (signatureBudget < b+n) { metadata[key+".coverage"] = "limit"; return; }
        signatureBudget -= b+n;
        int pos = 1, high = -1;
        for (int i = a+1; i < b-1; i++)
        {
            byte value = data[i];
            if (value is 0 or 9 or 10 or 12 or 13 or 32) continue;
            int digit = value is >= 48 and <= 57 ? value-48 : (value|32) is >= 97 and <= 102 ? (value|32)-87 : -1;
            if (digit < 0) return;
            if (high < 0) high = digit;
            else
            {
                if (pos >= contents.Length || contents[pos++] != high*16+digit) return;
                high = -1;
            }
        }
        if (high >= 0 || pos != contents.Length) return;
        byte[] ComputeDigest(HashAlgorithmName algorithm)
        {
            using var hash = IncrementalHash.CreateHash(algorithm);
            data.AppendRange(hash,0,a);
            data.AppendRange(hash,b,n);
            return hash.GetHashAndReset();
        }
        var digest = ComputeDigest(HashAlgorithmName.SHA256);
        metadata[key+".sha256"] = Convert.ToHexStringLower(digest);
        metadata[key+".coverage"] = b+n == data.Length ? "whole-file" : "partial";
        metadata[key+".coveredEnd"] = (b+n).ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool timestamp = signature.Get("/SubFilter") is "/ETSI.RFC3161";
        if (!timestamp && signature.Get("/SubFilter") is not ("/adbe.pkcs7.detached" or "/ETSI.CAdES.detached") ||
            contents.Length > 1024*1024 || --cmsBudget < 0)
        {
            metadata[key+".integrity"] = "unsupported";
            return;
        }
        string report = timestamp ? key+".timestamp" : key;
        try
        {
            var cms = System.Text.Encoding.Latin1.GetBytes(contents[1..]);
            List<ReadOnlyMemory<byte>>? intermediates = checkChain == null ? null : [];
            var certificate = PdfCms.Verify(cms,algorithm =>
            {
                if (algorithm == HashAlgorithmName.SHA256) return digest;
                if (signatureBudget < b+n) throw new NotSupportedException();
                signatureBudget -= b+n;
                return ComputeDigest(algorithm);
            },intermediates,timestamp);
            RecordEvidence(key,certificate,intermediates,approvalRange:archiveProofs!=null && !timestamp
                ? "0 "+a.ToString(System.Globalization.CultureInfo.InvariantCulture)+" "+
                    b.ToString(System.Globalization.CultureInfo.InvariantCulture)+" "+n.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);
            metadata[key+".integrity"] = "verified";
            if (!timestamp && validationReferences is { Count: > 0 })
            {
                // PDF VRI uses SHA-1 as a dictionary index over padded Contents.
                // This identifier is never used for cryptographic verification.
                string index = Convert.ToHexString(SHA1.HashData(cms));
                if (validationReferences.Contains(index)) metadata[key+".vri"] = index;
            }
            if (checkChain != null)
            {
                bool profile = signature.Get("/Filter") is string { Length: > 1 } filter && filter[0]=='/' &&
                    !signature.ContainsKey("/Cert") && (timestamp ? signature.Get("/Type") is "/DocTimeStamp" :
                    signature.Get("/Type") is "/Sig" && signature.Get("/SubFilter") is "/ETSI.CAdES.detached" &&
                    certificate.CertificateBound && !certificate.SigningTime &&
                    FieldText(signature.Get("/M")) is { Length: > 0 });
                (verifiedRanges ??= []).Add(new(key,a,b+n,timestamp,certificate.Time,profile));
            }
            if (!timestamp && certificate.Unsigned != null)
            {
                report = key+".timestamp";
                var token = PdfCms.TimestampToken(certificate.Unsigned);
                if (token.IsEmpty) return;
                intermediates?.Clear();
                var stamp = PdfCms.Verify(token,algorithm => PdfCms.Hash(algorithm,certificate.Signature),intermediates,true);
                RecordEvidence(key,stamp,intermediates,true);
            }
        }
        catch (NotSupportedException) { Failure("unsupported"); }
        catch (Exception ex) when (ex is InvalidDataException or System.Formats.Asn1.AsnContentException or CryptographicException)
        {
            Failure("invalid");
        }

        void Failure(string status)
        {
            if (timestamp || report == key) metadata[key+".integrity"] = status;
            if (report != key) metadata[report] = status;
        }
    }

    private void RecordEvidence(string prefix,PdfCms.Verified evidence,List<ReadOnlyMemory<byte>>? intermediates,bool nested = false,string? approvalRange=null)
    {
        metadata[prefix+(nested ? ".timestampCertificateSha256" : ".certificateSha256")] = Convert.ToHexStringLower(SHA256.HashData(evidence.Certificate.Span));
        if (evidence.Time is { } time)
        {
            metadata[prefix+".timestamp"] = "verified";
            metadata[prefix+".timestampUtc"] = time.UtcDateTime.ToString("O",System.Globalization.CultureInfo.InvariantCulture);
        }
        if (checkChain == null) return;
        if (archiveProofs != null)
            archiveProofs[(prefix,nested)] = new(prefix["signature.".Length..],
                nested ? "signature-timestamp" : evidence.Time == null ? "signature" : "document-timestamp",
                default,evidence.DigestName,evidence.Signature.Length*8,evidence.ImprintDigest,evidence.TimestampPolicy)
                {
                    CertificateDigest=evidence.CertificateDigest,
                    SignatureAlgorithm=evidence.Pss ? "RSASSA-PSS" : "RSASSA-PKCS1-v1_5",
                    ApprovalRange=approvalRange,
                    UnorderedCertificates=evidence.UnorderedCertificates,
                    ValidationDigest=Convert.ToBase64String(SHA256.HashData(
                        evidence.Time==null ? evidence.Signature.AsSpan() : evidence.Token.Span))
                };
        var (chain,revocation) = checkChain(evidence.Certificate,intermediates!,evidence.Time,evidence.RequiredChain);
        metadata[prefix+(nested ? ".timestampChain" : ".chain")] = chain;
        if (revocation != null) metadata[prefix+(nested ? ".timestampRevocation" : ".revocation")] = revocation;
    }
}
