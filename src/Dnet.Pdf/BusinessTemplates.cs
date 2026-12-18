namespace Dnet.Pdf;

/// <summary>One invoice line. Quantities must be positive and prices nonnegative.</summary>
public sealed record PdfInvoiceLine(string Description,decimal Quantity,decimal UnitPrice);

/// <summary>Reusable single-line field. Checkbox values are true or false. Choices use exact labels.</summary>
public sealed record PdfFormItem(string Name,string Label,bool CheckBox=false,IReadOnlyList<string>? Choices=null);

/// <summary>Captions, number punctuation, document language and page dimensions in points.
/// Use a record copy to override individual labels or change paper size.</summary>
public sealed record PdfBusinessStyle(string Language="en",string Invoice="Invoice",string Description="Description",
    string Quantity="Quantity",string UnitPrice="Unit price",string Amount="Amount",string Subtotal="Subtotal",
    string Tax="Tax",string Total="Total",string Signed="Signed",char DecimalSeparator='.',double Width=595,double Height=842)
{
    /// <summary>Spanish captions and decimal comma.</summary>
    public static PdfBusinessStyle Spanish { get; }=new("es","Factura","Descripción","Cantidad","Precio unitario",
        "Importe","Subtotal","Impuesto","Total","Firma",',');
}

