using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>Process ink fractions from zero to one.</summary>
public readonly record struct PdfCmyk(double Cyan,double Magenta,double Yellow,double Black)
{
    internal string Operators()
    {
        static string Channel(double c) => c is >=0 and <=1 ? PdfDocument.N(c) :
            throw new ArgumentOutOfRangeException(nameof(c));
        return $"{Channel(Cyan)} {Channel(Magenta)} {Channel(Yellow)} {Channel(Black)}";
    }
}

/// <summary>Styled text with a preferred zero-based face, point size and optional process color. The default is black.</summary>
public sealed record PdfTextRun(string Text,int FontIndex=0,double Size=12,PdfCmyk? Color=null);

/// <summary>Runs in logical order. MinimumLines controls widows and orphans when a split is unavoidable.</summary>
public sealed record PdfParagraph(IReadOnlyList<PdfTextRun> Runs,PdfAlignment Alignment=PdfAlignment.Left,
    double SpaceAfter=0,bool KeepWithNext=false,int MinimumLines=2)
{
    /// <summary>Starts a new page before this paragraph, except at the beginning of the document.</summary>
    public bool PageBreakBefore { get; init; }
    /// <summary>Optional RGB picture. With text, floats along the selected column edge until the text clears it.</summary>
    public PdfFlowImage? Picture { get; init; }
    /// <summary>Optional second picture on the opposite edge. Text clears each picture independently.</summary>
    public PdfFlowImage? OppositePicture { get; init; }
    /// <summary>Optional table instead of runs. Rows stay together and the first row can repeat.</summary>
    public PdfFlowTable? Table { get; init; }
}

/// <summary>Page and column dimensions in points. Columns fill from left to right.</summary>
public sealed record PdfFlowOptions(double Width=595,double Height=842,double Margin=36,int Columns=1,double Gutter=12)
{
    /// <summary>Single line centered in the top margin. Supports {page} and {pages}.</summary>
    public PdfTextRun? Header { get; init; }
    /// <summary>Single line centered in the bottom margin. Supports {page} and {pages}.</summary>
    public PdfTextRun? Footer { get; init; }
    /// <summary>When reflowing existing text, start a new page at each source page boundary.</summary>
    public bool PreservePageBreaks { get; init; }
    /// <summary>When recovering a document, paginate rectangular tables and decoded pictures as flow blocks.</summary>
    public bool RecoverGraphics { get; init; }
}

public sealed partial class PdfDocument
{
    /// <summary>Creates a paginated, selectable document. Fallback tries the supplied static TrueType
    /// faces in order for each uncovered grapheme. Spaces collapse and explicit line breaks are retained.</summary>
    public static PdfDocument FlowRichText(IReadOnlyList<byte[]> fonts,IEnumerable<PdfParagraph> paragraphs,
        PdfFlowOptions? options=null) => new RichFlow(fonts,options ?? new()).Compose(paragraphs);

    private sealed partial class RichFlow
    {
        private readonly record struct Style(int Face,double Size,PdfCmyk Color);
        private sealed record Piece(string Text,Style Style,List<PdfText.FieldGlyph> Glyphs,double Width);
        private sealed record Line(List<Piece> Pieces,double Width,double Size,bool Wrapped)
        {
            internal double Height => Size*1.35;
            internal double Inset { get; init; }
            internal double? Available { get; init; }
        }

        private readonly PdfDocument doc=new();
        private readonly PdfFlowOptions page;
        internal IEnumerable<DocumentWord>? SourceWords { private get; set; }
        private Dictionary<string,DocumentWord>? sourceSymbols;
        private RecoveredSymbols? symbols;
        private readonly EmbeddedFace[] faces;
        private readonly Dictionary<int,Reference> used=[];
        private readonly Dictionary<int,string> resources=[];
        private readonly double width,height;
        private int column,characters=500_000,work=6_000_000,items=50000;
        private double remaining;

        internal RichFlow(IReadOnlyList<byte[]> fonts,PdfFlowOptions options)
        {
            page=options;
            height=page.Height-2*page.Margin;
            width=(page.Width-2*page.Margin-(page.Columns-1)*page.Gutter)/page.Columns;
            if (!(page.Columns is >=1 and <=16 && page.Margin>=0 && page.Gutter>=0 &&
                page.Width<=14400 && page.Height<=14400 && width>=1 && height>=1))
                throw new ArgumentOutOfRangeException(nameof(options));
            if (fonts.Count is <1 or >16 || fonts.Sum(f=>(long)f.Length)>32*1024*1024)
                throw new ArgumentOutOfRangeException(nameof(fonts));
            faces=fonts.Select(f=>new EmbeddedFace(f)).ToArray();
            column=page.Columns-1;
        }

