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

Open http://localhost:8767 and choose **Open the sample trace**, or drop a Nettrace v4 or v6 file (`.nettrace` or
`.nettrace.gz`). The viewer detects the format automatically. To record a single .NET process, run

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
| `samples/TraceViewer.Engine` | `NetTraceReader` streams [Nettrace v4](https://github.com/microsoft/perfview/blob/main/src/TraceEvent/EventPipe/NetTraceFormat_v5.md) and [v6](https://github.com/microsoft/perfview/blob/main/src/TraceEvent/EventPipe/NetTraceFormat.md). `TraceData` keeps samples, a prefix tree of stacks and the methods' address ranges. `Profile` resolves addresses and builds the call tree. These files compile for desktop .NET and WebAssembly. `Exports.cs` provides the JavaScript interface. |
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

- Each profile covers one .NET process. If v6 thread records identify multiple processes contributing to the profile,
  the viewer reports this so that method addresses and GC statistics stay separate.
- CPU views use `Microsoft-DotNETCore-SampleProfiler` events. The reader skips v6 correlation labels and counts events from
  other providers without decoding arbitrary payloads.
- Method names come from the trace's own rundown events, so managed frames resolve without symbol files; native frames are not in
  these traces.

## Reader tests

The [reader tests](../../tests/Dnet.NetWasm.UnitTests/NetTraceReaderTests.cs) use the bundled v4 recording and construct v6
blocks for compressed and uncompressed events, thread and metadata resets, late method resolution and malformed input.

```bash
dotnet test tests/Dnet.NetWasm.UnitTests -c Release --filter FullyQualifiedName~NetTraceReaderTests
```
