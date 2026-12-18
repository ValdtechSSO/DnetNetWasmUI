# ADR-0029: A fixed height for the PickList

- **Status:** accepted (2026-12-18).

## Context

A PickList is as tall as what it shows: the items' area has a maximum height (250 px, `--dnet-picklist-items-max-height`) and
no minimum. A search, the selection filter (ADR-0026) or a last page with fewer items makes the box shorter, and the page
around it jumps. Dnet.Blazor's does the same.

DnetAngular's PickList has a `height` input for this: with it the host has that height, the items take the room left and
scroll, and the box keeps its size whatever it shows. Its demo sets it on every list.

## Decision

1. **`PickList.Height`**, a `Prop<string?>` as in DnetAngular: a CSS length (`"460px"`, `"100%"`, `"calc(100vh - 12rem)"`) or
   a number of pixels (`"460"`). Empty leaves the height to the content, as before.
2. **Markup only when set:** the box gets `style="height: …"` and the class `dnet-pick-list-fixed-height` (DnetAngular's host
   class). Without `Height` the markup is Dnet.Blazor's.
3. **The value is one declaration's value.** It goes into a `style` attribute, where DnetAngular binds the property alone; a
   value with `;`, braces, quotes, `<`, `>`, `\`, `!` or a line break, or a malformed number, is not a length and is ignored,
   as a browser ignores an invalid height.
4. **Two rules in `dnet-styles-netwasm.css`,** DnetAngular's: in a fixed box the items' maximum height is none (or the app's
   `--dnet-picklist-items-max-height`), so the area fills the box and scrolls past it; and a status ("no results", "loading",
   "no items") is centred in it. The box is already a column whose items grow, in Dnet.Blazor's stylesheet.
5. **The showcase's PickLists set it,** as DnetAngular's demo does: 456 px for the lists of four, 400 px for those of three.

## Consequences

- Off by default: a list without `Height` still follows its content. An app chooses the height, since the library cannot know
  an item template's.
- A height too small for a page of items makes the items scroll; too large leaves room under them.
- An app that does not link `dnet-styles-netwasm.css` gets the box's height but items capped at 250 px.
- `/PickList` and `/Localization` are no longer the Blazor sample's pages to the pixel: their lists have a fixed height. The
  PickList was already out of the comparison (ADR-0027).