        private RichFlow(EmbeddedFace face,double available)
        {
            page=new();
            faces=[face];
            width=available;
            height=page.Height;
        }

        internal static string Appearance(EmbeddedFace face,string name,string text,double size,PdfBox box,
            PdfAlignment alignment,bool multiline)
        {
            double available=box.Height-4;
            if (box.Width<=4 || available<=0) throw Invalid();
            var flow=new RichFlow(face,box.Width-4);
            var paragraph=new PdfParagraph([new(multiline ? text : text.ReplaceLineEndings(" "),0,Math.Max(1,size))]);
            var lines=flow.Wrap(paragraph);
            double total=lines.Sum(line=>line.Height);
            double scale=Math.Min(1,available/total);
            if (scale*size<.1) throw new NotSupportedException("XFA value cannot fit the appearance.");
            double offset=alignment switch
            {
                PdfAlignment.Right=>flow.width*(1-scale), PdfAlignment.Center=>flow.width*(1-scale)/2, _=>0
            };
            double y=multiline ? available/scale : (available/scale+total)/2;
            var ops=new StringBuilder($"q 0 0 {N(box.Width)} {N(box.Height)} re W n {N(scale)} 0 0 {N(scale)} {N(2+offset)} 2 cm\n");
            foreach (var line in lines)
            {
                if (line.Pieces.Count>0) ops.Append(flow.LineOperators(line,alignment,0,y-line.Size,_=>name)).Append('\n');
                y-=line.Height;
            }
            return ops.Append('Q').ToString();
        }

        internal PdfDocument Compose(IEnumerable<PdfParagraph> paragraphs)
        {
            using var iterator=paragraphs.GetEnumerator();
            if (!iterator.MoveNext()) throw new ArgumentException("Expected a paragraph.",nameof(paragraphs));
            var current=iterator.Current;
            var lines=Wrap(current);
            while (iterator.MoveNext())
            {
                var next=iterator.Current;
                var following=Wrap(next);
                // A short next paragraph cannot split into two valid fragments.
                int head=following.Count<2*next.MinimumLines ? following.Count : next.MinimumLines;
                double reserve=current.KeepWithNext && !next.PageBreakBefore ? current.SpaceAfter+following.Take(head).Sum(l=>l.Height) : 0;
                Place(current,lines,reserve);
                current=next;
                lines=following;
            }
            Place(current,lines,0);
            if (page.Header!=null || page.Footer!=null) DrawMargins();
            foreach (var (index,id) in used) if (index>=0) faces[index].Finish(doc,doc.Dictionary(id));
            return doc;
        }

        private void DrawMargins()
        {
            double available=page.Width-2*page.Margin;
            for (int i=0;i<doc.PageCount;i++)
            {
                resources.Clear();
                Margin(page.Header,page.Height-page.Margin);
                Margin(page.Footer,0);

                void Margin(PdfTextRun? run,double bottom)
                {
                    if (run==null) return;
                    if (run.Text.Length>1024 || run.Text.Any(char.IsControl) || !(run.Size>=1 && run.Size*1.5<=page.Margin) ||
                        (uint)run.FontIndex>=faces.Length) throw new ArgumentException("Invalid margin text or insufficient margin.");
                    string text=run.Text.Replace("{pages}",I(doc.PageCount)).Replace("{page}",I(i+1));
                    if (string.IsNullOrWhiteSpace(text)) return;
                    if ((characters-=text.Length)<0) throw Invalid();
                    var piece=Shape(text,new(run.FontIndex,run.Size,run.Color ?? new(0,0,0,1)));
                    if (piece.Width>available) throw new ArgumentException("Margin text exceeds available width.");
                    double x=(page.Width-piece.Width)/2,y=bottom+(page.Margin-run.Size*.7)/2;
                    string ops=LineOperators(new([piece],piece.Width,run.Size,false),PdfAlignment.Left,x,y,f=>FontName(i,f));
                    doc.Paint(i,"/Artifact BMC\n"+ops+"\nEMC");
                }
            }
        }

