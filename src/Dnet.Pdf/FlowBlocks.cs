namespace Dnet.Pdf;

/// <summary>Top-down packed RGB8 image with a display width in points, optional right alignment and text gutter.</summary>
public sealed record PdfFlowImage(int Width,int Height,byte[] Rgb,double DisplayWidth,bool Right=false,double Gap=6);

/// <summary>Rectangular text cells in reading order. Width defaults to equal columns.</summary>
public sealed record PdfFlowTable(IReadOnlyList<IReadOnlyList<string>> Rows,double Size=10,int FontIndex=0,bool RepeatHeader=true)
{
    /// <summary>Suppresses the cell outlines while retaining column layout and padding.</summary>
    public bool Borderless { get; init; }
    /// <summary>Positive relative widths, one per column.</summary>
    public IReadOnlyList<double>? ColumnWeights { get; init; }
    /// <summary>Zero-based top-left anchors and extents. Covered cells must contain empty strings.</summary>
    public IReadOnlyList<(int Row,int Column,int RowSpan,int ColumnSpan)> Spans { get; init; }=[];
    /// <summary>Number of leading rows kept together and repeated when RepeatHeader is enabled.</summary>
    public int HeaderRows { get; init; }=1;
    /// <summary>Optional alignment per column. A merged cell uses the alignment of its first column.</summary>
    public IReadOnlyList<PdfAlignment>? Alignments { get; init; }
}

public sealed partial class PdfDocument
{
    private sealed partial class RichFlow
    {
        private sealed record TableCell(int Column,int EndRow,double Width,List<Line> Lines);

