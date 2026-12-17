namespace Dnet.Pdf;

/// <summary>Top-down packed RGB8 image with a display width in points, optional right alignment and text gutter.</summary>
public sealed record PdfFlowImage(int Width,int Height,byte[] Rgb,double DisplayWidth,bool Right=false,double Gap=6);

/// <summary>Rectangular text cells in reading order. Width is shared equally by the columns.</summary>
public sealed record PdfFlowTable(IReadOnlyList<IReadOnlyList<string>> Rows,double Size=10,int FontIndex=0,bool RepeatHeader=true);

public sealed partial class PdfDocument
{
    private sealed partial class RichFlow
    {
        private void PlaceTable(PdfFlowTable table)
        {
            if (table.Rows.Count is <1 or >10000 || table.Rows[0].Count is <1 or >64 ||
                (long)table.Rows.Count*table.Rows[0].Count>20000) throw Invalid();
            int count=table.Rows[0].Count;
            double cell=width/count;
            if (cell<=6) throw new ArgumentException("Table columns are too narrow.");
            (List<Line>[] Cells,double Height) Prepare(IReadOnlyList<string> row)
            {
                if (row.Count!=count) throw new ArgumentException("Expected a rectangular table.");
                var cells=new List<Line>[count];
                for (int i=0;i<count;i++)
                    cells[i]=Wrap(new PdfParagraph([new(row[i],table.FontIndex,table.Size)]),cell-6);
                return (cells,cells.Max(lines=>lines.Sum(l=>l.Height))+6);
            }
            void Draw((List<Line>[] Cells,double Height) row)
            {
                if (--items<0 || row.Height>remaining) throw new ArgumentException("Row exceeds the available height.");
                double left=page.Margin+column*(width+page.Gutter),top=page.Margin+remaining;
                int index=doc.PageCount-1;
                var ops=new StringBuilder("0.4 w 0.4 G\n");
                foreach (var lines in row.Cells)
                {
                    ops.Append($"{N(left)} {N(top-row.Height)} {N(cell)} {N(row.Height)} re S\n");
                    double y=top-3;
                    foreach (var line in lines)
                    {
                        if (line.Pieces.Count!=0)
                            ops.Append(LineOperators(line,PdfAlignment.Left,left+3,y-line.Size,f=>FontName(index,f))).Append('\n');
                        y-=line.Height;
                    }
                    left+=cell;
                }
                doc.Paint(index,ops.ToString());
                remaining-=row.Height;
            }
            var header=Prepare(table.Rows[0]);
            if (table.Rows.Count==1)
            {
                if (header.Height>remaining) NextColumn();
                Draw(header);
                return;
            }
            for (int i=1;i<table.Rows.Count;i++)
            {
                var row=Prepare(table.Rows[i]);
                bool first=i==1;
                if (row.Height+(first ? header.Height : 0)>remaining)
                {
                    NextColumn();
                    if (!first && table.RepeatHeader) Draw(header);
                }
                if (first) Draw(header);
                Draw(row);
            }
        }
    }
}
