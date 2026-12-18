# ADR-0024: The modern theme's grid takes DnetAngular's look, in a stylesheet of the port's own

- **Status:** accepted (2026-12-17).

## Context

The themes are Dnet.Blazor's files, copied byte for byte and checked against their hashes (ADR-0002). `modern.css` redefines the
semantic layer only (`--dnet-sys-*`), so the grid of the modern theme is the default continuous table in other colours.

DnetAngular's showcase draws the same grid differently: the header, the filter row, each row, the totals and a row's detail
panel are separate rounded cards on the grid's surface, with soft borders and shadows, no separators, and a paginator whose
controls are pills. Most of it is expressed with the grid's own `--dnet-grid-*` tokens, which this grid's stylesheet also reads;
the rest (the header and filter cards, the hover and selected borders, the paginator) are rules Dnet.Blazor's stylesheet does
not have.

That look is wanted for the modern theme of this library, and for that theme only.

## Decision

1. **A stylesheet of the port's own, `styles/netwasm/modern-grid.css` in `Dnet.NetWasm.Themes`.** `modern.css` is not edited and
   stays Dnet.Blazor's file; `styles/theme/` keeps only the copied files, so `npm run check:upstream-css` still covers that folder
   as a whole. The package links the new file as it links the themes (`NwUiAsset`); an app that writes its links by hand adds
   `_content/Dnet.NetWasm.Themes/styles/netwasm/modern-grid.css` after `dnet-styles.css`.
2. **Scoped to the theme and to the grid.** Every selector starts with `[data-dnet-theme="modern"] .blg-arcadia-theme`: no other
   theme, no other component and no grid outside a modern scope changes. A standalone `DnetPaginator` is not restyled; the one
   under the grid is.
3. **Tokens first.** The grid's and the paginator's own tokens are set where they exist (row gap, radius, border and shadow,
   header band, hover and selected colours, detail background, paginator layout). Rules follow only for what has no token: the
   header, filter and totals rows as cards with round ends, the border and shadow of a hovered or selected row, the room before
   the vertical scrollbar, the round group and detail buttons, the paginator's pills.
4. **The theme's colours, not DnetAngular's.** The Angular showcase paints its own palette (a brand blue, cool greys). Here every
   colour is derived from the modern theme's `--dnet-sys-*` tokens, so the accent is the theme's indigo and
   `data-dnet-scheme="dark"` follows without rules of its own.
5. **No markup changes for the look**, with one correction: a group row that shows summaries (`GroupSum`, aggregates) now carries
   the row-end classes on its first and last cells, as a data row does. Its grouping cell had both, which closed the card in the
   middle of the row in any theme that draws rows as cards.
6. **Row and header heights stay the options'.** A row card is the row height less the 8 px gap, as in DnetAngular (58 px rows
   there, 50 px cards). The filter row is a control's height plus its card's gap instead of the form field's height.

## Consequences

- The modern theme's grid no longer looks like Dnet.Blazor's modern theme. The Blazor parity comparison covers the light, dark and
  Liquid Glass themes, not modern, and is unaffected.
- An app that links the themes by hand and wants this look adds one link; without it the modern theme's grid is as before.
- DnetAngular's paginator has numbered pages; this one keeps its page field and its four buttons, in the same pills.
- If Dnet.Blazor's `modern.css` gains grid rules, they come with the copied file and this stylesheet is revised against them.