        private void PlaceTable(PdfFlowTable table)
        {
            int rows=table.Rows.Count;
            if (rows is <1 or >10000 || table.Rows[0].Count is <1 or >64 ||
                (long)rows*table.Rows[0].Count>20000) throw Invalid();
            int count=table.Rows[0].Count,header=table.HeaderRows;
            if (header<0 || header>rows || table.Spans.Count>rows*count ||
                table.ColumnWeights!=null && table.ColumnWeights.Count!=count ||
                table.Alignments!=null && (table.Alignments.Count!=count ||
                    table.Alignments.Any(a=>a is <PdfAlignment.Left or >PdfAlignment.Justify)))
                throw new ArgumentException("Invalid table dimensions or alignment.");
            var edges=new double[count+1];
            for (int c=0;c<count;c++)
            {
                double weight=table.ColumnWeights?[c] ?? 1;
                if (!(weight>0)) throw new ArgumentException("Expected positive column weights.");
                edges[c+1]=edges[c]+weight;
            }
            double total=edges[count];
            for (int c=1;c<=count;c++)
            {
                edges[c]=edges[c]/total*width;
                if (!(edges[c]-edges[c-1]>6)) throw new ArgumentException("Table column is too narrow.");
            }
            var occupied=new bool[rows*count];
            var spans=new Dictionary<int,(int Across,int Down)>();
            foreach (var (r,c,down,across) in table.Spans)
            {
                if ((uint)r>=rows || (uint)c>=count || down<1 || down>rows-r || across<1 || across>count-c ||
                    r<header && down>header-r) throw new ArgumentException("Span crosses a table or header boundary.");
                for (int y=r;y<r+down;y++)
                    for (int x=c;x<c+across;x++)
                    {
                        if (occupied[y*count+x]) throw new ArgumentException("Overlapping table cells.");
                        occupied[y*count+x]=true;
                    }
                spans.Add(r*count+c,(across,down));
            }

            // Solve minimum band heights from top to bottom. A spanning cell constrains
            // the bottom of its final row. Breaks are legal only outside all open spans.
            var bands=new List<TableCell>[rows];
            var ends=new int[rows];
            var offsets=new double[rows+1];
            for (int r=0;r<rows;r++)
            {
                var row=table.Rows[r];
                if (row.Count!=count) throw new ArgumentException("Expected a rectangular table.");
                bands[r]=[];
                ends[r]=r+1;
                offsets[r+1]=Math.Max(offsets[r+1],offsets[r]+6);
                for (int c=0;c<count;c++)
                {
                    int key=r*count+c;
                    if (occupied[key] && !spans.ContainsKey(key))
                    {
                        if (row[c]!="") throw new ArgumentException("Covered cell contains text.");
                        continue;
                    }
                    var (across,down)=spans.GetValueOrDefault(key,(1,1));
                    double cell=edges[c+across]-edges[c];
                    var lines=Wrap(new PdfParagraph([new(row[c],table.FontIndex,table.Size)]),cell-6);
                    offsets[r+down]=Math.Max(offsets[r+down],offsets[r]+6+lines.Sum(l=>l.Height));
                    ends[r]=Math.Max(ends[r],r+down);
                    bands[r].Add(new(c,r+down,cell,lines));
                }
            }

            void DrawBand(int row,double consumed,int skip=0,int take=int.MaxValue)
            {
                double left=page.Margin+column*(width+page.Gutter),top=page.Margin+remaining;
                int index=doc.PageCount-1;
                var ops=new StringBuilder("0.4 w 0.4 G\n");
                foreach (var cell in bands[row])
                {
                    if (--items<0) throw Invalid();
                    double h=cell.EndRow==row+1 ? consumed : offsets[cell.EndRow]-offsets[row];
                    double x=left+edges[cell.Column];
                    if (!table.Borderless) ops.Append($"{N(x)} {N(top-h)} {N(cell.Width)} {N(h)} re S\n");
                    double y=top-3;
                    for (int i=skip;i<cell.Lines.Count && i-skip<take;i++)
                    {
                        if (--items<0) throw Invalid();
                        var line=cell.Lines[i];
                        if (line.Pieces.Count!=0)
                            ops.Append(LineOperators(line,table.Alignments?[cell.Column] ?? PdfAlignment.Left,
                                x+3,y-line.Size,f=>FontName(index,f))).Append('\n');
                        y-=line.Height;
                    }
                }
                if (bands[row].Count!=0) doc.Paint(index,ops.ToString());
                remaining-=consumed;
            }
            void Draw(int start,int stop)
            {
                for (int r=start;r<stop;r++) DrawBand(r,offsets[r+1]-offsets[r]);
            }

            // Only independent body rows can break. Cells share one font size and
            // line grid, so a short cell becomes blank after its final fragment.
            void Split(int row,bool heading)
            {
                var cells=bands[row];
                double lineHeight=cells.Max(c=>c.Lines.Max(l=>l.Height));
                int lines=cells.Max(c=>c.Lines.Count);
                for (int start=0;start<lines;)
                {
                    double reserved=heading ? offsets[header] : 0;
                    if (reserved+6+lineHeight>height) throw new ArgumentException("Header leaves no room for a line.");
                    if (reserved+6+lineHeight>remaining) NextColumn();
                    if (heading) Draw(0,header);
                    int take=Math.Min(lines-start,(int)Math.Floor((remaining-6+1e-8)/lineHeight));
                    if (take<=0) throw Invalid();
                    DrawBand(row,6+lineHeight*take,start,take);
                    start+=take;
                    if (start<lines) NextColumn();
                    heading=table.RepeatHeader;
                }
            }

            int first=header;
            do
            {
                int stop=first;
                if (first<rows)
                {
                    stop=ends[first];
                    for (int i=first+1;i<stop;i++) stop=Math.Max(stop,ends[i]);
                }
                bool heading=first==header;
                double body=offsets[stop]-offsets[first];
                if (body+(heading ? offsets[header] : 0)>remaining)
                {
                    heading|=table.RepeatHeader;
                    if (body+(heading ? offsets[header] : 0)>height)
                    {
                        if (stop!=first+1) throw new ArgumentException("Table row group exceeds column height.");
                        Split(first,heading);
                        first=stop;
                        continue;
                    }
                    NextColumn();
                }
                if (heading) Draw(0,header);
                Draw(first,stop);
                first=stop;
            } while (first<rows);
        }
    }
}
