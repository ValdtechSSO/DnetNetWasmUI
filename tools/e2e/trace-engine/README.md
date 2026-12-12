# Trace engine benchmark: NetWasm and Blazor WebAssembly

The trace viewer's engine (`samples/TraceViewer.Engine`) is plain C#: it reads a `.nettrace` file and answers the views. This
benchmark runs that same code in one browser on three builds and reports download size and times:

| Build | What |
|---|---|
| NetWasm AOT | `dotnet publish samples/TraceViewer.Engine -c Release`: the module the viewer opens in its worker |
| Blazor WASM, default Release | `blazor/` published in Release (trimmed, Mono interpreter, the runtime Microsoft ships) |
| Blazor WASM, AOT | `blazor/` published in Release with `RunAOTCompilation=true` |

The results and what makes the comparison unequal are in
[docs/migration/performance.md](../../../docs/migration/performance.md#trace-engine-netwasm-and-blazor-webassembly-2026-12-10).

## Run it

```bash
tools/e2e/trace-engine/run.sh
```

It publishes the three builds into `artifacts/trace-engine/`, records a 90 s trace of the Storefront workload there if there is
none yet (about 150 MiB, not committed: `artifacts/` is ignored), and measures the bundled sample trace and the long one. The
tables are printed and written to `artifacts/trace-engine/report.md`; every sample is in `results.json`. Options after the
command go to `bench.mjs` (`--runs 20`, `--steady 20`, `--range 15000`, `--chromium <path>`; those are the defaults, with
Playwright's Chromium).

It needs the pinned .NET SDK, Node.js, Playwright's Chromium (the browser tests install it) and, for the AOT publish, the
`wasm-tools` workload:

```bash
sudo dotnet workload install wasm-tools
```

Where the system SDK cannot be changed, install the workload into a copy of the SDK and name that `dotnet` for the two Blazor
publishes:

```bash
TRACE_ENGINE_DOTNET=/path/to/sdk-copy/dotnet tools/e2e/trace-engine/run.sh
```

## What is here

| File | What |
|---|---|
| `blazor/TraceEngine.Blazor.csproj` | A Blazor WebAssembly app with no components that compiles the engine's four files as they are. It is not in `DnetNetWasm.slnx`: the solution builds with the NetWasm SDK alone, and this project needs the Blazor packages and the workload. |
| `blazor/Exports.cs` | The engine's operations with .NET's `[JSExport]`. Each one only calls the engine's own export. |
| `blazor/NetWasmJSExport.cs` | An attribute named as NetWasm's `[JSExport("name")]`, so `samples/TraceViewer.Engine/Exports.cs` compiles unchanged. |
| `blazor/wwwroot/index.html`, `page/netwasm.html` | Each build's page: it starts the runtime and hands the engine's operations to the measuring code. |
| `page/bench-page.mjs` | The measuring code, the same file for every build. |
| `bench.mjs` | Serves the builds, drives Chromium over the DevTools protocol (no npm packages), checks that every build gave the same answers and prints the tables. |
| `run.sh` | Publishes, records and runs. |

## What is measured

Every run starts a new Chromium process with an empty profile and opens one build's page, so nothing is cached. The page does
what the viewer's worker does:

1. **Runtime ready**: from the start of the navigation until the engine's first call (`reset`) has returned.
2. **Read**: the time inside `feed` for the whole file, in 4 MiB slices. Slicing the file is not counted.
3. **Build profile**: `finish`.
4. **Whole trace** and **range**: `select` + `flame` (1,200 px wide) + `hotMethods` + `tree` (5,000 rows), first for all the trace
   and then for 15 s in its middle. A trace shorter than 30 s uses a sixth of itself.
5. **Warm**: the same two selections and `timeline` (400 slices) 20 more times, taking the median; then the chunks once more
   while the reader is at the end of the trace and ignores them, which is what handing 4 MiB to C# costs without reading it;
   and the same file read and built a second time in the same page.

Builds take turns run by run; the first round is a discarded warm-up. The report gives the median and the 95th percentile
(nearest rank) of the 20 measured runs. Download size is what one page load asked the server for, raw and with Brotli quality 11
as `tools/size-report.mjs` computes it. The server compresses nothing and runs on the same machine, so the times hold no
network.

The page fingerprints every answer (FNV-1a over the arrays' bytes) and `bench.mjs` fails when two builds disagree.
