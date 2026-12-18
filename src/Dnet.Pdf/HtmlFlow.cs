using System.Net;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>Typesets balanced HTML fragments with local CSS, static TrueType faces and optional RGB images.
    /// Map CSS families (or @font-face URLs) to font indices. Supply images by exact src.
    /// No scripts, external stylesheets or network requests. See README for the supported subset.</summary>
    public static PdfDocument FromHtml(string html,IReadOnlyList<byte[]> fonts,PdfFlowOptions? options=null,
        IReadOnlyDictionary<string,int>? fontFamilies=null,IReadOnlyDictionary<string,PdfFlowImage>? images=null)
        => Compose(fonts,flow=>new HtmlFlow(flow,fontFamilies,images).Write(html),options);

    private sealed class HtmlFlow(PdfComposition flow,IReadOnlyDictionary<string,int>? families,
        IReadOnlyDictionary<string,PdfFlowImage>? images)
    {
        private sealed class Node(string tag,string raw)
        {
            internal readonly string Tag=tag;
            internal readonly string Raw=raw;
            internal readonly List<Node> Children=[];
            internal string Attr(string key)=>TextInputs.Attribute(Raw,key);
            internal string Plain() => Tag=="" ? Raw : Tag=="br" ? "\n" :
                Tag is "script" or "style" ? "" : string.Concat(Children.Select(c=>c.Plain()));
            internal Style Style=new();
        }

        private sealed record Style(int Font=0,double Size=12,PdfCmyk? Color=null,PdfAlignment Align=PdfAlignment.Left)
        {
            internal double After;
            internal double Grow=1;
            internal bool Before,Following,Flex,Hidden;
        }

        private readonly List<(string Selector,int Rank,Dictionary<string,string> Values)> rules=[];
        private readonly Dictionary<string,int> aliases=new(StringComparer.OrdinalIgnoreCase);
        private int work=8000000;

        internal void Write(string html)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(html);
            if (html.Length>1000000) throw Invalid();
            var root=new Node("body","body");
            var stack=new Stack<Node>();
            stack.Push(root);
            int nodes=0;
            for (int i=0;i<html.Length;)
            {
                if (++nodes>30000 || stack.Count>64) throw Invalid();
                if (html[i]!='<')
                {
                    int end=html.IndexOf('<',i);
                    if (end<0) end=html.Length;
                    stack.Peek().Children.Add(new("",WebUtility.HtmlDecode(html[i..end])));
                    i=end;
                    continue;
                }
                if (html.AsSpan(i).StartsWith("<!--",StringComparison.Ordinal))
                {
                    int end=html.IndexOf("-->",i+4,StringComparison.Ordinal);
                    if (end<0) throw Invalid();
                    i=end+3;
                    continue;
                }
                int j=i+1;
                char quote='\0';
                for (;j<html.Length;j++)
                {
                    char ch=html[j];
                    if (quote!='\0') { if (ch==quote) quote='\0'; }
                    else if (ch is '\'' or '"') quote=ch;
                    else if (ch=='>') break;
                }
                if (j==html.Length || j-i>8192) throw Invalid();
                string raw=html[(i+1)..j].Trim();
                i=j+1;
                if (raw.Equals("!doctype html",StringComparison.OrdinalIgnoreCase)) continue;
                bool empty=raw.EndsWith('/');
                if (empty) raw=raw[..^1].TrimEnd();
                string tag=raw.Split((char[]?)null,2)[0].ToLowerInvariant();
                if (tag.StartsWith('/'))
                {
                    if (stack.Count<=1 || stack.Pop().Tag!=tag[1..]) throw new InvalidDataException("Unbalanced HTML.");
                    continue;
                }
                if (tag.Length==0 || tag[0]=='!') throw Invalid();
                if (tag is "style" or "script")
                {
                    int end=html.IndexOf("</"+tag+">",i,StringComparison.OrdinalIgnoreCase);
                    if (end<0) throw Invalid();
                    if (tag=="style") Stylesheet(html[i..end]);
                    i=end+tag.Length+3;
                    continue;
                }
                if (tag is "meta" or "link" or "input" or "hr" or "base") continue;
                var node=new Node(tag,raw);
                stack.Peek().Children.Add(node);
                if (!empty && tag is not ("br" or "img")) stack.Push(node);
            }
            if (stack.Count!=1) throw new InvalidDataException("Unclosed HTML element.");
            ResolveStyle(root,new());
            Render(root);
        }

        private static Dictionary<string,string> Declarations(string source)
        {
            var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in source.Split(';'))
            {
                int i=part.IndexOf(':');
                if (i>0) values[part[..i].Trim()]=part[(i+1)..].Trim();
            }
            return values;
        }

        private static string Unquote(string value)=>value.Trim().Trim('\'','"');

        private void Stylesheet(string css)
        {
            foreach (string rule in css.Split('}'))
            {
                int split=rule.IndexOf('{');
                if (split<0) continue;
                var values=Declarations(rule[(split+1)..]);
                foreach (string token in rule[..split].Split(','))
                {
                    string key=token.Trim();
                    if (key=="@font-face" && values.TryGetValue("font-family",out var family) &&
                        values.TryGetValue("src",out var src) && src.StartsWith("url(",StringComparison.OrdinalIgnoreCase) &&
                        src.IndexOf(')') is int close && close>4 && families!=null &&
                        families.TryGetValue(Unquote(src[4..close]),out int index))
                        aliases[Unquote(family)]=index;
                    else if (key.Length>0)
                    {
                        if (rules.Count>=256 || key.Length>128) throw Invalid();
                        rules.Add((key,key[0]=='#' ? 3 : key[0]=='.' ? 2 : 1,values));
                    }
                }
            }
        }

        private static double Points(string value)
        {
            double factor=value.EndsWith("px",StringComparison.OrdinalIgnoreCase) ? .75 : 1;
            if (factor!=1 || value.EndsWith("pt",StringComparison.OrdinalIgnoreCase)) value=value[..^2];
            if (!double.TryParse(value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double n) ||
                !double.IsFinite(n)) throw new NotSupportedException("Expected a nonnegative CSS length in px or pt.");
            return n*factor;
        }

        private void ResolveStyle(Node node,Style parent)
        {
            string tag=node.Tag;
            if (tag=="") { node.Style=parent; return; }
            var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            string id=node.Attr("id");
            var classes=node.Attr("class").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            foreach (var (selector,_,properties) in rules.OrderBy(r=>r.Rank))
            {
                if ((work-=classes.Length+1)<0) throw Invalid();
                bool match=selector[0] switch
                {
                    '#' => id==selector[1..],
                    '.' => classes.Contains(selector[1..]),
                    _ => selector.Equals(tag,StringComparison.OrdinalIgnoreCase)
                };
                if (!match) continue;
                foreach (var pair in properties)
                {
                    if ((work-=pair.Value.Length+pair.Key.Length)<0) throw Invalid();
                    values[pair.Key]=pair.Value;
                }
            }
            foreach (var pair in Declarations(node.Attr("style"))) values[pair.Key]=pair.Value;
            string Css(string key)=>values.GetValueOrDefault(key,"");
            int font=parent.Font;
            foreach (string name in Css("font-family").Split(','))
            {
                string key=Unquote(name);
                if (aliases.TryGetValue(key,out int index) || families!=null && families.TryGetValue(key,out index))
                { font=index; break; }
            }
            if ((tag is "b" or "strong" || Css("font-weight") is "bold" or "700") &&
                families!=null && families.TryGetValue("bold",out int bold)) font=bold;
            double size=tag switch { "h1"=>24,"h2"=>20,"h3"=>16,_=>parent.Size };
            if (Css("font-size") is {Length:>0} fs) size=Points(fs);
            var align=Css("text-align") switch
            {
                "center"=>PdfAlignment.Center,"right"=>PdfAlignment.Right,"left"=>PdfAlignment.Left,
                "justify"=>PdfAlignment.Justify,_=>parent.Align
            };
            var color=parent.Color;
            if (Css("color") is {Length:7} hex && hex[0]=='#' &&
                int.TryParse(hex.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int rgb))
                color=new PdfCmyk(1-(rgb>>16)/255d,1-(rgb>>8&255)/255d,1-(rgb&255)/255d,0);
            var style=new Style(font,size,color,align)
            {
                After=Css("margin-bottom") is {Length:>0} gap ? Points(gap) : tag is "p" or "h1" or "h2" or "h3" ? 6 : 0,
                Before=Css("break-before")=="page" || Css("page-break-before")=="always",
                Following=Css("break-after")=="page" || Css("page-break-after")=="always",
                Flex=Css("display")=="flex" && Css("flex-direction")!="column",
                Hidden=tag is "head" or "title" or "template" || Css("display")=="none"
            };
            if (Css("flex-grow") is {Length:>0} grow) style.Grow=Points(grow);
            else if (Css("flex") is {Length:>0} flex) style.Grow=Points(flex.Split(' ')[0]);
            node.Style=style;
            if (style.Hidden) { node.Children.Clear();return; }
            foreach (var child in node.Children) ResolveStyle(child,style);
            node.Children.RemoveAll(c=>c.Style.Hidden);
        }

        private static bool Block(Node node) => node.Style.Flex || node.Tag is "body" or "html" or "div" or
            "section" or "article" or "main" or "header" or "footer" or "p" or "ul" or "ol" or "li" or
            "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "table" or "img";

        private void Render(Node node)
        {
            var style=node.Style;
            if (style.Before) flow.PageBreak();
            if (node.Tag=="img")
            {
                if (images==null || !images.TryGetValue(node.Attr("src"),out var image))
                    throw new NotSupportedException("Supply the local image by its src.");
                flow.Image(image);
            }
            else if (node.Tag=="table") Table(node);
            else if (style.Flex)
            {
                var cells=node.Children.Where(c=>c.Tag!="" || !string.IsNullOrWhiteSpace(c.Raw)).ToArray();
                if (cells.Length>0)
                    flow.Paragraph(new([],SpaceAfter:style.After){Table=new([cells.Select(c=>c.Plain().Trim()).ToArray()],
                        style.Size,style.Font,false){Borderless=true,HeaderRows=0,ColumnWeights=cells.Select(c=>c.Style.Grow).ToArray(),
                        Alignments=cells.Select(c=>c.Style.Align).ToArray()}});
            }
            else
            {
                var runs=new List<PdfTextRun>();
                void Flush()
                {
                    if (runs.Any(r=>!string.IsNullOrWhiteSpace(r.Text)))
                        flow.Paragraph(new(runs.ToArray(),style.Align,style.After,node.Tag is "h1" or "h2" or "h3"));
                    runs.Clear();
                }
                void Visit(Node child)
                {
                    if (Block(child)) { Flush(); Render(child); return; }
                    if (child.Tag is "" or "br")
                    {
                        string text=child.Tag=="br" ? "\n" : child.Raw.ReplaceLineEndings(" ").Replace('\t',' ');
                        runs.Add(new(text,child.Style.Font,child.Style.Size,child.Style.Color));
                    }
                    else foreach (var nested in child.Children) Visit(nested);
                }
                if (node.Tag=="li") runs.Add(new("- ",style.Font,style.Size));
                foreach (var child in node.Children) Visit(child);
                Flush();
            }
            if (style.Following) flow.PageBreak();
        }

        private void Table(Node node)
        {
            var rows=new List<Node>();
            int header=0;
            foreach (var child in node.Children)
            {
                if (child.Tag=="tr") rows.Add(child);
                if (child.Tag is "thead" or "tbody" or "tfoot")
                {
                    rows.AddRange(child.Children.Where(c=>c.Tag=="tr"));
                    if (child.Tag=="thead") header=rows.Count;
                }
            }
            if (rows.Count is <1 or >10000) throw Invalid();
            if (header==0 && rows[0].Children.Any(c=>c.Tag=="th")) header=1;
            var grid=new Dictionary<(int Row,int Column),string>();
            var spans=new List<(int,int,int,int)>();
            int width=0;
            for (int y=0;y<rows.Count;y++)
            {
                int x=0;
                foreach (var cell in rows[y].Children.Where(c=>c.Tag is "td" or "th"))
                {
                    while (grid.ContainsKey((y,x))) x++;
                    int Span(string key)=>cell.Attr(key) is {Length:>0} value ?
                        int.Parse(value,NumberStyles.None,CultureInfo.InvariantCulture) : 1;
                    int down=Span("rowspan"),across=Span("colspan");
                    if (down<1 || down>rows.Count-y || across<1 || across>64-x) throw Invalid();
                    if (down>1 || across>1) spans.Add((y,x,down,across));
                    for (int r=y;r<y+down;r++)
                        for (int c=x;c<x+across;c++)
                            if (grid.Count>=20000 || !grid.TryAdd((r,c),"")) throw Invalid();
                    grid[(y,x)]=cell.Plain().Trim();
                    x+=across;
                    width=Math.Max(width,x);
                }
            }
            if (width==0 || width*rows.Count>20000) throw Invalid();
            var data=Enumerable.Range(0,rows.Count).Select(r=>(IReadOnlyList<string>)Enumerable.Range(0,width)
                .Select(c=>grid.GetValueOrDefault((r,c),"")).ToArray()).ToArray();
            flow.Paragraph(new([],SpaceAfter:node.Style.After){Table=new(data,node.Style.Size,node.Style.Font)
                {HeaderRows=header,Spans=spans}});
        }
    }
}
