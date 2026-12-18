namespace Dnet.NetWasm.BrowserTests;

public sealed class PdfSdkTests
{
    private sealed class SdkTheoryAttribute : TheoryAttribute
    {
        public SdkTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_PDF_SDK")!="true")
                Skip="Run tools/e2e/pdf-sdk/run.sh against the distribution.";
        }
    }

    [SdkTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Read_only_workspace_keeps_original_and_cached_previews_private(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/pdf-sdk/")+"/");
        Assert.True(await page.EvaluateAsync<bool>("""
            async () => {
                const { createWorkspace, connectClient } = await import("./sdk/index.mjs");
                const input = new Uint8Array(await (await fetch("./original.pdf")).arrayBuffer());
                const room = await createWorkspace(input,{readOnly:true});
                const reader = connectClient(room.connect("Reader"));
                try {
                    const state = await reader.read();
                    if (state.pages !== 2 || state.role !== "viewer") return false;
                    for (const role of ["editor","reviewer"]) {
                        try { room.connect("Other",role); return false; }
                        catch (e) { if (e.message !== "Read-only workspace") throw e; }
                    }
                    try { await reader.commit(0,"no",{action:"rotate",page:0}); return false; }
                    catch (e) { if (e.message !== "Permission denied") throw e; }
                    const hit = await reader.find("Offer 123", 0, 2);
                    if (hit.page !== 0 || hit.boxes.length !== 2 || hit.revision !== 0) return false;
                    try { await reader.find("123", 0, 9); return false; }
                    catch (e) { if (e.message !== "Invalid search") throw e; }
                    const preview = await reader.render(0);
                    const saved = await reader.save();
                    preview.fill(0);
                    saved.fill(0);
                    await reader.render(0,2);
                    const again = await reader.save();
                    return (await reader.render(0))[0] === 137 && input[0] === 37 &&
                        again.length === input.length && input.every((x,i) => x === again[i]);
                } finally { reader.close(); room.close(); }
            }
            """));
    }

    [SdkTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Search_wraps_highlights_and_invalidates_after_edit(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(15000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/pdf-sdk/")+"/");
        await page.WaitForSelectorAsync("#viewer figure[aria-busy=false] img[src]");
        await page.FillAsync("#viewer #query","schedule");
        await page.PressAsync("#viewer #query","Enter");
        await Assertions.Expect(page.Locator("#viewer #page")).ToHaveTextAsync("2 / 2");
        await Assertions.Expect(page.Locator("#viewer mark")).ToHaveCountAsync(1);
        await page.FillAsync("#viewer #query","Offer 123");
        await page.ClickAsync("#viewer #find");
        await Assertions.Expect(page.Locator("#viewer mark")).ToHaveCountAsync(2);
        await page.FillAsync("#editor #text","456");
        await page.FillAsync("#editor #before","123");
        await page.ClickAsync("#editor #replace");
        await Assertions.Expect(page.Locator("#viewer #revision")).ToHaveTextAsync("Revision 1");
        await Assertions.Expect(page.Locator("#viewer mark")).ToHaveCountAsync(0);
        await page.ClickAsync("#viewer #find");
        await Assertions.Expect(page.Locator("#viewer #result")).ToHaveTextAsync("No matches");
    }

    [SdkTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Packaged_viewer_and_editor_share_revisions_and_keep_separate_navigation(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        var errors=new List<string>();
        page.PageError+=(_,message)=>errors.Add(message);
        page.SetDefaultTimeout(15000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/pdf-sdk/")+"/");
        await page.WaitForSelectorAsync("#viewer figure[aria-busy=false] img[src]");
        await Assertions.Expect(page.Locator("#viewer form")).ToBeHiddenAsync();
        await page.ClickAsync("#viewer #next");
        await Assertions.Expect(page.Locator("#viewer #page")).ToHaveTextAsync("2 / 2");
        await Assertions.Expect(page.Locator("#editor #page")).ToHaveTextAsync("1 / 2");
        await page.ClickAsync("#viewer #prev");
        await page.ClickAsync("#viewer #in");
        await Assertions.Expect(page.Locator("#viewer #scale")).ToHaveTextAsync("125%");
        await page.FillAsync("#editor #text","456");
        await page.FillAsync("#editor #before","123");
        await page.ClickAsync("#editor #replace");
        await Assertions.Expect(page.Locator("#viewer #revision")).ToHaveTextAsync("Revision 1");
        await page.FillAsync("#editor #text","Draft");
        await page.EvaluateAsync("""
            async () => {
              const change = {action:"comment",page:0,text:"<em>Check</em>",author:"Fake"};
              await demo.reviewer.commit(1,"a",change);
              await demo.reviewer.commit(1,"a",change);
            }
            """);
        await Assertions.Expect(page.Locator("#editor ol")).ToContainTextAsync("Ana · comment · <em>Check</em>");
        await Assertions.Expect(page.Locator("#editor ol em")).ToHaveCountAsync(0);
        await page.ClickAsync("#editor #comment");
        await Assertions.Expect(page.Locator("#editor [role=alert]")).ToContainTextAsync("Revision conflict");
        await Assertions.Expect(page.Locator("#editor #text")).ToHaveValueAsync("Draft");
        await page.ClickAsync("#editor button:text-is('Reply')");
        await Assertions.Expect(page.Locator("#viewer ol")).ToContainTextAsync("Ben · reply #2 · Draft");
        await page.ClickAsync("#editor button:text-is('Resolve')");
        await Assertions.Expect(page.Locator("#editor button:text-is('Reopen')")).ToBeVisibleAsync();
        await page.ClickAsync("#editor #rotate");
        await Assertions.Expect(page.Locator("#viewer #revision")).ToHaveTextAsync("Revision 5");
        await page.WaitForFunctionAsync("""
            () => document.querySelector('#viewer div').shadowRoot.querySelector('img').naturalWidth === 625
            """);
        var download=await page.RunAndWaitForDownloadAsync(()=>page.ClickAsync("#viewer #save"));
        var bytes=File.ReadAllBytes((await download.PathAsync())!);
        Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
        Assert.True(await page.EvaluateAsync<bool>("""
            async () => {
              const {reader,reviewer,editor,viewer,room} = demo;
              for (const client of [reader,reviewer]) {
                try { await client.commit(5,"x",{action:"rotate",page:0}); return false; }
                catch (error) { if (error.message !== "Permission denied") return false; }
              }
              const state = await reader.read();
              editor.dispose(); viewer.dispose(); reader.close(); reviewer.close(); room.close();
              return state.revision === 5 && !document.querySelector("#viewer div,#editor div");
            }
            """));
        Assert.Empty(errors);
    }

    [SdkTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Transferred_port_allows_review_without_owner_or_edit_privileges(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        page.SetDefaultTimeout(15000);
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync("/netwasm/pdf-sdk/")+"/");
        await page.WaitForSelectorAsync("#viewer figure[aria-busy=false] img[src]");
        await page.EvaluateAsync("""
            () => {
                const frame = document.createElement("iframe");
                frame.src = "./reviewer.html";
                frame.onload = () => frame.contentWindow.postMessage("review",location.origin,
                    [demo.room.connect("Sara","reviewer")]);
                document.body.append(frame);
            }
            """);
        var reviewer=page.FrameLocator("iframe");
        await reviewer.Locator("#text").FillAsync("Check amounts");
        await Assertions.Expect(reviewer.Locator("#rotate")).ToBeHiddenAsync();
        await reviewer.Locator("#comment").ClickAsync();
        await Assertions.Expect(page.Locator("#editor ol")).ToContainTextAsync("Sara · comment · Check amounts");
        await page.ClickAsync("#editor button:text-is('Resolve')");
        await Assertions.Expect(reviewer.Locator("ol")).ToContainTextAsync("Ben · resolve #1");
        await Assertions.Expect(reviewer.Locator("ol button")).ToHaveCountAsync(0);
        await page.EvaluateAsync("() => document.querySelector('iframe').remove()");
        await page.ClickAsync("#editor button:text-is('Reopen')");
        await Assertions.Expect(page.Locator("#viewer #revision")).ToHaveTextAsync("Revision 3");
        await page.EvaluateAsync("() => demo.room.close()");
    }
}
