# ADR-0016: DnetVirtualize, ASP.NET Core's Virtualize on NetWasm.UI

- **Status:** accepted (2026-12-07)

## Context

Dnet.Blazor's Select, Autocomplete and List panels render their rows with the framework's `Virtualize<TItem>`
(`Microsoft.AspNetCore.Components.Web.Virtualization`). Only the rows in view exist, between two spacers that keep the scroll range.
The /Autocomplete sample renders about 14 of its 217 contacts.

- Dnet.Blazor's own `Virtualize<TItem>` is a copy marked `[Obsolete]`. The library does not use it, and the matrix lists it as
  `not-applicable`.
- NetWasm.UI 0.19 has no virtualization component and no scroll position API (B-13).
- A component library cannot declare `[JSImport]` (B-09, ADR-0006).
- Until now the port rendered every row (B-13), so very large lists cost DOM nodes and opening time.
- The grid already has its own spacer observers in `<dnet-blgrid-behaviors>` (ADR-0013).
- Apps that virtualized their own lists with Blazor's component have no equivalent either.

## Decision

1. **A public component.** `DnetVirtualize<TItem>` (`Dnet.NetWasm.Components.Virtualize`) ports ASP.NET Core 11.0.0's
   `Virtualize<TItem>` (`src/Components/Web/src/Virtualization`, MIT).
   - Its algorithms are kept line for line: window distribution, item-size measurement, overscan, `MaxItemCount` and unused
     capacity, the items provider with cancellation, prepend/append detection, `AnchorMode`, `InitialItemIndex` and
     `ScrollToItemAsync`.
   - Its parameters, defaults (`ItemSize` 50, `OverscanCount` 15, `MaxItemCount` 100) and public types keep their names:
     `ItemsProviderDelegate`, `ItemsProviderRequest`, `ItemsProviderResult`, `PlaceholderContext` and `VirtualizeAnchorMode`.
   - It builds for both targets.
2. **Templates are functions.** `ItemContent`/`ChildContent` are `Func<TItem, Node>`. `Placeholder` is
   `Func<PlaceholderContext, Node>`, and `EmptyContent` is `Func<Node>`.
   - A row must be one node, as in a NetWasm.UI keyed list: an element, or a component's `Render()`. Blazor's fragment may render
     several.
   - Rows are keyed by item index, so a row's DOM is kept while it stays in the window.
   - `Items` is a `Prop`: a new collection refreshes the list. `RefreshDataAsync` re-reads a collection that was changed in place,
     or asks the provider again.
3. **The browser side is `<dnet-virtualize>`** (`Components/Virtualize/dnet-virtualize.js`, imported by `dnet.mjs`). It ports
   `Virtualize.ts` (MIT): the `IntersectionObserver` on the spacers, the resize and mutation observers, scroll anchoring, convergence
   while measurements settle, and alignment for `ScrollToItemAsync`.
   - The component renders `<dnet-virtualize style="display: contents">` around the spacers and rows. They therefore stay children
     of the panel's scroll container, as in Blazor's markup, and every vendored selector still matches. In a table body the
     `SpacerElement` is `tr`. The script looks at the host's parent to find the scroll container.
   - The element reports with a bubbling `change` event whose `value` is the message, the ADR-0012 pattern. The messages are
     `ready`, `spacer|…`, `rendered|…`, `aligned|…` and `following|…`. They are posted in a microtask, never during the renderer's
     flush. The component's handler stops propagation.
   - The component calls the element's methods through `Element.Call`, in order with the DOM updates: `init`, `refresh`, `align`
     and `following`.
   - The spacers carry `data-dnet-virtualize-reserved-height` and `data-dnet-virtualize-loop-breaker-transform`; Blazor uses
     `data-blazor-virtualize-*`. The script turns them into the same inline height, `flex-shrink` and `overflow-anchor` styles.
4. **The panels use it** with Dnet.Blazor's arguments:
   - Select: `ItemSize` is the item height, and `InitialItemIndex` is the selected row. The 6.2.1 rule that the panel opens at the
     selection now goes through the component, as in Dnet.Blazor.
   - Autocomplete: `ItemSize` and `OverscanCount`.
   - List: the defaults.

   Each row's markup moved to a row component: `DnetSelectPanelItem`, `DnetAutocompletePanelItem` and `DnetListItem`. Their DOM
   is unchanged. The `.nwui` generator always emits public classes, so these components are public and documented as parts of
   their panels.
5. **Tests simulate the browser.** `TestRenderer` does not run scripts. Unit tests send the element's messages, as bUnit's
   `JSInterop` does for Blazor's component. The panels' tests call `VirtualizeHost.ShowAll`, which reports a viewport large enough
   for every row. The browser suites run the real element against the AOT publish.

## Consequences

- B-13 is resolved for the Select, Autocomplete and List panels. A probe against the running Dnet.Blazor sample found the same
  results in both apps:
  - the same rows at opening, after scrolling and at the bottom of /Autocomplete;
  - the same fractional spacer heights, `scrollTop` and `scrollHeight`;
  - every row in /Select and /List, whose lists fit their viewport.
- Without `dnet.mjs` a virtualized list shows no rows, as Blazor's `Virtualize` shows none without its script. The panels already
  needed `dnet.mjs` for their overlay behaviour.
- `dnet-virtualize.js` is one more served asset of the main package (performance.md).
- The MIT notice of the derived code ships in the package (`THIRD-PARTY-NOTICES.md`). The derived files keep the .NET Foundation
  header.
- An upstream NetWasm.UI virtualization or scroll API would make the element unnecessary. The component's API would stay.
