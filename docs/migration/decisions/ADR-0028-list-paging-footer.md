# ADR-0028: The List's paging footer is the PickList's

- **Status:** accepted (2026-12-18).

## Context

ADR-0027 gave the PickList DnetAngular's look in every theme, from `dnet-styles-netwasm.css`. Its footer is one line: the range
on the left, then the page field as a pill and the four buttons in a pill on a band. `DnetList` pages with the same
`DnetPaginator` in its own footer, drawn as Dnet.Blazor's: the controls on one line and the range under them, a boxed page
field and bare buttons. The two are often on the same screen, and the same footer is wanted on both.

Dnet.Blazor's stylesheets already place the range in both footers with the same tokens (`--dnet-list-paginator-range-*`), and
the paginator reads its own (`--dnet-paginator-*`), so the List needs no markup of its own for it.

## Decision

1. **The same rules, for both footers.** In `dnet-styles-netwasm.css` the paging tokens are set on `.dnet-pick-list` and on
   `.dnet-list-footer`, and the footer's rules select `.dnet-pick-list .dnet-pick-list-footer` and
   `.dnet-list-wrapper .dnet-list-footer` alike: one line with the range first, a pill page field, 28 px buttons in a pill on a
   tint of the text colour, and borders kept in the high-contrast theme.
2. **Only the paging footer.** The tokens sit on the footer, not on the list, so nothing else in a list changes: its search
   field, header, rows and the item count shown when paging is off are Dnet.Blazor's. `--dnet-icon-button-size` in particular
   does not reach buttons an app puts in its rows.
3. **`DnetDoubleList` follows,** since its two lists are `DnetList`s.
4. **Where the footer is too narrow** the controls wrap under the range and the page field, as Dnet.Blazor's footer wraps; the
   range is cut with an ellipsis before it pushes anything out of the box.
5. **The footer leaves the Blazor comparison.** `BlazorParityTests` skips a List's footer when it holds a paginator; the rest
   of the list is still compared. `ListTests` checks the footer in the seven themes on `/List` and `/DoubleList`.

No markup, class, ARIA or API changes. The paginator elsewhere (the grid, a paginator used on its own) is untouched.

## Consequences

- A List's paging footer no longer looks like Dnet.Blazor's in any theme; it is listed in compatibility.md.
- An app that does not link `dnet-styles-netwasm.css` keeps Dnet.Blazor's footer, as with the PickList.
- The stylesheet grows by 0.1 KiB Brotli.
