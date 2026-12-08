namespace Dnet.NetWasm.BrowserTests;

/// <summary>Opens showcase pages in a fresh browser context and records console errors and failed requests.</summary>
internal sealed class Showcase : IAsyncDisposable
{
    private readonly IPlaywright playwright;
    private readonly IBrowser browser;

    private readonly string? readySelector;

    private Showcase(IPlaywright playwright, IBrowser browser, IPage page, string baseUrl, string? readySelector)
    {
        this.playwright = playwright;
        this.browser = browser;
        this.readySelector = readySelector;
        Page = page;
        BaseUrl = baseUrl;
        page.Console += (_, message) => { if (message.Type == "error") Errors.Add("console: " + message.Text); };
        page.PageError += (_, error) => Errors.Add("page: " + error);
        page.RequestFailed += (_, request) => Errors.Add("request failed: " + request.Url);
        page.Response += (_, response) => { if (response.Status >= 400) Errors.Add($"HTTP {response.Status}: {response.Url}"); };
    }

    public IPage Page { get; }

    public string BaseUrl { get; }

    public List<string> Errors { get; } = [];

    internal static string DefaultBrowser => Environment.GetEnvironmentVariable("DNET_NETWASM_BROWSER") ?? "chromium";

    internal static async Task<Showcase> OpenAsync(string path, string theme = "light", string lang = "es", string? browserName = null, int width = 1280, int height = 900,
        string? timezoneId = null, string? readySelector = null, bool nativeScrollbars = false, string basePath = "/")
    {
        var baseUrl = await ShowcaseServer.BaseUrlAsync(basePath);
        var playwright = await Playwright.CreateAsync();
        var type = (browserName ?? DefaultBrowser) switch
        {
            "firefox" => playwright.Firefox,
            "webkit" => playwright.Webkit,
            _ => playwright.Chromium,
        };
        var browser = await type.LaunchAsync(new() { Headless = true, IgnoreDefaultArgs = nativeScrollbars ? ["--hide-scrollbars"] : null });
        var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = width, Height = height }, ReducedMotion = ReducedMotion.Reduce, TimezoneId = timezoneId });
        var page = await context.NewPageAsync();
        var showcase = new Showcase(playwright, browser, page, baseUrl, readySelector);
        await showcase.GotoAsync(path, theme, lang);
        return showcase;
    }

    internal async Task GotoAsync(string path, string theme = "light", string lang = "es")
    {
        var separator = path.Contains('?') ? "&" : "?";
        await Page.GotoAsync($"{BaseUrl}{path}{separator}theme={theme}&lang={lang}");
        try
        {
            if (readySelector is null)
            {
                await WaitReadyAsync();
                await Page.Locator("main.dnet-desktop-content > :not([data-dnet-host=spinner])").First.WaitForAsync(new() { Timeout = 30_000 });
            }
            else
            {
                await Page.Locator(readySelector).First.WaitForAsync();
            }
            await Page.EvaluateAsync("document.fonts.ready.then(() => true)");
        }
        catch (TimeoutException e)
        {
            var html = await Page.EvaluateAsync<string>("document.body.innerHTML.slice(0, 1500)");
            throw new TimeoutException($"{e.Message}\nURL: {Page.Url}\nErrors: {string.Join("; ", Errors)}\nBody: {html}", e);
        }
    }

    /// <summary>
    /// Waits for app.mjs to start the showcase. A locator, not WaitForFunction: a polled function is a string that the deployed
    /// showcase's Content Security Policy refuses to evaluate.
    /// </summary>
    internal Task WaitReadyAsync() =>
        Page.Locator("html[data-showcase-ready='true']").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });

    /// <summary>Errors other than the external web font (the sample loads Roboto from Google Fonts; offline runs may block it).</summary>
    internal IReadOnlyList<string> AppErrors => Errors.Where(e => !e.Contains("fonts.googleapis.com") && !e.Contains("fonts.gstatic.com")).ToList();

    public async ValueTask DisposeAsync()
    {
        await browser.DisposeAsync();
        playwright.Dispose();
    }
}
