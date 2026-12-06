using System.Text;
using System.Text.Json;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// Compares the computed styles of every ported component on each demo page with the Dnet.Blazor sample,
/// in the same browser, theme, language and viewport. Runs when DNET_BLAZOR_BASE_URL points at a running
/// Dnet.App.ClientSide (tests/Dnet.NetWasm.BrowserTests/run.sh --with-blazor starts one).
/// </summary>
public sealed class BlazorParityTests
{
    private static string? BlazorUrl => Environment.GetEnvironmentVariable("DNET_BLAZOR_BASE_URL")?.TrimEnd('/');

    // Component elements to pair up, in document order, inside each app's main content.
    private static readonly string[] Selectors =
    [
        ".dnet-button", ".dnet-button .dnet-button-icon", ".dnet-button .dnet-button-wrapper",
        ".dnet-badge", ".dnet-badge-indicator",
        ".dnet-skeleton", ".dnet-skeleton-content",
        ".dnet-slide-toggle", ".dnet-slide-toggle-track", ".dnet-slide-toggle-handle", ".dnet-slide-toggle-label",
    ];

    // Intrinsic size and paint. Widths of block elements depend on the page shell, so only these compare widths.
    private const string Script = """
        ([container, selectors]) => {
          const root = document.querySelector(container);
          const props = ['height','background-color','background-image','color','border-top-color','border-top-width','border-top-left-radius',
            'box-shadow','opacity','font-size','font-weight','line-height','padding-left','padding-top','backdrop-filter','animation-name','cursor'];
          const intrinsic = ['dnet-button','dnet-badge-indicator','dnet-slide-toggle-track','dnet-slide-toggle-handle','dnet-button-icon'];
          const out = {};
          for (const sel of selectors) {
            out[sel] = [...root.querySelectorAll(sel)].map(el => {
              const s = getComputedStyle(el);
              const v = Object.fromEntries(props.map(p => [p, s.getPropertyValue(p)]));
              if (intrinsic.some(c => el.classList.contains(c))) v.width = (Math.round(el.getBoundingClientRect().width * 2) / 2).toString();
              v.height = (Math.round(el.getBoundingClientRect().height * 2) / 2).toString();
              return v;
            });
          }
          return JSON.stringify(out);
        }
        """;

    public static TheoryData<string, string> Pages()
    {
        var data = new TheoryData<string, string>();
        foreach (var theme in new[] { "light", "dark", "liquid-glass", "liquid-glass-dark" })
        foreach (var page in new[] { "/Buttons", "/Badge", "/Skeleton", "/SlideToggle", "/Spinner" })
            data.Add(page, theme);
        return data;
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Components_compute_the_same_styles_as_Dnet_Blazor(string path, string theme)
    {
        if (!ShowcaseServer.Enabled || BlazorUrl is null) return;
        await using var s = await Showcase.OpenAsync(path, theme, "en");
        await s.Page.WaitForTimeoutAsync(500);
        var ours = await Collect(s.Page, "main.showcase-main");

        var blazor = await s.Page.Context.NewPageAsync();
        await OpenBlazorAsync(blazor, $"{BlazorUrl}{path}?theme={theme}&lang=en", theme);
        await blazor.EvaluateAsync("document.fonts.ready.then(() => true)");
        await blazor.WaitForTimeoutAsync(500);
        var theirs = await Collect(blazor, "main.dnet-desktop-content");

        var differences = new StringBuilder();
        foreach (var selector in Selectors)
        {
            var a = theirs[selector];
            var b = ours[selector];
            if (a.Count != b.Count)
            {
                differences.AppendLine($"{selector}: Dnet.Blazor has {a.Count}, Dnet.NetWasm has {b.Count}");
                continue;
            }

            for (var i = 0; i < a.Count; i++)
            foreach (var (prop, expected) in a[i])
            {
                b[i].TryGetValue(prop, out var actual);
                if (expected != actual) differences.AppendLine($"{selector}[{i}] {prop}: Blazor '{expected}' vs NetWasm '{actual}'");
            }
        }

        var report = differences.ToString();
        if (report.Length > 0)
        {
            var dir = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/parity");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"{path.Trim('/')}-{theme}.txt"), report);
        }

        Assert.True(report.Length == 0, $"{path} ({theme}) differs from Dnet.Blazor:\n{report}");
    }

    // The Blazor sample applies the theme after its first render; on a cold WASM start that can take a
    // while, so wait once more after a reload before giving up.
    private static async Task OpenBlazorAsync(IPage page, string url, string theme)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await page.GotoAsync(url);
                await page.Locator("main.dnet-desktop-content").WaitForAsync(new() { Timeout = 30_000 });
                // The sample applies light as an empty data-dnet-theme.
                var expected = theme == "light" ? "" : theme;
                await page.WaitForFunctionAsync($"document.documentElement.dataset.dnetTheme === '{expected}'", null, new() { Timeout = 15_000 });
                return;
            }
            catch (TimeoutException) when (attempt == 0)
            {
            }
        }
    }

    private static async Task<Dictionary<string, List<Dictionary<string, string>>>> Collect(IPage page, string container)
    {
        var json = await page.EvaluateAsync<string>(Script, new object[] { container, Selectors });
        return JsonSerializer.Deserialize<Dictionary<string, List<Dictionary<string, string>>>>(json)!;
    }
}