        private void NextColumn()
        {
            if (++column==page.Columns)
            {
                doc.AddPage(page.Width,page.Height);
                column=0;
                resources.Clear();
            }
            remaining=height;
        }

        private void Place(PdfParagraph paragraph,List<Line> lines,double reserve)
        {
            double together=lines.Sum(l=>l.Height)+reserve;
            if (paragraph.PageBreakBefore) { column=page.Columns-1; NextColumn(); }
            else if (doc.PageCount==0 || together<=height && together>remaining && reserve>0) NextColumn();
            if (paragraph.Table is { } table)
            {
                PlaceTable(table);
                remaining-=paragraph.SpaceAfter;
                return;
            }
            double bottom=double.PositiveInfinity;
            int picturePage=-1,pictureColumn=-1;
            if (paragraph.Picture is { } picture)
            {
                static double HeightOf(PdfFlowImage image)=>image.DisplayWidth*image.Height/image.Width;
                double h=Math.Max(HeightOf(picture),paragraph.OppositePicture is { } other ? HeightOf(other) : 0);
                // Keep the picture with the text if a short paragraph cannot legally split.
                int headLines=lines.Count<2*paragraph.MinimumLines ? lines.Count : paragraph.MinimumLines;
                double head=lines.Take(headLines).Sum(l=>l.Height);
                if (remaining<Math.Max(h,Math.Min(head,height)) && remaining<height) NextColumn();
                bottom=remaining-h;
                picturePage=doc.PageCount-1;
                pictureColumn=column;
                void PlaceImage(PdfFlowImage image)
                {
                    double left=page.Margin+column*(width+page.Gutter)+(image.Right ? width-image.DisplayWidth : 0);
                    double imageHeight=HeightOf(image);
                    doc.AddImage(picturePage,new(left,page.Margin+remaining-imageHeight,image.DisplayWidth,imageHeight),
                        image.Width,image.Height,image.Rgb);
                }
                PlaceImage(picture);
                if (paragraph.OppositePicture is { } opposite) PlaceImage(opposite);
            }
            int minimum=paragraph.MinimumLines;
            for (int first=0;first<lines.Count;)
            {
                int end=first;
                double available=remaining;
                while (end<lines.Count && available>=lines[end].Height) available-=lines[end++].Height;
                if (end<lines.Count)
                {
                    if (end-first<minimum && remaining<height) { NextColumn(); continue; }
                    int split=Math.Min(end,lines.Count-minimum);
                    if (split-first>=minimum) end=split;
                    else if (remaining<height && lines.Skip(first).Take(2*minimum).Sum(l=>l.Height)<=height)
                    { NextColumn(); continue; }
                }
                if (end==first) throw new ArgumentException("Line exceeds column height.");
                for (;first<end;first++)
                {
                    DrawLine(lines[first],paragraph.Alignment);
                    remaining-=lines[first].Height;
                }
                if (first<lines.Count) NextColumn();
            }
            if (picturePage==doc.PageCount-1 && pictureColumn==column) remaining=Math.Min(remaining,bottom);
            remaining-=paragraph.SpaceAfter;
        }

        private Piece Shape(string text,Style style)
        {
            if ((work-=text.Length)<0) throw Invalid();
            var glyphs=faces[style.Face].ShapeRun(text);
            return new(text,style,glyphs,glyphs.Sum(g=>g.Advance)*style.Size);
        }

