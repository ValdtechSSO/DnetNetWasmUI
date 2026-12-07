# ADR-0005: Caller attributes that Dnet.Blazor splits across two elements

- **Status:** accepted for the preview

## Context

Some Dnet.Blazor inputs (SlideToggle; also Checkbox and RadioButton) forward `AdditionalAttributes` to
the native `<input>` but mirror `class` and `style` onto the visual host, so instance token overrides
reach the track and handle. NetWasm.UI's `Component.Attributes` is an opaque `Content[]`: there is no
public API to read an attribute's name or to apply only `class`/`style` from it.

## Decision

- `Attributes` go to the native input (ids, `name`, `aria-*`, events and `class`, as in Dnet.Blazor).
- `HostClass` and `HostStyle` props carry what Dnet.Blazor mirrors to the host. `HostClass` is also
  added to the input, matching the Blazor class placement.
- Recorded as an upstream API gap in blockers.md (non-blocking): a public way to split or filter a
  component's attributes would allow the exact Blazor contract.
