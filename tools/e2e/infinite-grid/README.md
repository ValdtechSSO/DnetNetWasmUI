# Infinite Table browser benchmark with NetWasm AOT

The adapter targets Infinite Table's benchmark at `1e5e92efd850c1b2d0eb06bd0f887345ec6abe1a` with the WASM memory diagnostics. Use a separate checkout for the upstream benchmark.

```sh
bench_dir=$(mktemp -d)
git clone https://github.com/infinite-table/datagrid-performance-comparison.git "$bench_dir"
git -C "$bench_dir" checkout 1e5e92efd850c1b2d0eb06bd0f887345ec6abe1a
export NEXT_PUBLIC_NETWASM_REVISION="$(git rev-parse --short HEAD) AOT"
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
BENCH_HEADLESS=1 BENCH_SIZES=1m BENCH_RUN_ID=full-comparison npm run benchmark:run
```

All pages call upstream's `generateBenchData(1_000_000)` in Chromium. The adapter copies its values in
batches into typed .NET rows before timing mount. The setup checks an independent FNV-1a checksum over
the native rows against the upstream checksum and compares cell text. Mount timings exclude application
download, data generation, transfer and module initialization. The upstream report records JS heap and Wasm memory diagnostics separately.

The setup equalizes body heights within one pixel. NetWasm's adapter clicks the real header sort button,
uses the grid's own numeric and text sorting, and replaces changed rows through `SetRowDataAsync`.
The two grouped scenarios display ten collapsed departments and check the visible sum of salaries.
NetWasm uses the same keyed grid setup for both update modes. By default the grouped adapter passes
only replacements to `UpdateRowsByKeyAsync`. To compare both APIs on the same production build:

```sh
export BENCH_HEADLESS=1 BENCH_SIZES=1m BENCH_SCENARIOS=updates-low-grouped,updates-high-grouped
BENCH_NETWASM_UPDATE_MODE=full BENCH_RUN_ID=grouped-full npm run benchmark:run
BENCH_NETWASM_UPDATE_MODE=keyed BENCH_RUN_ID=grouped-keyed npm run benchmark:run
```

The filtered scenarios require `salary >= 115000` for decimal salaries. Earlier baselines (`40a5c68`,
`130de60`) failed this check because the advanced numeric filter parsed cell text with `int.TryParse`.
Current revisions compare decimal numbers ([compatibility](../../../docs/migration/compatibility.md)),
covered by `An_advanced_number_filter_compares_decimal_salaries`, and both filtered scenarios now pass
in the single full `benchmark:run` invocation above.

The patched position oracle accounts for NetWasm's bounded scroll surface. An absolute seek adds a
whole-row offset proportional to the thumb position. For the standard 24,000 px wheel test starting at
zero, native movement stays within the first 32,768 px page. The oracle computes expected rows from the
requested movement independently of rendered cell contents. Changing the gesture distance requires
reviewing that assumption. The four upstream grids use their original calibration and assertions.
The trace reader accepts Chromium 149's `args.frame_reporter` as well as the earlier
`args.chrome_frame_reporter` on the same `PipelineReporter` events. Trace categories, timing
boundaries and compositor state classifications match upstream.
