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

    // The base HTML blocks chapter predates tagfilter. Only the tag
    // delimiters change. In particular the block still consumes blank lines.
    [Theory]
    [InlineData("<script type=\"text/javascript\">\nlet x = 1\n\nx++\n</script>", "ok", "<p>ok</p>")]
    [InlineData("<style\n  type=\"text/css\">\nx {}\n\ny {}\n</style>", "ok", "<p>ok</p>")]
    [InlineData("<style\n  type=\"text/css\">\n\nstill raw", "", "")]
    [InlineData("<STYLE>b{color:red}</STYLE>", "*next*", "<p><em>next</em></p>")]
    [InlineData("<Script>\nx\n</Script>1. *still raw*", "", "")]
    public void Html_block_tagfilter_preserves_block_boundaries(string block,string tail,string suffix)
    {
        var doc = Read(block+"\n"+tail);
        string filtered = block.Replace("<","&lt;")+"\n"+suffix;
        string original = block+"\n"+suffix;
        Assert.Equal(filtered,doc.ToTrustedGfmHtml());
        Assert.Equal(filtered,doc.ToTrustedGfmHtml(extendedAutolinks:false));
        Assert.Equal(original,doc.ToTrustedGfmHtml(filterTags:false));
        Assert.Equal(original,doc.ToTrustedGfmHtml(filterTags:false,extendedAutolinks:false));
        Assert.DoesNotContain("<script",doc.ToHtml(),StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<style",doc.ToHtml(),StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("< https://docs.example.org >", "&lt; ", "https://docs.example.org", " &gt;", "")]
    [InlineData("http://docs.example.org", "", "http://docs.example.org", "", "")]
    [InlineData("user@docs.example.org", "", "user@docs.example.org", "", "mailto:")]
    public void Bare_addresses_require_extended_autolinks(string source,string before,string label,string after,string scheme)
    {
        var doc = Read(source);
        string linked = $"<p>{before}<a href=\"{scheme}{label}\">{label}</a>{after}</p>";
        string plain = $"<p>{before}{label}{after}</p>";
        Assert.Equal(linked,doc.ToTrustedGfmHtml());
        Assert.Equal(linked,doc.ToTrustedGfmHtml(filterTags:false));
        Assert.Equal(plain,doc.ToTrustedGfmHtml(extendedAutolinks:false));
        Assert.Equal(plain,doc.ToTrustedGfmHtml(filterTags:false,extendedAutolinks:false));
        Assert.Equal("<article>"+linked+"</article>",doc.ToHtml());
    }

    [Fact]
    public void Both_extensions_work_together_and_survive_json_round_trip()
    {
        var input = Read("<script>x</script>\n\nmail@docs.example.org");
        var copy = DocumentConverter.Convert(Encoding.UTF8.GetBytes(input.ToJson(true)),"copy.json");
        const string filtered = "&lt;script>x&lt;/script>\n";
        const string original = "<script>x</script>\n";
        const string link = "<p><a href=\"mailto:mail@docs.example.org\">mail@docs.example.org</a></p>";
        const string plain = "<p>mail@docs.example.org</p>";
        Assert.Equal(filtered+link,copy.ToTrustedGfmHtml());
        Assert.Equal(original+link,copy.ToTrustedGfmHtml(filterTags:false));
        Assert.Equal(filtered+plain,copy.ToTrustedGfmHtml(extendedAutolinks:false));
        Assert.Equal(original+plain,copy.ToTrustedGfmHtml(false,false));
        Assert.DoesNotContain("<script>",copy.ToHtml());
    }

    [Theory]
    [InlineData("https://bad_name.org/a.b.c")]
    [InlineData("www.example.o_rg")]
    [InlineData("http://a.bad_name.org:8080?q=a.b.c")]
    public void Bare_urls_reject_underscores_in_the_final_two_domain_labels(string url)
    {
        Assert.Equal("<p>"+url+"</p>",Read(url).ToTrustedGfmHtml());
        Assert.DoesNotContain("href=",Read(url).ToHtml());
    }

    [Fact]
    public void Bare_host_check_leaves_subdomains_paths_and_explicit_links_alone()
    {
        const string allowed = "https://sub_domain.example.org/path_a?q=b_c";
        Assert.Equal($"<p><a href=\"{allowed}\">{allowed}</a></p>",Read(allowed).ToTrustedGfmHtml());
        Assert.Contains("href=",Read("<https://bad_name.org>").ToTrustedGfmHtml(extendedAutolinks:false));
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
    public void Cmark_conventions_are_opt_in_and_apply_inside_containers()
    {
        var doc = Read("> ****outer****\n\n- [x] ok\n\n~~~cs\ncode\n~~~");
        string html = doc.ToTrustedCmarkGfmHtml();
        Assert.Contains("<blockquote><p><strong>outer</strong></p>",html);
        Assert.Contains("<input type=\"checkbox\" checked=\"\" disabled=\"\">",html);
        Assert.Contains("<pre lang=\"cs\"><code>code",html);
        Assert.Contains("<strong><strong>outer</strong></strong>",doc.ToTrustedGfmHtml());
        Assert.Contains("<strong>b</strong>",Read("**x *a **b** c* d**").ToTrustedCmarkGfmHtml());
        Assert.Contains("&lt;script>",Read("<script>x</script>").ToTrustedCmarkGfmHtml());
        Assert.Throws<InvalidOperationException>(() => DocumentConverter.Convert("text"u8.ToArray(),"file.txt").ToTrustedCmarkGfmHtml());
    }

    [Fact]
    public void Nested_markup_has_a_finite_export_limit()
    {
        var doc = Read(new string('>',256)+" <b>x</b>");
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;",doc.ToHtml());
        Assert.Equal(32,doc.ToHtml().Split("<blockquote>").Length-1);
    }
}
