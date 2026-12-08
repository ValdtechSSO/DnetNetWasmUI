# Infinite Table browser benchmark with NetWasm AOT

The adapter targets Infinite Table's benchmark at `743e496aae56aeacdac13fe3409a9586fafd8f98` and the
Dnet.NetWasm grid at `40a5c68`. Use a separate checkout for the upstream benchmark.

```sh
bench_dir=$(mktemp -d)
git clone https://github.com/infinite-table/datagrid-performance-comparison.git "$bench_dir"
git -C "$bench_dir" checkout 743e496aae56aeacdac13fe3409a9586fafd8f98
integration="$PWD/tools/e2e/infinite-grid"
git -C "$bench_dir" apply "$integration/upstream.patch"
cp "$integration/netwasm-1m.tsx" "$bench_dir/src/pages/benchmark/"
dotnet publish "$integration/GridComparison.csproj" -c Release
mkdir -p "$bench_dir/public/netwasm"
publish="$integration/bin/Release/net10.0-netwasm/publish"
cp -R "$publish/browser" "$publish/_content" "$bench_dir/public/netwasm/"
cd "$bench_dir"
npm ci
npm run benchmark:build
# macOS ARM64, using Chromium revision 1228 from the local Playwright cache
export BENCH_CHROMIUM="$HOME/Library/Caches/ms-playwright/chromium-1228/chrome-mac-arm64/Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing"
BENCH_HEADLESS=1 BENCH_SIZES=1m BENCH_RUN_ID=local-netwasm-1m npm run benchmark:run
# The two filtered scenarios fail their correctness check for NetWasm at 40a5c68.
# Keep that log, then finish just those scenarios with the other four grids.
BENCH_HEADLESS=1 BENCH_SIZES=1m BENCH_RUN_ID=local-netwasm-1m \
  BENCH_GRIDS=mui,ag-grid,tanstack,infinite npm run benchmark:run -- --grep 'updates-(low|high)-filtered'
```

All pages call upstream's `generateBenchData(1_000_000)` in Chromium. The adapter copies its values in
batches into typed .NET rows before timing mount. The setup checks an independent FNV-1a checksum over
the native rows against the upstream checksum and compares cell text. Mount timings exclude application
download, data generation, transfer and module initialization. The JS-heap metric excludes Wasm linear
memory and cannot establish total memory use across these runtimes.

The setup equalizes body heights within one pixel. NetWasm's adapter clicks the real header sort button,
uses the grid's own numeric and text sorting, and replaces changed rows through `SetRowDataAsync`.
The original grouped-update scenarios require ten department groups with a rendered salary sum.
Those scenarios run for Infinite Table and TanStack as upstream defines them. NetWasm's collapsed groups
do not render that aggregate, so its plain group-creation timing is not substituted.

The filtered scenarios require `salary >= 115000` for decimal salaries. At the pinned revision,
NetWasm's advanced numeric filter parses cell text with `int.TryParse`. Its viewport fails the
benchmark's data check. The second command reuses the saved five-grid calibration and preserves all
other results. Missing filtered timings for NetWasm mean a correctness failure. The same failure
remains at `130de60`. Later revisions compare decimal numbers ([compatibility](../../../docs/migration/compatibility.md)).
A unit case covers this filter (`An_advanced_number_filter_compares_decimal_salaries`). The filtered
scenarios have not been rerun in this harness since that change.

The patched position oracle accounts for NetWasm's bounded scroll surface. An absolute seek adds a
whole-row offset proportional to the thumb position. For the standard 24,000 px wheel test starting at
zero, native movement stays within the first 32,768 px page. The oracle computes expected rows from the
requested movement independently of rendered cell contents. Changing the gesture distance requires
reviewing that assumption. The four upstream grids use their original calibration and assertions.
The trace reader accepts Chromium 149's `args.frame_reporter` as well as the earlier
`args.chrome_frame_reporter` on the same `PipelineReporter` events. Trace categories, timing
boundaries and compositor state classifications match upstream.
