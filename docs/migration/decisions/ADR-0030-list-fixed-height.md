# ADR-0030: A fixed height for the List

- **Status:** accepted (2026-12-18).

## Context

ADR-0029 gave the PickList a `Height`, so that its box keeps its size when it shows fewer items. The same is wanted for
`DnetList`.

A `DnetList` is sized differently. Its box has `height: 100%` in Dnet.Blazor's stylesheet and its rows grow into the room
left, with no maximum: in a container that has a height (the sample pages' `.list-stage`, 500 px) the list fills it and
already keeps its box under a search or on a last page. In a container without one the percentage means nothing, and the
list is as tall as its rows. So the only way to fix a list's height is a wrapper of the app's with a height.

DnetAngular has no list to follow here.

## Decision

1. **`DnetList.Height`**, a `Prop<string?>` with the PickList's meaning: a CSS length (`"460px"`, `"60vh"`,
   `"calc(100vh - 12rem)"`) or a number of pixels (`"460"`). Empty leaves the list as Dnet.Blazor's.
2. **Markup only when set:** the box gets `style="height: …"`, which takes the place of the stylesheet's 100 %, and the class
   `dnet-list-fixed-height` for an app's own rules. No rule of the library needs it: the rows already fill the box and
   scroll.
3. **One check for both components:** `DnetCssLength.Height`, internal, holds what ADR-0029 decided for a value that goes into
   a `style` attribute. `PickList` uses it too.
4. **A page of its own,** `/List/fixed-height`: a list with a height beside one without, each in a block without a height.
   `/List` and `/DoubleList` are unchanged: they are the Blazor sample's pages, and their containers already fix the height.

## Consequences

- Off by default. A list in a sized container needs nothing: `Height` is for the list that has none, or that should not fill
  the one it is in.
- A percentage needs a container with a height, as the stylesheet's own 100 % does.
