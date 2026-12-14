namespace Dnet.NetWasm.BrowserTests;

public sealed class DnetIndexedDbTests
{
    private sealed class DatabaseTheoryAttribute : TheoryAttribute
    {
        public DatabaseTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_INDEXEDDB_TESTS") != "true")
                Skip = "Run tools/e2e/indexeddb/test.sh against its AOT publish.";
        }
    }

    private static async Task<IPage> OpenAsync(IBrowser browser)
    {
        var context = await browser.NewContextAsync(new() { IsMobile = true, HasTouch = true });
        await ContentSecurityPolicy.ApplyAsync(context, ContentSecurityPolicy.Strict);
        var page = await context.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync() + "/");
        await StartAsync(page);
        return page;
    }

    private static Task StartAsync(IPage page) =>
        page.EvaluateAsync("async () => { window.app = await (await import('./browser/IndexedDbSmoke.mjs')).open(); }");

    [DatabaseTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Rows_survive_reload_and_duplicate_batches_roll_back(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await OpenAsync(browser);
        Assert.Equal(3, await page.EvaluateAsync<int>("app.insert()"));
        await page.ReloadAsync();
        await StartAsync(page);
        Assert.Equal("José", await page.EvaluateAsync<string>("app.query()"));
        Assert.Equal("DB_DELETED", await page.EvaluateAsync<string>("app.change()"));
        Assert.Equal(3, await page.EvaluateAsync<int>("app.insert()"));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }

    [DatabaseTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Native_and_typed_writes_commit_or_roll_back_together(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await OpenAsync(browser);
        Assert.Equal(17, await page.EvaluateAsync<int>("app.atomic(new ArrayBuffer(17))"));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }

    [DatabaseTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Simultaneous_databases_and_external_keys_are_independent(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await OpenAsync(browser);
        Assert.Equal("Lia", await page.EvaluateAsync<string>("app.independent()"));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }

    [DatabaseTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Reads_and_updates_a_preexisting_camel_case_record_in_place(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await OpenAsync(browser);
        await page.EvaluateAsync("""
            () => new Promise((resolve, reject) => {
                const request = indexedDB.open('oldLeague', 1);
                request.onupgradeneeded = () => {
                    const store = request.result.createObjectStore('player', { keyPath: 'id', autoIncrement: true });
                    store.createIndex('name', 'name', { unique: true });
                    store.add({ id: 42, name: 'Júlia', score: 8, teams: ['A'] });
                };
                request.onerror = () => reject(request.error);
                request.onsuccess = () => { request.result.close(); resolve(); };
            })
            """);
        Assert.Equal("Júlia", await page.EvaluateAsync<string>("app.legacy()"));
        Assert.Equal("1,42,Júlia,9,A", await page.EvaluateAsync<string>("""
            () => new Promise((resolve, reject) => {
                const request = indexedDB.open('oldLeague');
                request.onerror = () => reject(request.error);
                request.onsuccess = () => {
                    const db = request.result;
                    const rows = db.transaction('player').objectStore('player').getAll();
                    rows.onerror = () => reject(rows.error);
                    rows.onsuccess = () => {
                        const [row] = rows.result;
                        resolve([rows.result.length, row.id, row.name, row.score, ...row.teams].join(','));
                    };
                    db.close();
                };
            })
            """));
    }

    [DatabaseTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Version_changes_preserve_data_and_prune_only_on_request(string browserName)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright[browserName].LaunchAsync();
        var page = await OpenAsync(browser);
        const string schema = """
            () => new Promise((resolve, reject) => {
                const request = indexedDB.open('migrations');
                request.onerror = () => reject(request.error);
                request.onsuccess = () => {
                    const db = request.result;
                    const store = db.transaction('roster').objectStore('roster');
                    resolve([db.version, ...db.objectStoreNames, ...store.indexNames,
                        store.indexNames.contains('score') && store.index('score').unique].join(','));
                    db.close();
                };
            })
            """;
        Assert.Equal("Mia", await page.EvaluateAsync<string>("app.migrate()"));
        Assert.Equal("2,archive,roster,id,score,true", await page.EvaluateAsync<string>(schema));
        Assert.Equal(7, await page.EvaluateAsync<int>("app.prune()"));
        Assert.Equal("3,roster,id,false", await page.EvaluateAsync<string>(schema));
        Assert.Empty(await ContentSecurityPolicy.ViolationsAsync(page));
    }
}
