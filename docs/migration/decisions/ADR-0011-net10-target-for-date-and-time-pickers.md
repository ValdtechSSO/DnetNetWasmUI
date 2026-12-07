# ADR-0011: The library also targets net10.0, for the date and time pickers

- **Status:** accepted (2026-12-06, the user's decision on B-16)

## Context

Dnet.Blazor's date and time pickers take and raise `DateOnly` and `TimeOnly`:
`DnetCalendar`, `DnetDatePicker`, `DnetDatePickerPanel`, `DnetDateRangePicker` and `DnetTimePicker` use them for
`Value`, `Min`, `Max`, `IsDateEnabled` and `TimeOptions`. Those types exist from .NET 6.

`Dnet.NetWasm` targeted only `netstandard2.1` (ADR-0001, the NwUi tutorial's choice), which lacks them (B-16).
Two ways were considered:
- adapt the pickers to `DateTime`/`TimeSpan`, with documented semantics;
- add a .NET target.

On the platform side:
- NwUi 0.19 ships `netstandard2.1`, `net10.0` and `net10.0-netwasm`.
- NetWasm.Sdk 0.16 apps are `net10.0-netwasm` and take a package's `net10.0` build natively.
- There is no `net11.0-netwasm` yet, so a `net11.0` library could not be referenced by NwUi apps.

## Decision

- `src/Dnet.NetWasm` multi-targets `netstandard2.1;net10.0`.
  - Browser apps (`net10.0-netwasm`), prerendering and the `net10.0` tests use the `net10.0` build.
  - The `netstandard2.1` build remains for consumers that need it.
- The date and time pickers keep Dnet.Blazor's `DateOnly`/`TimeOnly` API and exist only in the `net10.0` build.
  Their files are compiled for that target only, so the `netstandard2.1` build has the same API as before.
- Components shared by both builds keep their current API (for example PickList's `ISet<TKey>`). A per-target
  difference in shared components needs its own decision.
- `Dnet.NetWasm.Themes` stays `netstandard2.1`: it ships stylesheets only.
- A future `net11.0` target waits for NetWasm's `net11.0-netwasm`. It will be a separate change that moves every
  NwUi package together, with its own validation.

## Consequences

- The package carries `lib/netstandard2.1` and `lib/net10.0`. Apps resolve `lib/net10.0` (checked on
  `samples/Dnet.NetWasm.Minimal`).
- After the change, before any picker was added, the existing behaviour and size were unchanged:
  - unit tests passed;
  - the AOT browser suite with Blazor parity passed;
  - Minimal stayed at 165.3 KiB Brotli.
- The pickers are not available to `netstandard2.1` consumers; compatibility.md says so.
