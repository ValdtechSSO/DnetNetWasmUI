# ADR-0010: Library components are authored as `.nwui` templates with a code-behind partial

- **Status:** accepted (2026-12-06)

## Context

Until this decision every `Dnet.NetWasm` component built its markup in C# (`Build()` with `Html.Div(...)`).
NetWasm.UI's idiomatic authoring format is the `.nwui` template. The NetWasm.UI 0.19 generator compiles
`X.nwui` into `public partial class X : global::NetWasm.UI.Component`:

- the namespace is the project's root namespace plus the folder path;
- `Build()` calls `partial void OnInit()` and then clones static HTML templates, binding only the dynamic
  parts.

Templates keep the markup readable next to Dnet.Blazor's `.razor` files and render through the generator's
static templates and row compilation. The user decided to rewrite the components in `.nwui`.

Constraints found while converting:

1. **No custom base class.** The generator always writes `: global::NetWasm.UI.Component`. It also always
   writes `public partial class`, so an internal helper component would become public API.
2. **Template rows hold no state.** An `@foreach` row cannot own signals, effects, `Provide`, or
   resize/scroll listeners. `@ref` names one field, not one element per row.
3. **`@attributes` merging.** With `@attributes`, all of the element's own attributes go through one `Splat`
   in source order. Every `class` and `style` part is joined, and a `style` whose parts are all empty is
   written as `style=""`. Razor's `class="x" @attributes="…"` instead lets a caller class replace the
   component's, because the later attribute wins.
4. **Block roots.** Each `@if`/`@foreach` body needs exactly one root node. A `Slot` or a `Component` is not
   a `Node`, so `@render(slot)` cannot be a block root.
5. **Generic components across assemblies.** The generator only discovers generic components in the current
   compilation. A consuming app's `.nwui` cannot use `DnetPillTabs<T>`, `DnetSelect<TItem, TValue>` and the
   like (B-14).

## Decision

1. **One template and one partial per component.**
   - `X.nwui` holds the markup and starts with a comment that names the Dnet.Blazor component.
   - `X.cs` declares `public sealed partial class X` with the public API and XML docs, the fields,
     `partial void OnInit()` (localizer, signals, effects, `Use`/`Provide`, `OnCleanup`) and the private
     helpers the template calls.
   - Components that used to share a file are moved to their own pair (dialog, tooltip panel, panels, toast
     stack).
2. **Attribute order and precedence keep Dnet.Blazor's rules.** Helpers in `DnetAttributes`:
   - `CallerFirstSet`: the caller's class, then the component's (`CombineClassNames` components).
   - `ClassBeforeAttributes`: Razor `class="…" @attributes`, where a caller class replaces the component's.
     Used by the accordion and the tab group.
   - `ClassAfterAttributes`: the component's class replaces a caller class. Used by the radio input.
   - `WithOwnStyle`: a component style that is removed when null instead of being joined into `style=""`.
     Used by the chip.
   - `OnElement`: hands the element to the code-behind where `@ref` cannot, for example each tab label of an
     `@foreach`, or the select panel's initial option.

   Where Dnet.Blazor has no caller attributes at all (chip, expansion item), the port's addition joins the
   classes, as compatibility.md documents.
3. **Composition instead of inheritance.**
   - The abstract `DnetInputBase<TValue>` becomes the internal `DnetInputCore<TValue>`. The text, text-area,
     number and date inputs create it in `OnInit` and give it their parsing hooks through the internal
     `IDnetInput<TValue>`.
   - Each input keeps the same public members, so `DnetInputBase<TValue>` is no longer a public type (B-15).
4. **Rows that need state keep a C# row builder.** `DnetOverlay`'s host row owns per-row signals, effects, a
   `Provide` and resize/scroll listeners. The template renders the container, the backdrops and the
   scroll-block element, and calls `Host(entry)` with `@render` for each host.
5. **Markup-less components are templates too.** `DnetTab` renders nothing: its template is an empty text
   node, and its registration is in `OnInit`.
6. **Branches that must rebuild on a value use keyed lists of zero or one item.** An example is the select's
   value shown through `ValueDisplayContent`. Several roots are shown with separate `@if` blocks, never by
   adding wrapper elements.

## Consequences

- Every component in `src/Dnet.NetWasm/Components` is now a `.nwui` template. The exception is the host row
  of `DnetOverlay` (point 4). Services, models and the layout engine stay plain C#.
- The rewrite does not change behaviour:
  - the 156 unit tests pass unchanged, plus a test that uses the components from an app's template;
  - the AOT browser suite passes 219/219 (Chromium and WebKit, computed-style parity with the Blazor
    sample in four themes);
  - generated markup keeps the classes, attributes, ARIA and handler flags.
- Size: the generated code clones static HTML templates, which brings NetWasm.UI's template runtime into
  every app that uses a Dnet component (performance.md).
- A literal attribute value in a template is a string. Enum, bool and number values need `@`. Consumers'
  templates follow the same rule (compatibility.md).
- New components are written the same way. AGENTS.md lists the conventions.