        private List<Line> Wrap(PdfParagraph paragraph,double? cellWidth=null)
        {
            double full=cellWidth ?? this.width, width=full,inset=0,right=0,leftHeight=0,rightHeight=0;
            if (paragraph.OppositePicture is { } second && (paragraph.Picture==null || paragraph.Picture.Right==second.Right))
                throw new ArgumentException("Expected two opposite picture edges.");
            if (paragraph.MinimumLines is <1 or >8 || paragraph.Alignment is <PdfAlignment.Left or >PdfAlignment.Justify ||
                !(paragraph.SpaceAfter>=0 && paragraph.SpaceAfter<=height)) throw new ArgumentException("Invalid paragraph.");
            if (paragraph.Table!=null)
            {
                if (paragraph.Runs.Count!=0 || paragraph.Picture!=null) throw new ArgumentException("Expected a standalone table.");
                return [];
            }
            void Reserve(PdfFlowImage image)
            {
                if (image.Width<1 || image.Height<1 || (long)image.Width*image.Height>16777216 ||
                    image.Rgb.Length!=3*image.Width*image.Height || !(image.DisplayWidth>=.001 && image.DisplayWidth<=full) ||
                    !(image.Gap>=0 && image.Gap<=full) || --items<0) throw Invalid();
                double h=image.DisplayWidth*image.Height/image.Width;
                if (!(h>=.001 && h<=height)) throw new ArgumentException("Picture exceeds the column.");
                double occupied=image.DisplayWidth+(paragraph.Runs.Count==0 ? 0 : image.Gap);
                if (image.Right) { rightHeight=h; right=occupied; }
                else { leftHeight=h; inset=occupied; }
            }
            if (paragraph.Picture is { } picture)
            {
                Reserve(picture);
                if (paragraph.OppositePicture is { } opposite) Reserve(opposite);
                width=full-inset-right;
                if (width<0 || width<1 && paragraph.Runs.Count>0) throw new ArgumentException("Insufficient picture clearance.");
                if (paragraph.Runs.Count==0) return [];
            }
            if (paragraph.Runs.Count==0) throw new ArgumentException("Invalid paragraph.");
            var lines=new List<Line>();
            List<Piece> line=[],word=[];
            Piece? space=null;
            double usedWidth=0;
            int length=0;
            double size=12;

            void Flush(bool wrapped)
            {
                if (--items<0) throw Invalid();
                var completed=new Line(line,usedWidth,line.Count>0 ? line.Max(p=>p.Style.Size) : size,wrapped)
                    { Inset=inset,Available=width };
                lines.Add(completed);
                if ((leftHeight-=completed.Height)<=0) inset=0;
                if ((rightHeight-=completed.Height)<=0) right=0;
                width=full-inset-right;
                line=[];
                length=0;
                usedWidth=0;
                space=null;
            }
            void Append(Piece p)
            {
                if ((length+=p.Text.Length)>16383) throw Invalid();
                line.Add(p);
                usedWidth+=p.Width;
            }
            void Word()
            {
                if (word.Count==0) return;
                if (line.Count>0 && usedWidth+(space?.Width ?? 0)+word.Sum(p=>p.Width)>width) Flush(true);
                if (line.Count>0 && space!=null) Append(space);
                space=null;
                foreach (var piece in word)
                {
                    if (usedWidth+piece.Width>width && line.Count>0) Flush(true);
                    if (piece.Width<=width) { Append(piece); continue; }
                    var starts=StringInfo.ParseCombiningCharacters(piece.Text);
                    for (int pos=0;pos<starts.Length;)
                    {
                        Piece Part(int stop) => Shape(piece.Text[starts[pos]..(stop==starts.Length ? piece.Text.Length : starts[stop])],piece.Style);
                        int lo=pos+1,hi=lo;
                        Piece fit=Part(lo);
                        if (fit.Width>width) throw new ArgumentException("Grapheme exceeds column width.");
                        while (hi<starts.Length)
                        {
                            hi=Math.Min(starts.Length,pos+2*(hi-pos));
                            var candidate=Part(hi);
                            if (candidate.Width>width) break;
                            fit=candidate;
                            lo=hi;
                        }
                        while (lo+1<hi)
                        {
                            int mid=(lo+hi)/2;
                            var candidate=Part(mid);
                            if (candidate.Width>width) hi=mid;
                            else { fit=candidate; lo=mid; }
                        }
                        Append(fit);
                        pos=lo;
                        if (pos<starts.Length) Flush(true);
                    }
                }
                word.Clear();
            }

            foreach (var run in paragraph.Runs)
            {
                if (--items<0 || (characters-=run.Text.Length)<0 || !(run.Size>=1 && run.Size<=512) ||
                    (uint)run.FontIndex>=faces.Length) throw new ArgumentException("Invalid run or text budget.");
                size=run.Size;
                var preferred=new Style(run.FontIndex,size,run.Color ?? new PdfCmyk(0,0,0,1));
                var style=preferred;
                string text=run.Text.ReplaceLineEndings("\n").Normalize(NormalizationForm.FormC);
                var token=new StringBuilder();
                void Complete()
                {
                    if (token.Length>0) word.Add(Shape(token.ToString(),style));
                    token.Clear();
                }
                var clusters=StringInfo.GetTextElementEnumerator(text);
                while (clusters.MoveNext())
                {
                    string cluster=clusters.GetTextElement();
                    if (cluster is "\n" or " " or "\t")
                    {
                        Complete();
                        Word();
                        if (cluster=="\n") Flush(false);
                        else if (line.Count>0) space ??= Shape(" ",preferred);
                        continue;
                    }
                    int index=preferred.Face;
                    if (!faces[index].Covers(cluster)) index=Array.FindIndex(faces,f=>f.Covers(cluster));
                    if (index<0 && SourceWords!=null && cluster.Length<=32)
                    {
                        if (sourceSymbols==null)
                        {
                            sourceSymbols=new(StringComparer.Ordinal);
                            foreach (var wordCell in SourceWords)
                                if (wordCell.Glyphs.Count==1 && wordCell.Text.Length<=32 && wordCell.TextTransform==null)
                                    sourceSymbols.TryAdd(wordCell.Text,wordCell);
                        }
                        if (sourceSymbols.TryGetValue(cluster,out var cell))
                        {
                            Complete();
                            symbols ??= new(doc);
                            int symbol=symbols.Register(cell);
                            double symbolWidth=symbols.Advance(symbol)*size;
                            if (symbolWidth>width) throw new ArgumentException("Symbol exceeds column width.");
                            word.Add(new(cluster,preferred with { Face=symbol },[],symbolWidth));
                            continue;
                        }
                    }
                    if (index<0 || cluster.Length>32) throw new NotSupportedException("Unsupported grapheme.");
                    if (index!=style.Face) { Complete(); style=preferred with { Face=index }; }
                    token.Append(cluster);
                    if (token.Length>16383) throw Invalid();
                }
                Complete();
            }
            Word();
            Flush(false);
            return lines;
        }

