# ADR-0008: Overlay focus trap and scroll block as custom elements; outside pointer by hit-testing

- **Status:** accepted (2026-12-06)

## Context

Dnet.Blazor's overlays call `dnet-overlay.js` through `IJSRuntime` to:

- activate and deactivate a focus trap (initial focus selector, restore focus);
- block page scrolling while a modal is open;
- observe pane size changes;
- detect outside pointer presses.

NetWasm.UI offers `Focus()`, `GetRect()`, `OnResize`, `OnDocument` and `OnWindow`. It does not offer:

- the list of tabbable descendants of an element;
- a way to ask whether an event target is inside an element (`OnDocument(..., within:)` exists, but the
  overlay container needs it for many panes at once, in z order);
- a way to set styles on `<html>`/`<body>`.

Library JavaScript modules are bundled only when a `[JSImport]` uses them (B-09). The component library
targets `netstandard2.1` and cannot declare `[JSImport]`.

## Decision

1. **`<dnet-focus-trap hidden data-target="cdk-overlay-pane-{id}" data-initial-focus="…" data-restore-focus="true|false">`**
   - The element is rendered next to a pane when `TrapFocus` is set.
   - On connect it remembers `document.activeElement` and focuses the initial-focus selector in the next
     animation frame, as Dnet.Blazor does after its first render. When there is no selector it focuses
     the first tabbable element, or the pane.
   - It traps Tab and Shift+Tab within the target, with Dnet.Blazor's rule (wrap at the ends of its
     focusable list). If the browser's own move still takes focus outside, as WebKit does from the last
     text field because it skips buttons, it puts focus back (B-11, a deliberate fix of an upstream leak).
   - On disconnect, which happens when the overlay closes, it restores focus.
2. **`<dnet-scroll-block hidden>`**
   - The element is rendered once in the container while any overlay uses the `Block` scroll strategy.
   - It is reference-counted. It sets `overflow: hidden` on `<html>`/`<body>` and pads the scrollbar width
     so the page does not shift.
   - It restores the previous inline values on the last disconnect.
3. **Outside pointer.**
   - The container listens to `pointerdown` on the document once.
   - It hit-tests `clientX`/`clientY` against the pane rectangles from the topmost overlay down, using
     `GetRect`.
   - The topmost overlay with `CloseOnOutsidePointer` whose pane does not contain the point closes. A press
     inside a higher pane stops the search.
4. Both elements live in `Components/Overlay/dnet-overlay-behaviors.js`. `assets/dnet.mjs` imports it, so
   an app that already links `dnet.mjs` (ADR-0006) gets them with no extra line.

## Consequences

- No `[JSImport]` and no Blazor-specific interop. The elements work with any renderer, and the renderer
  never writes the attributes or styles the scripts manage.
- **`dnet.mjs` is required.** Without it, overlays still open, close, position and respond to Escape and
  the backdrop, but Tab is not trapped, initial focus and focus return do not happen, and the page scrolls
  behind modals. The README says so.
- **Hit-testing uses rectangles, not DOM ancestry.** Content that is visually outside its pane but belongs
  to it, such as an absolutely positioned child overflowing the pane, counts as outside. Dnet.Blazor's
  check uses `contains()`. No Dnet overlay in this phase renders outside its pane. Phase 5 should revisit
  this for Select/Autocomplete lists if needed.
- **Verified by browser tests** (`OverlayTests`, Chromium and WebKit): focus trap with wrap in both directions, initial focus,
  focus return to the opener, `overflow: hidden` on `<html>` while a dialog is open and restored after,
  outside press through the transparent backdrop, and no listener or node growth over 200 cycles.
