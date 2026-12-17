# ADR-0025: The modern theme's PickList takes DnetAngular's look

- **Status:** accepted (2026-12-17). Its scope is replaced by [ADR-0027](ADR-0027-pick-list-look-in-every-theme.md): the look
  applies in every theme, from `dnet-styles-netwasm.css` in the base package, and `modern-pick-list.css` is gone.

## Context

ADR-0024 gave the grid of the modern theme DnetAngular's look from a stylesheet of the port's own, because `modern.css` is
Dnet.Blazor's file and redefines the semantic layer only. The same look is wanted for the PickList of that theme.

DnetAngular's PickList is a port of Dnet.Blazor's with the same `--dnet-picklist-*` tokens. What differs on screen is: the search
is an outlined field; the counter and the actions share one line, and the actions are round icon buttons with a tooltip; an
item's highlight reaches past its content to the box's edge; the footer is one line, with the range on the left and the page
controls in a pill on the right. It also has a third action, which filters the list by selection, and numbered pages.

## Decision

1. **`styles/netwasm/modern-pick-list.css` in `Dnet.NetWasm.Themes`**, linked as the themes are and, by hand, after
   `dnet-styles.css`. Every selector starts with `[data-dnet-theme="modern"] .dnet-pick-list`: no other theme and no other
   component changes, and a standalone paginator or button is not restyled.
2. **Tokens first, then rules**, as in ADR-0024: the PickList's, the list's and the paginator's own tokens where they exist (box
   padding, footer range order, paginator field and buttons), and rules for the outlined search, the one-line toolbar, the icon
   actions, the items' reach and the footer's pill. Colours come from the modern theme's `--dnet-sys-*` tokens, so its dark
   scheme follows.
3. **The actions stay Dnet.Blazor's two buttons, drawn as icons.** Their text is not shown (font size 0) and stays their
   accessible name; the icon is a mask on the button's wrapper (Bootstrap Icons `check2-all` and `eraser`, MIT, as in DnetAngular).
   - One markup change, in every theme: each action carries its text as `title`, so a pointer gets the name the icon stands
     for. Dnet.Blazor's buttons have no title.
4. **Look only.** DnetAngular's selection filter and its numbered pages are behaviour and markup this PickList does not have;
   they are not part of this change.

## Consequences

- The modern theme's PickList no longer looks like Dnet.Blazor's. The Blazor parity comparison does not cover the modern theme.
- In the other themes the actions show a native tooltip that repeats their text.
- An app that links the themes by hand adds one more link for this look.
