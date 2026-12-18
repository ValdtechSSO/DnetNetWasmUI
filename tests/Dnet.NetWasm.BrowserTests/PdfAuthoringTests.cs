namespace Dnet.NetWasm.BrowserTests;

public sealed class PdfAuthoringTests
{
    private sealed class AuthoringTheoryAttribute : TheoryAttribute
    {
        public AuthoringTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_PDF_AUTHORING_TESTS")!="true")
                Skip="Run tools/e2e/pdf-wasm/run.sh against the AOT authoring module.";
        }
    }

    [AuthoringTheory]
    [InlineData("chromium")]
    [InlineData("webkit")]
    public async Task Recalculate_xfa_and_reopen_native_print_output(string engine)
    {
        using var playwright=await Playwright.CreateAsync();
        await using var browser=await playwright[engine].LaunchAsync();
        var page=await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
        var font=File.ReadAllBytes(Path.Combine(ShowcaseServer.FindRoot(),"src/Dnet.Docling.Rendering/LiberationSansRegular.ttf"));
        var table=new byte[1872];
        "mft1"u8.CopyTo(table);
        table[8]=3;
        table[9]=4;
        table[10]=2;
        var profile=ImagePrecision.LabProfiles.Profile(0x434D594B,(0x42324130,table));
        await page.EvaluateAsync("""
            async () => {
                const trustedXfa = { clientRate: amount => (Number(amount) * 1.25).toFixed(2) };
                window.pdf = await (await import('./browser/PdfAuthoring.mjs')).open({ modules: { trustedXfa } });
            }
            """);
        await page.EvaluateAsync("data => { window.face = Uint8Array.from(atob(data), c => c.charCodeAt(0)); }",
            Convert.ToBase64String(font));
        Assert.Equal("Título & PDF 1 ii 1 9",await page.EvaluateAsync<string>("() => pdf.dossier()"));
        double median = await page.EvaluateAsync<double>("""
            () => {
                const samples = [];
                for (let i = 0; i < 7; i++) {
                    const start = performance.now();
                    const result = pdf.dossier();
                    samples.push(performance.now() - start);
                    if (result !== "Título & PDF 1 ii 1 9") throw new Error("Unstable PDF round trip");
                }
                return samples.sort((a, b) => a - b)[3];
            }
            """);
        Assert.InRange(median, 0, 250);
        Assert.Equal("12 0 1 1",await page.EvaluateAsync<string>("() => pdf.profiles(face)"));
        Assert.Equal("3 1",await page.EvaluateAsync<string>("() => pdf.mixedFlow(face)"));
        Assert.Equal("2 1",await page.EvaluateAsync<string>("() => pdf.htmlFlow(face)"));
        Assert.Equal("0 True 1999 2 1 80000",await page.EvaluateAsync<string>("() => pdf.medium(face)"));
        string windowed=await page.EvaluateAsync<string>("() => pdf.windowed(face)");
        Assert.Matches(@"^6 [0-9]{1,6} 255 Αθήνα$",windowed);
        Assert.InRange(int.Parse(windowed.Split(' ')[1]),1,128*1024);
        Assert.Equal("Αθήνα 21",await page.EvaluateAsync<string>("() => pdf.xfa(face)"));
        Assert.Equal("67.00 83.75",await page.EvaluateAsync<string>("() => pdf.calculations()"));
        Assert.Equal("Original 97 | Original 42",await page.EvaluateAsync<string>("() => pdf.rebuild(face)"));
        Assert.Equal("Invoice 42",await page.EvaluateAsync<string>(
            "data => pdf.press(face,Uint8Array.from(atob(data), c => c.charCodeAt(0)))",Convert.ToBase64String(profile)));
        Assert.Equal("Recovered",await page.EvaluateAsync<string>("() => pdf.sourceGlyphs(face)"));
        Assert.Equal("38.50",await page.EvaluateAsync<string>("""
            async () => {
                const { evaluateXfa } = await import('./xfa-worker.mjs');
                let request = pdf.scriptStep("start"," 7 ");
                const policy = { authorize: (source, target) => target.startsWith("order[0].") };
                for (let i=0; i<5; i++) {
                    const reply = await evaluateXfa(request,policy);
                    request = "require" in reply ? pdf.scriptStep("require",reply.require)
                        : pdf.scriptStep("accept",reply.value);
                }
                return request;
            }
            """));
        Assert.Equal("3|2|4|9|13|7|9",await page.EvaluateAsync<string>("""
            async () => {
                const { evaluateXfa }=await import('./xfa-worker.mjs');
                const target="invoice[0].row[1].total[0]";
                const fields={"invoice[0].rate[0]":"7","invoice[0].row[0].qty[0]":"4",
                    "invoice[0].row[1].qty[0]":"9",[target]:null};
                const source="const group=this.parent; return [$form.invoice.nodes.length,group.instanceManager.count,"+
                    "this.resolveNode('row[-1].qty').rawValue,group.all.item(1).qty.rawValue,"+
                    "xfa.form.resolveNodes('$form.invoice.row[*].qty').reduce((n,x)=>n+Number(x.rawValue),0),"+
                    "this.resolveNode('rate').rawValue,this.resolveNode('$.parent.qty').rawValue].join('|');";
                const response=await evaluateXfa(JSON.stringify({source,fields,target}),{authorize:s=>s===source});
                return response.value;
            }
            """));
        Assert.Equal("XFA script not authorized|undefined:undefined|Timeout|AbortError|0",
            await page.EvaluateAsync<string>("""
                async () => {
                    const { evaluateXfa } = await import('./xfa-worker.mjs');
                    const run = async (source,options) => {
                        const request=JSON.stringify({ source, target:"test[0]", fields:{"test[0]":null} });
                        try { return (await evaluateXfa(request,options)).value; }
                        catch (e) { return e.name==="AbortError" ? e.name : e.message; }
                    };
                    const trusted={authorize:()=>true};
                    const denied=await run("return 3;");
                    const globals=await run("return typeof document + ':' + typeof window;",trusted);
                    const timeout=await run("while(true){}",{ ...trusted,timeoutMs:200 });
                    const controller=new AbortController();
                    const task=run("while(true){}",{ ...trusted,signal:controller.signal });
                    controller.abort();
                    return [denied, globals, timeout, await task, document.querySelectorAll("iframe").length].join("|");
                }
                """));
        Assert.Equal("1506.00|$1,506.00",await page.EvaluateAsync<string>("""
            async data => {
                const { evaluateXfa } = await import('./xfa-worker.mjs');
                let request = pdf.acroStep(Uint8Array.from(atob(data), c => c.charCodeAt(0)), " 10 ", true);
                const policy = { authorize: (_,target,activity,model) => model==="AcroForm" };
                let display;
                for (let i=0;i<5;i++) {
                    const reply = await evaluateXfa(request,policy);
                    if (JSON.parse(request).activity==="Format") display=reply.value;
                    request = pdf.acroStep(new Uint8Array(),reply.value,!reply.rejected);
                }
                return request+"|"+display;
            }
            """,Convert.ToBase64String(CompositionFixtures.OrderForm())));
        Assert.Equal("edited",await page.EvaluateAsync<string>(
            "data => pdf.editRegions(Uint8Array.from(atob(data), c => c.charCodeAt(0)),face)",
            Convert.ToBase64String(CompositionFixtures.RegionPage())));
        Assert.Equal("MAD Accepted unicode",await page.EvaluateAsync<string>(
            "data => pdf.repairForm(Uint8Array.from(atob(data), c => c.charCodeAt(0)),face)",
            Convert.ToBase64String(CompositionFixtures.MissingAppearances())));
        Assert.Equal("blue",await page.EvaluateAsync<string>(
            "data => pdf.filteredArtwork(Uint8Array.from(atob(data), c => c.charCodeAt(0)))",
            Convert.ToBase64String(CompositionFixtures.FilteredParts())));
        Assert.Equal("A17-1-1.pdf A17-1-2.pdf batch.pdf",await page.EvaluateAsync<string>("""
            async ([data,library,opened,clicked,closed]) => {
                const { evaluateAcrobatSequence } = await import('./xfa-worker.mjs');
                const request = pdf.sequenceStep(Uint8Array.from(atob(data), c=>c.charCodeAt(0)), "");
                const options = {
                    authorize:(source,target,activity,model,context)=>model==="AcrobatSequence" && context.page===0 &&
                        ((activity==="Open" && target==="JavaScript/Setup" && source===library) ||
                         (activity==="PageOpen" && target==="Page/0/O" && source===opened) ||
                         (activity==="MouseUp" && target==="Page/0/Widget/0/A" && source===clicked && context.field==="order.save") ||
                         (activity==="PageClose" && target==="Page/0/C" && source===closed)),
                    trustedFunctions:{exportPage:"extractPages",saveCopy:"saveAs"}
                };
                try {
                    await evaluateAcrobatSequence(request,{...options,authorize:(s)=>s!==closed});
                    return "denial ignored";
                } catch (e) { if (!e.message.includes("not authorized")) throw e; }
                const first = await evaluateAcrobatSequence(request,options);
                const second = await evaluateAcrobatSequence(request,options);
                if (first!==second || document.querySelector("iframe")) return "leak";
                return pdf.sequenceStep(new Uint8Array(),second);
            }
            """,new[]{Convert.ToBase64String(CompositionFixtures.ActionSequence()),CompositionFixtures.LibraryScript,
                CompositionFixtures.PageScript,CompositionFixtures.ButtonScript,CompositionFixtures.CloseScript}));
        Assert.Equal("11xfdf1",await page.EvaluateAsync<string>("""
            async ([data,approved]) => {
                const { evaluateAcrobat } = await import('./xfa-worker.mjs');
                const request=pdf.automationStep(Uint8Array.from(atob(data), c => c.charCodeAt(0)), "");
                const commands=await evaluateAcrobat(request,{authorize:(source,target,activity,model) =>
                    model==="Acrobat" && activity==="Open" && target==="OpenAction" && source===approved});
                return pdf.automationStep(new Uint8Array(),commands);
            }
            """,new[]{Convert.ToBase64String(CompositionFixtures.Automation()),CompositionFixtures.BatchScript}));
        Assert.Equal("blocked",await page.EvaluateAsync<string>("""
            async () => {
                const { evaluateAcrobat } = await import('./xfa-worker.mjs');
                const run=(source,options)=>evaluateAcrobat(JSON.stringify({
                    model:"Acrobat",target:"OpenAction",activity:"Open",pages:2,source
                }),options);
                const ok={authorize:()=>true};
                const trusted=code=>"app.trustedFunction(()=>{ app.beginPriv(); "+code+" app.endPriv(); })();";
                for (const [source,policy] of [
                    [trusted("this.print();"),undefined],
                    ["this.print();",ok], ["app.beginPriv();",ok],
                    ["saveCopy(this,'test.pdf');",ok],
                    ["saveCopy(this,'test.pdf');",{...ok,trustedFunctions:{saveCopy:"launchURL"}}],
                    ["saveCopy({},'test.pdf');",{...ok,trustedFunctions:{saveCopy:"saveAs"}}],
                    ["app.trustedFunction(()=>{ app.beginPriv(); this.print(); })();",ok],
                    [trusted("this.saveAs('../a.pdf');"),ok],
                    [trusted("this.print({nEnd:2});"),ok],
                    [trusted("app.execMenuItem('Launch');"),ok],
                    ["while(true){}",{...ok,timeoutMs:100}]
                ]) {
                    try { await run(source,policy); return source; } catch {}
                }
                const [copy]=JSON.parse(await run("saveCopy(this,'copy.pdf');",{
                    ...ok,trustedFunctions:{saveCopy:"saveAs"}
                }));
                if (copy.operation!=="saveAs" || copy.name!=="copy.pdf") return "binding";
                const [cmd]=JSON.parse(await run(trusted("app.execMenuItem('Print');"),ok));
                return cmd.operation==="print" && cmd.last===1 && !document.querySelector("iframe") ? "blocked" : "leak";
            }
            """));
        Assert.Equal("42|true|true",await page.EvaluateAsync<string>("""
            async () => {
                const { evaluateXfa } = await import('./xfa-worker.mjs');
                const options={authorize:()=>true, answers:[{message:"Apply?",title:"Test",icon:2,buttons:2,reply:4}]};
                const xfa=await evaluateXfa(JSON.stringify({
                    target:"row[0].total[0]", fields:{"row[0].total[0]":null,"row[0].qty[0]":"21"},
                    source:"if (xfa.host.messageBox('Apply?','Test',2,2) === 4) this.rawValue = " +
                        "this.getField('qty').value + Number(this.parent.resolveNode('qty').rawValue);"
                }),options);
                const run=(source,value)=>evaluateXfa(JSON.stringify({
                    model:"AcroForm",target:"qty",fields:{qty:value},source,activity:"Validate"
                }),options);
                const range=await run("AFRange_Validate(true,1,true,99);","100");
                const decimal=await run("AFNumber_Keystroke(2,0);","123.456");
                return [xfa.value,range.rejected,decimal.rejected].join("|");
            }
            """));
        Assert.Contains("BEHIND",await page.EvaluateAsync<string>(
            "data => pdf.composition(Uint8Array.from(atob(data),c=>c.charCodeAt(0)),face)",
            Convert.ToBase64String(CompositionFixtures.Layers())));
        await page.EvaluateAsync("() => pdf.close()");
    }
}
