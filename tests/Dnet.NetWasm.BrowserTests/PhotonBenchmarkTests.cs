using System.Runtime.InteropServices;
using System.Text.Json;

namespace Dnet.NetWasm.BrowserTests;

public sealed class PhotonBenchmarkTests
{
    private sealed class PhotonBenchmarkFactAttribute : FactAttribute
    {
        public PhotonBenchmarkFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DNET_PHOTON_BENCHMARK") != "true")
                Skip = "Run tools/e2e/photon/run.sh to publish both engines and collect timings.";
        }
    }

    [PhotonBenchmarkFact]
    public async Task Editor_workflow_matches_Photon_033()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
        var raw = await page.EvaluateAsync<string>("async () => JSON.stringify(await (await import('./editor.mjs')).compareWorkflow())");
        using var document = JsonDocument.Parse(raw);
        var rows = document.RootElement;
        Assert.Equal(14, rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            Assert.True(row.GetProperty("fileSize").GetInt32() > 0);
            foreach (var key in new[] { "rust", "netwasm" })
            {
                var samples = row.GetProperty("samples").GetProperty(key);
                Assert.Equal(10, samples.GetArrayLength());
                foreach (var sample in samples.EnumerateArray())
                {
                    var total = sample.GetProperty("totalMs").GetDouble();
                    Assert.True(total > 0);
                    Assert.Equal(total, sample.GetProperty("openMs").GetDouble() + sample.GetProperty("editMs").GetDouble()
                        + sample.GetProperty("exportMs").GetDouble(), 5);
                }
            }
        }
        var report = new { browser.Version, OS = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Rows = rows };
        var directory = Path.Combine(ShowcaseServer.FindRoot(), "artifacts", "photon");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "editor-workflow.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    [PhotonBenchmarkFact]
    public async Task Decoder_and_canvas_transfers_match_Photon_033()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
        var baseline = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DNET_PHOTON_BASELINE"));
        var raw = await page.EvaluateAsync<string>(
            "async before => JSON.stringify(await (await import('./transfers.mjs')).compare(before))", baseline);
        using var document = JsonDocument.Parse(raw);
        var rows = document.RootElement;
        Assert.Equal(18, rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            string[] engines = baseline ? ["rust", "netwasm", "before"] : ["rust", "netwasm"];
            foreach (var key in engines)
            {
                Assert.Equal(12, row.GetProperty("samples").GetProperty(key).GetArrayLength());
                var times = row.GetProperty("medians").GetProperty(key);
                Assert.InRange(times.GetProperty("kernelMs").GetDouble(), 0, times.GetProperty("roundTripMs").GetDouble());
            }
        }
        var report = new { browser.Version, OS = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Rows = rows };
        var directory = Path.Combine(ShowcaseServer.FindRoot(), "artifacts", "photon");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "transfers.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    [PhotonBenchmarkFact]
    public async Task Published_kernels_match_Photon_033_before_reporting_timings()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await browser.NewPageAsync();
        await page.GotoAsync(await ShowcaseServer.BaseUrlAsync());
        var raw = await page.EvaluateAsync<string>("async () => JSON.stringify(await (await import('./bench.mjs')).run())");
        using var document = JsonDocument.Parse(raw);
        var measurements = document.RootElement;
        Assert.Equal(68, measurements.GetProperty("parityCases").GetInt32());
        Assert.Equal(140, measurements.GetProperty("resizeParityCases").GetInt32());
        Assert.Equal(19, measurements.GetProperty("rows").GetArrayLength());

        Assert.Equal(1152, measurements.GetProperty("operationParityCases").GetInt32());
        var operations = measurements.GetProperty("operations").EnumerateArray().ToArray();
        Assert.Equal(34, operations.Length);
        Assert.Distinct(operations.Select(row => row.GetProperty("name").GetString()));
        var large = measurements.GetProperty("largeOperations").EnumerateArray().ToArray();
        Assert.Equal(14, large.Length);
        Assert.Distinct(large.Select(row => row.GetProperty("name").GetString()));
        Assert.Equal(325, measurements.GetProperty("colourParityCases").GetInt32());
        Assert.Equal(15, measurements.GetProperty("greyscaleReferenceCases").GetInt32());
        var colours = measurements.GetProperty("colours").EnumerateArray().ToArray();
        var largeColours = measurements.GetProperty("largeColours").EnumerateArray().ToArray();
        Assert.Equal(31, colours.Length);
        Assert.Equal(8, largeColours.Length);
        Assert.Distinct(colours.Select(row => row.GetProperty("name").GetString()));
        Assert.Distinct(largeColours.Select(row => row.GetProperty("name").GetString()));
        var greyscale = measurements.GetProperty("greyscale");
        Assert.Equal("selective_greyscale", greyscale.GetProperty("name").GetString());
        foreach (var engine in new[] { "rust", "netwasm" })
        {
            Assert.Equal(10, greyscale.GetProperty("samples").GetProperty(engine).GetArrayLength());
            var times = greyscale.GetProperty("medians").GetProperty(engine);
            Assert.True(times.GetProperty("kernelMs").GetDouble() >= 0);
            Assert.False(times.TryGetProperty("roundTripMs", out _));
        }
        var effectParity = measurements.GetProperty("effectParity");
        Assert.Equal(728, effectParity.GetProperty("exact").GetInt32());
        Assert.Equal(24, effectParity.GetProperty("oilCases").GetInt32());
        var ties = effectParity.GetProperty("tied").GetInt32();
        Assert.InRange(ties, 1, 16925);
        Assert.Equal(16926, effectParity.GetProperty("unique").GetInt32() + ties);
        Assert.InRange(effectParity.GetProperty("different").GetInt32(), 0, ties);
        var effects = measurements.GetProperty("effectRows").EnumerateArray().ToArray();
        var filters = measurements.GetProperty("filterRows").EnumerateArray().ToArray();
        var largeEffects = measurements.GetProperty("largeEffects").EnumerateArray().ToArray();
        Assert.Equal(25, effects.Length);
        Assert.Equal(17, filters.Length);
        Assert.Equal(41, largeEffects.Length);
        Assert.Distinct(effects.Concat(filters).Select(row => row.GetProperty("name").GetString()));
        Assert.Distinct(largeEffects.Select(row => row.GetProperty("name").GetString()));

        var remaining = measurements.GetProperty("remaining");
        Assert.Equal(371, remaining.GetProperty("parityCases").GetInt32());
        Assert.Equal(10, remaining.GetProperty("noiseReferenceCases").GetInt32());
        var helpers = remaining.GetProperty("rows").EnumerateArray().ToArray();
        var largeHelpers = remaining.GetProperty("largeRows").EnumerateArray().ToArray();
        var decoders = remaining.GetProperty("decoders").EnumerateArray().ToArray();
        Assert.Equal(29, helpers.Length);
        Assert.Equal(19, largeHelpers.Length);
        Assert.Equal(2, decoders.Length);
        Assert.Distinct(helpers.Select(row => row.GetProperty("name").GetString()));
        Assert.Distinct(largeHelpers.Select(row => row.GetProperty("name").GetString()));
        var failures = remaining.GetProperty("failures");
        foreach (var name in new[] { "add_noise_rand", "pink_noise" })
        {
            Assert.Equal("unreachable", failures.GetProperty(name).GetString());
            var noise = Assert.Single(helpers, row => row.GetProperty("name").GetString() == name);
            Assert.Equal(10, noise.GetProperty("samples").GetProperty("netwasm").GetArrayLength());
            Assert.False(noise.GetProperty("samples").TryGetProperty("rust", out _));
        }

        foreach (var row in operations.Concat(large).Concat(colours).Concat(largeColours)
            .Concat(helpers.Where(row => row.GetProperty("name").GetString() is not ("add_noise_rand" or "pink_noise")))
            .Concat(largeHelpers).Concat(decoders)
            .Concat(effects).Concat(filters).Concat(largeEffects))
        {
            foreach (var engine in new[] { "rust", "netwasm" })
            {
                Assert.Equal(10, row.GetProperty("samples").GetProperty(engine).GetArrayLength());
                var times = row.GetProperty("medians").GetProperty(engine);
                Assert.InRange(times.GetProperty("kernelMs").GetDouble(), 0, times.GetProperty("roundTripMs").GetDouble());
            }
        }

        Assert.Equal(72, measurements.GetProperty("codecCases").GetInt32());
        var exports = measurements.GetProperty("exports").EnumerateArray().ToArray();
        Assert.Equal(9, exports.Length);
        foreach (var mime in new[] { "image/png", "image/jpeg", "image/webp" })
        {
            var matches = exports.Where(row => row.GetProperty("mime").GetString() == mime).ToArray();
            Assert.Equal(3, matches.Length);
            foreach (var row in matches)
            {
                Assert.True(row.GetProperty("fileSize").GetInt32() > 0);
                foreach (var engine in new[] { "rust", "netwasm" })
                    Assert.Equal(10, row.GetProperty("samples").GetProperty(engine).GetArrayLength());
            }
        }

        var directory = Path.Combine(ShowcaseServer.FindRoot(), "artifacts", "photon");
        Directory.CreateDirectory(directory);
        var report = new { browser.Version, OS = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(), Measurements = measurements };
        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}
