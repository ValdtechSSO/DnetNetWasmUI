# ADR-0003: Localization without ResourceManager or named cultures

- **Status:** accepted (2026-12-06)

## Context

Dnet.Blazor resolves control text from embedded `.resx` catalogs (`IStringLocalizer`, `ResourceManager`)
and formats with `CultureInfo` (`es-ES` default; English and regional variants). Measured in the Phase 1
spike on NetWasm 0.16 / NwUi 0.19, in the browser:

- `CultureInfo.GetCultureInfo("es-ES")` throws `CultureNotFoundException` ("Only the invariant culture is
  supported in globalization-invariant mode").
- `Assembly.GetManifestResourceNames()` returns no resources: NetWasm deploys none.

NetWasm documents named cultures as outside its current profile (on its roadmap).

## Decision

- The catalog `.resx` files are vendored (ADR-0002) and turned into static tables by
  `tools/Dnet.NetWasm.LocalizationGen` (desktop .NET): sorted keys + Spanish + English arrays, binary
  search at run time. Same keys, placeholders and fallback rules: English for an `en` culture when
  translated, Spanish otherwise, the key itself when unknown.
- Culture data (separators, group sizes, first day of week, date/time patterns, month and day names,
  genitive forms) is generated from desktop .NET for 15 cultures (`es-ES`, `es-MX`, `es-AR`, `es-CL`,
  `es-CO`, `es-PE`, `es-US`, `es-419`, `en-US`, `en-GB`, `en-AU`, `en-CA`, `en-IE`, `en-NZ`, `en-IN`).
  `DnetCulture` formats numbers and dates with .NET custom pattern semantics, including .NET's genitive
  month rule; unit tests compare it with `CultureInfo` for every culture, date and format exercised.
- Another `es-*`/`en-*` name keeps its name and uses its language's first culture's formats
  (`IsApproximation = true`); other languages are rejected without changing the selection, as in Dnet.Blazor.
- `DnetLocalizer` holds the culture in a signal: text and formats read inside reactive bindings update in
  place on `SetCulture`, without rebuilding components or resetting their state (Dnet.Blazor's
  `DnetLocalizationObserver` + `StateHasChanged`). One instance per app via `Services.AddDnet()`; without a
  registration components use an immutable Spanish fallback.
- The generator has a `--check` mode for CI; generated files are committed.

## Consequences

- Adding a culture means adding its name to the generator and regenerating; the data comes from the build
  machine's ICU (recorded in environment.md).
- When NetWasm ships named-culture support this ADR should be revisited.