        private string FontName(int index,int face)
        {
            if (!used.TryGetValue(face,out var id)) used[face]=id=face<0 ? symbols!.Font(face) : doc.Add(new Dict());
            if (!resources.TryGetValue(face,out string? name))
                resources[face]=name=doc.Resource(index,"/Font",id);
            return name;
        }

        private void DrawLine(Line line,PdfAlignment alignment)
        {
            if (line.Pieces.Count==0) return;
            doc.Paint(doc.PageCount-1,LineOperators(line,alignment,page.Margin+column*(width+page.Gutter)+line.Inset,
                page.Margin+remaining-line.Size,f=>FontName(doc.PageCount-1,f)));
        }

        private string LineOperators(Line line,PdfAlignment alignment,double left,double y,Func<int,string> fontName)
        {
            var logical=new StringBuilder();
            var starts=new int[line.Pieces.Count];
            for (int i=0;i<starts.Length;i++)
            {
                starts[i]=logical.Length;
                logical.Append(line.Pieces[i].Text);
            }
            string text=logical.ToString();
            double slack=(line.Available ?? width)-line.Width;
            int gaps=line.Pieces.Count(p=>p.Text==" ");
            double extra=alignment==PdfAlignment.Justify && line.Wrapped && gaps>0 ? slack/gaps : 0;
            double x=left+(alignment switch
                { PdfAlignment.Center=>slack/2, PdfAlignment.Right=>slack, _=>0 });
            string actual=Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text));
            var ops=new StringBuilder($"/Span << /ActualText <FEFF{actual}> >> BDC\nBT\n");
            Style? previous=null;
            foreach (int i in PdfText.VisualOrder(text,starts,out _))
            {
                var piece=line.Pieces[i];
                var style=piece.Style;
                if (style!=previous)
                {
                    string name=fontName(style.Face);
                    ops.Append($"{style.Color.Operators()} k {name} {N(style.Size)} Tf\n");
                    previous=style;
                }
                if (style.Face<0)
                {
                    ops.Append($"1 0 0 1 {N(x)} {N(y)} Tm <01> Tj\n");
                    x+=piece.Width;
                }
                foreach (var glyph in piece.Glyphs)
                {
                    string code=faces[style.Face].Code(glyph.Id,glyph.Text);
                    ops.Append($"1 0 0 1 {N(x+glyph.OffsetX*style.Size)} {N(y+glyph.OffsetY*style.Size)} Tm <{code}> Tj\n");
                    x+=glyph.Advance*style.Size;
                }
                if (piece.Text==" ") x+=extra;
            }
            return ops.Append("ET\nEMC").ToString();
        }
    }
}
