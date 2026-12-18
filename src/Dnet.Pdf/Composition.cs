namespace Dnet.Pdf;

/// <summary>Fluent content description for a single paginated document. Each component runs once.</summary>
public sealed class PdfComposition
{
    internal readonly List<PdfParagraph> Blocks=[];
    private bool pageBreak;
    internal PdfComposition() { }

    /// <summary>Adds rich runs, including optional floats or grid geometry.</summary>
    public PdfComposition Paragraph(PdfParagraph block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (Blocks.Count>=100000) throw new InvalidOperationException("Too many blocks.");
        Blocks.Add(pageBreak ? block with { PageBreakBefore=true } : block);
        pageBreak=false;
        return this;
    }

    /// <summary>Adds a heading kept with the following lines when possible.</summary>
    public PdfComposition Heading(string text,double size=20,int font=0) =>
        Paragraph(new([new(text,font,size)],SpaceAfter:8,KeepWithNext:true));

    /// <summary>Adds a paragraph with a single text style.</summary>
    public PdfComposition Text(string text,double size=12,int font=0,PdfAlignment alignment=PdfAlignment.Left) =>
        Paragraph(new([new(text,font,size)],alignment,6));

    /// <summary>Adds a picture on its own line.</summary>
    public PdfComposition Image(PdfFlowImage image) => Paragraph(new([]){Picture=image});

    /// <summary>Adds a grid, including optional spans and repeating header rows.</summary>
    public PdfComposition Table(PdfFlowTable table) => Paragraph(new([]){Table=table});

    /// <summary>Adds a row of text columns with optional relative widths.</summary>
    public PdfComposition Row(IReadOnlyList<string> columns,IReadOnlyList<double>? weights=null,double size=12,int font=0) =>
        Table(new([columns],size,font,false){HeaderRows=0,Borderless=true,ColumnWeights=weights});

    /// <summary>Starts the next block on a fresh page. Adjacent breaks collapse.</summary>
    public PdfComposition PageBreak() { pageBreak=true; return this; }

    /// <summary>Composes a reusable section in the current flow.</summary>
    public PdfComposition Component(Action<PdfComposition> section)
    {
        ArgumentNullException.ThrowIfNull(section);
        section(this);
        return this;
    }

    /// <summary>Composes each data record in order.</summary>
    public PdfComposition ForEach<T>(IEnumerable<T> records,Action<PdfComposition,T> section)
    {
        ArgumentNullException.ThrowIfNull(section);
        foreach (var record in records) section(this,record);
        return this;
    }
}

public sealed partial class PdfDocument
{
    /// <summary>Builds a paginated document from a content callback, static TrueType faces and optional page settings.</summary>
    public static PdfDocument Compose(IReadOnlyList<byte[]> fonts,Action<PdfComposition> content,PdfFlowOptions? options=null)
        => FlowRichText(fonts,new PdfComposition().Component(content).Blocks,options);
}
