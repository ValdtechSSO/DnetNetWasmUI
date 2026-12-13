using System.Text;
using Dnet.Docling;

namespace Dnet.NetWasm.UnitTests;

public sealed class DoclingGfmTests
{
    private static DoclingDocument Read(string markdown) =>
        DocumentConverter.Convert(Encoding.UTF8.GetBytes(markdown),"example.md");

    [Fact]
    public void Delimiters_escapes_code_and_breaks_keep_their_own_scope()
    {
        var doc = Read("***Uno*** and **dos *tres*** \\*literal\\* `a **b**` `` c ` d ``  \n~old~ ~~~raw~~~\nsoft");
        string html = doc.ToHtml();
        Assert.Contains("<em><strong>Uno</strong></em>",html);
        Assert.Contains("<strong>dos <em>tres</em></strong>",html);
        Assert.Contains("*literal* <code>a **b**</code> <code>c ` d</code><br>",html);
        Assert.Contains("<del>old</del> ~~~raw~~~\nsoft",html);
        Assert.Contains("Uno and dos tres *literal* a **b** c ` d",doc.ToPlainText());
    }

    [Fact]
    public void References_balance_parentheses_and_do_not_create_nested_links()
    {
        var doc = Read("[**Open**][Next] and [here](docs/a_(b).md \"Go\")\n\n[next]: https://example.org/a?q=1&b=2 \"Page\"");
        Assert.Contains("<a href=\"https://example.org/a?q=1&amp;b=2\" title=\"Page\"><strong>Open</strong></a>",doc.ToHtml());
        Assert.Contains("<a href=\"docs/a_(b).md\" title=\"Go\">here</a>",doc.ToHtml());
        Assert.Equal("Open and here",doc.ToPlainText());
        Assert.DoesNotContain("example.org",Assert.Single(doc.Chunk()).Text);
        Assert.DoesNotContain("href=",Read("[x](javascript:alert(1)) [y](javascript&#58;alert) `foo@bar.org`").ToHtml());
        Assert.DoesNotContain("<script",Read("<script>alert(1)</script>").ToHtml());
    }

    [Fact]
    public void Autolinks_distinguish_mail_and_trailing_punctuation()
    {
        string html = Read("Contact first.last+mark@site.org. (www.site.org/a_(b)) <https://site.org> example@bad-").ToHtml();
        Assert.Contains("href=\"mailto:first.last+mark@site.org\"",html);
        Assert.Contains("href=\"http://www.site.org/a_(b)\"",html);
        Assert.Contains("href=\"https://site.org\"",html);
        Assert.DoesNotContain("mailto:example",html);
    }

    [Fact]
    public void Markdown_tables_render_aligned_inline_cells_and_single_column_continuations()
    {
        var doc = Read("Name | Cost\n:-- | --:\n**A** | 4\nB\n> Note");
        Assert.Equal(["B",""],doc.Blocks[0].Rows[2]);
        Assert.Contains("<thead><tr><th align=\"left\">Name</th><th align=\"right\">Cost</th>",doc.ToHtml());
        Assert.Contains("<td align=\"left\"><strong>A</strong></td>",doc.ToHtml());
        Assert.Contains("<blockquote><p>Note</p></blockquote>",doc.ToHtml());
        Assert.Equal(doc.ToHtml(),DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"restored.json").ToHtml());
    }

    [Fact]
    public void Ordered_lists_nested_tasks_and_code_blocks_have_semantic_html()
    {
        const string input = "3. First\n   - [x] Child\n4. Second\n\n---\n\n    a < b\n\n```cs\nConsole.WriteLine();\n```";
        var doc = Read(input);
        Assert.Contains("<ol start=\"3\"><li>First\n<ul><li><input",doc.ToHtml());
        Assert.Contains("Child</li></ul></li><li>Second</li></ol><hr",doc.ToHtml());
        Assert.Contains("<pre><code>a &lt; b\n</code></pre>",doc.ToHtml());
        Assert.Contains("<code class=\"language-cs\">Console.WriteLine();",doc.ToHtml());
        Assert.Equal(2,doc.Blocks.Count(b => b.Kind == BlockKind.Code));
    }

    [Fact]
    public void Loose_lists_preserve_paragraphs_and_references_across_nested_containers()
    {
        const string input = "- first\n  continuation\n\n  more\n- [last][key]\n\n> quoted\nsecond\n\n> separate\n\n[key]: /target";
        var doc = Read(input);
        string html = doc.ToHtml();
        Assert.Contains("<ul><li><p>first\ncontinuation</p><p>more</p></li><li><p><a href=\"/target\">last</a></p></li></ul>",html);
        Assert.Contains("<blockquote><p>quoted\nsecond</p></blockquote><blockquote><p>separate</p></blockquote>",html);
        Assert.Equal(html,DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"copy.json").ToHtml());
        Assert.Contains("<p>one</p>",Read("- one\n\n- two").ToHtml());
    }

    [Fact]
    public void Raw_html_and_image_sources_require_explicit_trust_even_after_json_import()
    {
        var doc = Read("<div onclick=\"run()\">*content*</div>\n\n![**alt**](https://example.org/a.png)\n\n<script>x</script>");
        foreach (var copy in new[] { doc, DocumentConverter.Convert(Encoding.UTF8.GetBytes(doc.ToJson(true)),"copy.json") })
        {
            Assert.DoesNotContain("<div",copy.ToHtml(true));
            Assert.DoesNotContain("<img",copy.ToHtml(true));
            Assert.DoesNotContain("<script",copy.ToHtml(true));
            Assert.Contains("<div onclick=\"run()\">*content*</div>",copy.ToTrustedGfmHtml());
            Assert.Contains("<img src=\"https://example.org/a.png\" alt=\"alt\">",copy.ToTrustedGfmHtml());
            Assert.Contains("&lt;script>",copy.ToTrustedGfmHtml());
            Assert.Contains("<script>",copy.ToTrustedGfmHtml(filterTags:false));
        }
        Assert.Throws<InvalidOperationException>(() => DocumentConverter.Convert("text"u8.ToArray(),"file.txt").ToTrustedGfmHtml());
        Assert.Empty(Read("![alt](data:image/png;base64,%%%)").Images);
    }

    [Fact]
    public void Named_entities_and_non_ascii_destinations_are_decoded_once()
    {
        var doc = Read("[caf&eacute; &ngE;](<docs/mañana (é).md>) &amp;lt; [a [b](inner)](outer)");
        Assert.Contains("docs/ma%C3%B1ana%20(%C3%A9).md",doc.ToHtml());
        Assert.Contains("café ≧̸ &lt;",doc.ToPlainText());
        Assert.Contains("[a <a href=\"inner\">b</a>](outer)",doc.ToHtml());
        Assert.DoesNotContain("href=",Read("https://example.org").ToTrustedGfmHtml(extendedAutolinks:false));
        Assert.DoesNotContain("href=",Read("[x](javascript&colon;alert%281%29)").ToHtml());
    }

    [Fact]
    public void Nested_markup_has_a_finite_export_limit()
    {
        var doc = Read(new string('>',256)+" <b>x</b>");
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;",doc.ToHtml());
        Assert.Equal(32,doc.ToHtml().Split("<blockquote>").Length-1);
    }
}
