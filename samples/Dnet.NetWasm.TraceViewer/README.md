# Trace Viewer

A viewer for .NET performance traces that runs in the browser: drop a `.nettrace` file (what `dotnet-trace collect` and EventPipe
write) and see where the time went. Nothing is uploaded: a C# engine, compiled ahead of time to WebAssembly, reads the file in a
Web Worker.

It is a prototype, and an application built with the library rather than a demo page: the interface is NetWasm.UI with Dnet
components (`DnetButton`, `DnetPillTabs`, `DnetSlideToggle`, `DnetVirtualize`, `BlgGrid`), in Spanish and English, with the Liquid
Glass themes.

It runs at https://datalnet.com/netwasm/trace-viewer/, deployed with the showcase (see *Deploy the showcase* in the
[root README](../../README.md)).

## Run it

```bash
dotnet publish samples/Dnet.NetWasm.TraceViewer -c Release
python3 tools/e2e/serve_static.py samples/Dnet.NetWasm.TraceViewer/bin/Release/net10.0-netwasm/publish 8767
```

Open http://localhost:8767 and choose **Open the sample trace**, or drop your own:

```bash
dotnet-trace collect --process-id <PID>
```

## What it shows

- **Activity by thread**: managed code, time outside it and garbage collection pauses along the trace. Drag to choose a time
  range; click a thread to see only that one. Every view follows.
- **Flame graph**: your code, the framework and the time outside managed code in different colours. Double-click zooms into a
  method, Ctrl or ⌘ + wheel zooms at the pointer, drag pans, and the search box dims everything that does not match.
- **Call tree**: top down, with the costliest path opened for you. Only the rows on screen are in the document.
- **Methods**: own and total time of every method in the selection, sortable and filterable.
- **Memory**: collections by generation, pauses, the heap after each collection and the types that allocate the most (when the
  trace has `GCAllocationTick` events: `dotnet-trace collect --profile gc-verbose`).
- **Inspector**: the selected method's time, who calls it and what it calls.

Times are thread time: a sample stands for the interval until the thread's next sample, and a sample taken outside managed code
hangs from a `[native code or waiting]` frame, as PerfView and `dotnet-trace convert` do.

## How it is built

| Project | What |
|---|---|
| `samples/TraceViewer.Engine` | The engine. `NetTraceReader` is a streaming reader for the Nettrace format (version 4); `TraceData` keeps the samples, the stacks as one prefix tree and the methods' address ranges; `Profile` resolves addresses, merges the stacks into a call tree stored in flat arrays and answers each view in one or two passes. No reflection, no dependencies. Those three files use no JavaScript interop, so they compile for any .NET runtime; `Exports.cs` is the `[JSExport]` side. |
| `samples/Dnet.NetWasm.TraceViewer` | The application: `TraceStore` (the state, as signals), the views in `Views/`, and `traceviewer.mjs`, which owns the worker and draws the three canvases (timeline, flame graph, heap). |
| `tools/Dnet.NetWasm.TraceSample` | The workload behind the sample trace, a simulated online shop, and `record.sh`, which records it. |

The file is read in 4 MiB slices and handed to the engine, so a trace is never in memory at once. The engine keeps what the views
need; a new time range or thread is a query to the worker, answered with typed arrays.

## Measurements

On the machine in docs/migration/environment.md (macOS, arm64), Chromium, Release publish:

| What | Result |
|---|---|
| Download, everything the app publishes except the sample trace | 710 KiB Brotli (`tools/size-report.mjs`): 436 KiB the application's Wasm, 99 KiB the engine's |
| Sample trace: 6.3 MiB, 50,210 events, 19,110 samples | read and analysed in 10–14 ms |
| A 90 s trace of the same workload: 145.3 MiB, 1,825,798 events, 778,769 samples, 15 threads | read and analysed in 96 ms; 152 ms from the drop to the workspace on screen |
| Recomputing the flame graph, the tree and the methods for a new time range, on that trace | 1.4 ms median, 2.1 ms at most, over 180 consecutive ranges |
| The engine alone in Node.js (V8), same 145.3 MiB trace | 53–66 ms to read, 17–32 ms to build the profile, about 130 MiB of resident memory |

Megabytes per second flatter the reader: most of a trace's bytes are the payloads of events the viewer does not need, which it
skips, so the figure depends on what the trace holds. Events are the steadier unit: about 30 million a second here. These are
single runs on one machine, not a benchmark. The repeated measurement, with the same engine files built for Blazor WebAssembly
(interpreter and AOT), is `tools/e2e/trace-engine/run.sh`; its results are in
[docs/migration/performance.md](../../docs/migration/performance.md#trace-engine-netwasm-and-blazor-webassembly-2026-12-10).

## Limits of the prototype

- Reads Nettrace version 4, the format .NET's EventPipe and `dotnet-trace collect` write. Any other version is reported as
  unsupported.
- Method names come from the trace's own rundown events, so managed frames resolve without symbol files; native frames are not in
  these traces.
- No unit or browser tests yet, and the sample is not deployed with the showcase.
