using System.Text;

namespace Dnet.Docling;

// Each list item owns its continuation lines, including any nested blocks.
// Only direct paragraph children of a tight list lose their paragraph tags.
internal sealed class MarkdownHtml(StringBuilder output,IReadOnlyList<DocumentBlock> blocks,MarkdownInline? parent,bool trusted,bool filterTags,bool extendedAutolinks)
{
    internal readonly MarkdownInline InlineText = new(blocks,parent,trusted,filterTags,extendedAutolinks);

    internal void List(ref int index,bool embedImages,int depth)
    {
        var marker = MarkdownReader.Marker(blocks[index].Text);
        bool ordered = marker.Symbol is '.' or ')';
        output.Append(ordered ? "<ol" : "<ul");
        if (ordered && marker.Start != 1) output.Append(" start=\"").Append(marker.Start).Append('"');
        output.Append('>');

        bool loose = false;
        int first = index;
        var children = new List<(DoclingDocument Content,string Checkbox)>();
        for (; index < blocks.Count && blocks[index].Kind == BlockKind.ListItem; index++)
        {
            var block = blocks[index];
            string raw = block.Text;
            var (column,symbol,_) = MarkdownReader.Marker(raw);
            if (symbol != marker.Symbol) break;
            if (index > first && block.BlankBefore) loose = true;
            var lines = raw.Split('\n');
            for (int j = 0; j < lines.Length; j++)
            {
                string line = lines[j];
                int remove = j == 0 ? Math.Min(column,line.Length) : Math.Min(column,line.Length-line.TrimStart(' ','\t').Length);
                // An under-indented paragraph continuation keeps its original
                // indentation so it cannot start a nested list.
                lines[j] = j != 0 && remove < column ? line : line[remove..];
            }
            string body = string.Join("\n",lines);
            string checkbox = "";
            if (body.Length >= 3 && body[0] == '[' && body[1] is ' ' or 'x' or 'X' && body[2] == ']' &&
                (body.Length == 3 || char.IsWhiteSpace(body[3])))
            {
                checkbox = trusted
                    ? "<input "+(body[1] == ' ' ? "" : "checked=\"\" ")+"disabled=\"\" type=\"checkbox\"> "
                    : "<input type=\"checkbox\" disabled"+(body[1] == ' ' ? "" : " checked")+"> ";
                body = body[3..].TrimStart();
            }
            var child = MarkdownReader.Read(body);
            if (child.Blocks.Skip(1).Any(b => b.BlankBefore)) loose = true;
            children.Add((child,checkbox));
        }
        index--;
        foreach (var (child,checkbox) in children)
        {
            output.Append("<li>").Append(checkbox);
            child.WriteHtml(output,embedImages,depth+1,InlineText,!loose,trusted);
            output.Append("</li>");
        }
        output.Append(ordered ? "</ol>" : "</ul>");
    }

    internal void Quote(string raw,bool embedImages,int depth)
    {
        var lines = raw.Split('\n');
        for (int j = 0; j < lines.Length; j++)
        {
            string line = lines[j].TrimStart(' ','\t');
            if (!line.StartsWith('>') && line.TrimEnd().Trim('=').Length == 0) lines[j] = "\\"+line;
            if (line.StartsWith('>')) lines[j] = line[(line.Length > 1 && line[1] is ' ' or '\t' ? 2 : 1)..];
        }
        output.Append("<blockquote>");
        MarkdownReader.Read(string.Join("\n",lines)).WriteHtml(output,embedImages,depth+1,InlineText,false,trusted);
        output.Append("</blockquote>");
    }

    internal void Code(string source)
    {
        var (body,info) = MarkdownReader.Code(source);
        output.Append("<pre><code");
        if (info.Length > 0) output.Append(" class=\"language-").Append(Inline.Encode(info)).Append('"');
        output.Append('>').Append(Inline.Encode(body));
        if (body.Length > 0) output.Append('\n');
        output.Append("</code></pre>");
    }

    internal static string[] Alignment(string source)
    {
        int start = source.IndexOf('\n');
        if (start < 0) return [];
        int end = source.IndexOf('\n',start+1);
        string rule = source[(start+1)..(end < 0 ? source.Length : end)].Trim().Trim('|');
        return rule.Split('|').Select(cell => cell.Trim() switch
        {
            [':',..,':'] => "center", [':',..] => "left", [..,':'] => "right", _ => ""
        }).ToArray();
    }
}