/// <summary>Reusable templates with a shared organization and static TrueType faces.
/// Each call returns an independent, editable document.</summary>
public sealed class PdfBusinessTemplates
{
    /// <summary>English captions and A4 by default. Page dimensions must be between 360 and 1440 points.</summary>
    public PdfBusinessStyle Style
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Width is not (>=360 and <=1440) || value.Height is not (>=360 and <=1440) ||
                value.DecimalSeparator is not ('.' or ',') ||
                new[]{value.Invoice,value.Description,value.Quantity,value.UnitPrice,value.Amount,value.Subtotal,
                    value.Tax,value.Total,value.Signed}.Any(s=>string.IsNullOrWhiteSpace(s) || s.Length>128))
                throw new ArgumentException("Invalid template style.",nameof(value));
            field=value;
        }
    }=new();

    private readonly string organization;
    private readonly byte[][] fonts;
    private readonly PdfFlowImage? logo;

    /// <summary>Copies branding assets for reuse across documents. The optional logo appears in flow layouts.</summary>
    public PdfBusinessTemplates(string organization,IReadOnlyList<byte[]> fonts,PdfFlowImage? logo=null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(organization);
        if (fonts.Count==0) throw new ArgumentException("Supply at least one font.",nameof(fonts));
        this.organization=organization;
        this.fonts=fonts.Select(f=>f.ToArray()).ToArray();
        this.logo=logo is null ? null : logo with { Rgb=logo.Rgb.ToArray() };
    }

    private PdfDocument Compose(string title,Action<PdfComposition> body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var document=PdfDocument.Compose(fonts,page=>
        {
            if (logo!=null) page.Image(logo);
            page.Heading(title);
            body(page);
        },new PdfFlowOptions(Style.Width,Style.Height) { Header=new(organization,Size:10),Footer=new("{page} / {pages}",Size:10) });
        document.SetLanguage(Style.Language);
        document.SetProperties(new(title,organization));
        return document;
    }

    /// <summary>Creates a two-decimal invoice. Tax is a fraction of the sum of rounded lines.
    /// Half cents round away from zero. Currency is an uppercase three-letter label.</summary>
    public PdfDocument Invoice(string number,string customer,IReadOnlyList<PdfInvoiceLine> lines,
        string currency="EUR",decimal taxRate=0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(customer);
        if (lines.Count==0 || currency.Length!=3 || currency.Any(c=>c is <'A' or >'Z') || taxRate is <0 or >1)
            throw new ArgumentException("Invalid invoice.");
        static decimal Round(decimal amount) => decimal.Round(amount,2,MidpointRounding.AwayFromZero);
        string Number(decimal n,string? format=null) =>
            n.ToString(format,CultureInfo.InvariantCulture).Replace('.',Style.DecimalSeparator);
        string Money(decimal amount) => Number(amount,"F2");
        var rows=new List<IReadOnlyList<string>> { new[]{Style.Description,Style.Quantity,Style.UnitPrice,Style.Amount} };
        decimal subtotal=0;
        foreach (var line in lines)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(line.Description);
            if (line.Quantity<=0 || line.UnitPrice<0) throw new ArgumentException("Invalid invoice line.");
            decimal amount=Round(line.Quantity*line.UnitPrice);
            subtotal+=amount;
            rows.Add([line.Description,Number(line.Quantity),Number(line.UnitPrice),Money(amount)]);
        }
        decimal tax=Round(subtotal*taxRate);
        return Compose(Style.Invoice+" "+number,page=>page.Text(customer)
            .Table(new(rows){ColumnWeights=[4,1.5,1.5,1.5],
                Alignments=[PdfAlignment.Left,PdfAlignment.Right,PdfAlignment.Right,PdfAlignment.Right]})
            .Text(Style.Subtotal+" "+Money(subtotal),alignment:PdfAlignment.Right)
            .Text(Style.Tax+" "+Number(taxRate*100,"G29")+"% "+Money(tax),alignment:PdfAlignment.Right)
            .Text(Style.Total+" "+currency+" "+Money(subtotal+tax),14,alignment:PdfAlignment.Right));
    }

    /// <summary>Expands named {{fields}} once in numbered clauses and adds two signature lines.
    /// Unknown fields and unmatched delimiters are errors.</summary>
    public PdfDocument Contract(string title,IReadOnlyList<string> clauses,IReadOnlyDictionary<string,string> values)
    {
        if (clauses.Count==0) throw new ArgumentException("No clauses.",nameof(clauses));
        return Compose(title,page=>
        {
            for (int i=0;i<clauses.Count;i++)
                page.Text((i+1).ToString(CultureInfo.InvariantCulture)+". "+Expand(clauses[i],values));
            var signature=Style.Signed+" __________________";
            page.Row([signature,signature]);
        });
    }

    private static string Expand(string clause,IReadOnlyDictionary<string,string> values)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clause);
        var output=new StringBuilder();
        int at=0;
        while (at<clause.Length)
        {
            int open=clause.IndexOf("{{",at,StringComparison.Ordinal);
            int close=clause.IndexOf("}}",at,StringComparison.Ordinal);
            if (open<0 && close<0) { output.Append(clause,at,clause.Length-at); break; }
            if (open<0 || close<open+3) throw new FormatException("Invalid template field.");
            string name=clause[(open+2)..close].Trim();
            if (name.Length==0 || name.Contains('{') || name.Contains('}') ||
                !values.TryGetValue(name,out var value) || value is null)
                throw new FormatException("Invalid or missing template field: "+name);
            if ((long)output.Length+open-at+value.Length>65536) throw new FormatException("Clause too long.");
            output.Append(clause,at,open-at).Append(value);
            at=close+2;
        }
        if (output.Length>65536) throw new FormatException("Clause too long.");
        return output.ToString();
    }

    /// <summary>Creates a paginated report with summary and a repeating table header.</summary>
    public PdfDocument Report(string title,string summary,IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,IReadOnlyList<double>? weights=null)
    {
        if (headers.Count==0 || rows.Count==0 || rows.Any(row=>row.Count!=headers.Count))
            throw new ArgumentException("Expected a rectangular report.");
        return Compose(title,page=>page.Text(summary).Table(new([headers,..rows]){ColumnWeights=weights}));
    }

    /// <summary>Creates an AcroForm with fourteen fields per A4 page and thirteen per US Letter page. Uses printable Latin-1 text.
    /// Missing values default to blank, unchecked or the first choice.</summary>
    public PdfDocument Form(string title,IReadOnlyList<PdfFormItem> fields,IReadOnlyDictionary<string,string> values)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (fields.Count is <1 or >4096) throw new ArgumentOutOfRangeException(nameof(fields));
        var names=new HashSet<string>(StringComparer.Ordinal);
        var document=new PdfDocument();
        int perPage=1+(int)((Style.Height-160)/49);
        double width=Style.Width-75;
        for (int i=0;i<fields.Count;i++)
        {
            var (name,label,checkBox,choices)=fields[i];
            ArgumentException.ThrowIfNullOrWhiteSpace(label);
            if (string.IsNullOrWhiteSpace(name) || !names.Add(name) || checkBox && choices!=null)
                throw new ArgumentException("Invalid form field.");
            int page=i/perPage;
            if (i%perPage==0)
            {
                document.AddPage(Style.Width,Style.Height);
                document.AddText(page,organization,36,Style.Height-38,10);
                document.AddText(page,title,36,Style.Height-72,18);
            }
            double y=Style.Height-124-49*(i%perPage);
            document.AddText(page,label,36,y+23,11);
            bool supplied=values.TryGetValue(name,out string? value);
            if (checkBox)
            {
                bool selected=false;
                if (supplied && !bool.TryParse(value,out selected)) throw new FormatException("Invalid checkbox.");
                document.AddCheckBox(page,name,new(36,y,18,18),selected);
            }
            else if (choices!=null)
            {
                int selected=supplied ? Array.IndexOf(choices.ToArray(),value) : 0;
                if (selected<0) throw new FormatException("Unknown choice.");
                document.AddChoiceField(page,name,new(36,y,width,19),choices,selected);
            }
            else document.AddTextField(page,name,new(36,y,width,19),value ?? "");
        }
        if (values.Keys.Any(key=>!names.Contains(key))) throw new ArgumentException("Unknown field.");
        document.SetLanguage(Style.Language);
        document.SetProperties(new(title,organization));
        return document;
    }
}
