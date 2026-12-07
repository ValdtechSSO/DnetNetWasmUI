# ADR-0001: Target repository, projects and component model

- **Status:** accepted for the preview (2026-12-06)
- **Context:** The plan (§3, §4) requires the Blazor library to stay untouched and asks for few projects,
  separating browser-only code only when it is incompatible with tests or prerendering.

## Decision

- The port lives in its own approved repository, `ValdtechSSO/DnetNetWasmUI`, on branch
  `migration/netwasm-ui`. `ValdtechSSO/DnetBlazor` is only read: its sources are vendored with
  provenance (ADR-0002) and its sample is run from a separate clone for baselines and parity checks.
- Projects:
  - `src/Dnet.NetWasm` — `netstandard2.1` + `NwUi` (the template's choice): components, localization,
    the stylesheet asset. Usable from `net10.0-netwasm` apps, `net10.0` tests and prerendering. Since
    ADR-0011 it also targets `net10.0`, for the `DateOnly`/`TimeOnly` pickers.
  - `src/Dnet.NetWasm.Themes` — the six themes as opt-in stylesheet assets (no code).
  - `samples/Dnet.NetWasm.Showcase` — the AOT demo, `net10.0-netwasm`, ported pages with the Blazor
    sample's routes, ids and copy.
  - `samples/Dnet.NetWasm.Minimal` — a package consumer (no project references).
  - `tests/Dnet.NetWasm.UnitTests` — xUnit + `NwUi.Testing` (in-memory DOM) on desktop .NET.
  - `tests/Dnet.NetWasm.BrowserTests` — Playwright against the published showcase, plus computed-style
    parity with the running Blazor sample.
- No `Dnet.NetWasm.Core`, `.Browser` or `.CompatibilityTests` yet: nothing so far needs a browser-only
  `[JSImport]` in the library (the framework's `GetRect`, `OnResize`, `Focus`, `Portal`, `OnDocument` cover
  batch 1 and the overlay spike). They are created when a component needs them (overlay measuring,
  ImageEditor). Update (Phase 8): the image editor's browser side is the `net10.0-netwasm` package
  `Dnet.NetWasm.ImageEditor`, the only `[JSImport]` code so far (ADR-0014).
- Components are written in C# against the public `NetWasm.UI.Html` API: one root element per component
  with the same classes, attributes and ARIA as the Razor markup; `Prop<T>` for parameters a parent can
  change; `Signal<T>` for two-way state (controlled) with `DefaultValue` (uncontrolled) and
  `ValueChanged`; `Action`/`Action<T>` for events; `Slot`/`Slot<T>` for render fragments; caller
  attributes through `Attributes` + `Splat`. Namespaces mirror Dnet.Blazor (`Dnet.NetWasm.Components.<Family>`).
- No reflection: enum values map to CSS class names through explicit `switch` expressions (no
  `Enum.ToString()`/`Enum.IsDefined`), and undefined values throw `ArgumentOutOfRangeException` as
  Dnet.Blazor does.

## Consequences

- One package (`Dnet.NetWasm`) plus an optional theme package; apps reference `NwUi.Browser` themselves,
  as NetWasm.UI requires.
- Where Dnet.Blazor renders zero or several root nodes (Spinner) the component renders inside a
  `display: contents` host (documented in compatibility.md).
