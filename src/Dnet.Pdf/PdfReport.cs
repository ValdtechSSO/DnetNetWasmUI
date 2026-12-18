namespace Dnet.Pdf;

/// <summary>Fixed-width Latin-1 report with automatic page breaks, table headers and page numbers.</summary>
public sealed class PdfReport
{
    private readonly PdfDocument document = new();
    private readonly int columns;
    private readonly double width, height, margin;
    private readonly string title;
    private double y;
    private const double Advance = 6, Leading = 14;

    /// <summary>Creates a report with dimensions in points. The default is A4.</summary>
    public PdfReport(string title,double width = 595,double height = 842,double margin = 36)
    {
        if (!double.IsFinite(width+height+margin) || width > 14400 || height > 14400 ||
            margin < 12 || height-2*margin < 96 || width-2*margin < 90) throw new ArgumentOutOfRangeException(nameof(width));
        this.title = title;
        this.width = width;
        this.height = height;
        this.margin = margin;
        columns = (int)((width-2*margin)/Advance);
        if (title.Length*8.4 > width-2*margin) throw new ArgumentException("Title exceeds the printable width.",nameof(title));
        document.SetTitle(title);
        NextPage();
    }

    private void NextPage()
    {
        document.AddPage(width,height);
        int page = document.PageCount-1;
        document.AddText(page,title,margin,height-margin-14,14);
        document.AddText(page,(page+1).ToString(CultureInfo.InvariantCulture),margin,margin,10);
        y = height-margin-40;
    }
    private void Line(string text)
    {
        if (y < margin+20) NextPage();
        document.AddText(document.PageCount-1,text,margin,y,10);
        y -= Leading;
    }

    /// <summary>Wraps paragraphs, preferring spaces and splitting overlong words.</summary>
    public PdfReport Paragraph(string text)
    {
        foreach (var line in PdfWrapping.Lines(text,columns)) Line(line.Text);
        return this;
    }

    /// <summary>Adds equal-width columns. Cells must fit on one line. Headers repeat across page breaks.</summary>
    public PdfReport Table(string[] headers,IEnumerable<string[]> rows)
    {
        if (headers.Length < 1 || headers.Length > columns/3) throw new ArgumentException("Invalid column count.",nameof(headers));
        int size = (columns+1)/headers.Length-1;
        string Row(string[] cells)
        {
            if (cells.Length != headers.Length || cells.Any(v=>v.Length>size)) throw new ArgumentException("Check cell widths and count.");
            return string.Join(" ",cells.Select(c=>c.PadRight(size)));
        }
        string header = Row(headers);
        if (y < margin+20+Leading) NextPage();
        Line(header);
        foreach (var row in rows)
        {
            string text = Row(row);
            if (y < margin+20) { NextPage(); Line(header); }
            Line(text);
        }
        return this;
    }

    /// <summary>Creates weighted columns, wraps each cell and repeats headings on continuation pages.</summary>
    public PdfReport FlowTable(string[] headers,int[] weights,IEnumerable<string[]> rows)
    {
        if (headers.Length!=weights.Length || weights.Length<1 || weights.Length>columns/3 ||
            weights.Any(w=>w is <1 or >1000)) throw new ArgumentException("Invalid column weights.");
        int left = columns-weights.Length+1;
        int sum = weights.Sum();
        var widths = new int[weights.Length];
        for (int i=0;i<weights.Length;i++)
        {
            widths[i] = Math.Max(1,Math.Min(left-(weights.Length-i-1),left*weights[i]/sum));
            sum-=weights[i];
            left-=widths[i];
        }
        IEnumerable<string> Wrap(string[] cells)
        {
            if (cells.Length!=widths.Length || cells.Sum(c=>(long)c.Length)>65536)
                throw new ArgumentException("Invalid row.");
            var lines = cells.Select((c,i)=>PdfWrapping.Lines(c,widths[i]).Select(l=>l.Text).ToList()).ToList();
            int count = lines.Max(l=>l.Count);
            for (int row=0; row<count; row++)
                yield return string.Join(" ",lines.Select((cell,i)=>(row<cell.Count ? cell[row] : "").PadRight(widths[i]))).TrimEnd();
        }
        int capacity = 1+(int)((height-2*margin-60)/Leading);
        var labels = Wrap(headers).Take(capacity).ToList();
        if (labels.Count>=capacity) throw new ArgumentException("Table header exceeds the page.");
        void Header()
        {
            if (y<margin+20+labels.Count*Leading) NextPage();
            foreach (string h in labels) Line(h);
        }
        Header();
        foreach (var cells in rows)
            foreach (string line in Wrap(cells))
            {
                if (y<margin+20) Header();
                Line(line);
            }
        return this;
    }

    /// <summary>Returns the current editable report, including page numbers.</summary>
    public PdfDocument Document => document;
}
