# ADR-0007: Valid ARIA tokens where Dnet.Blazor renders empty boolean attributes

- **Status:** accepted (2026-12-06)

## Context

Blazor renders a `bool` attribute value as an empty attribute when true and omits it when false. Some
Dnet.Blazor markup passes a `bool` to ARIA attributes: `DnetTabGroup` (`aria-selected="@(selected)"`,
`aria-disabled="@disabled"`) and `DnetChip` (`aria-disabled="@Disabled"`). Verified in the running
6.2.1 sample: the selected tab has `aria-selected=""`, other tabs have no `aria-selected`, and disabled
items have `aria-disabled=""`. WAI-ARIA treats an empty value as "undefined", so assistive technology
does not announce the selection or the disabled state. No stylesheet selects on these attributes.

## Decision

The port writes valid tokens: `aria-selected="true|false"` on every tab and `aria-disabled="true"` when
disabled (omitted otherwise, as before). Accessibility ranks above byte-identical markup in the plan,
there is no visual effect (the computed-style parity tests pass), and the change is listed in
compatibility.md and reported upstream (blockers.md, B-08).
