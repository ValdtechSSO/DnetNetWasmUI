# ADR-0017. Bound the native scroll surface of large virtual grids

Accepted for the client-side grid.

A million 40 px rows require 40 million CSS pixels. In the baseline Chromium run the
viewport stopped at 33,554,432 px. The lower spacer reported a clipped height. Subtracting
that measurement from the logical item count selected row 161,100 at a scroll position of
1,560 px. At the opposite end the grid mounted the final row outside the viewport.
A 10 million px prototype placed the last cell at the right coordinates, but Chromium's
hit test returned the column clipper. A 4 million px surface passed both checks.

- Keep the existing spacer observers for datasets whose logical height fits within
  4,000,000 px. For larger sets, round the surface down to whole rows. Translate physical
  positions using an offset in whole logical rows. Keep both spacers and the mounted rows
  within the surface. Report logical row indices and counts to assistive technology.
- A scrollbar seek maps proportionally across the dataset. Within a page, native relative
  movement keeps its pixel distance. After travelling a page, wait for the gesture to settle,
  then move the thumb and its logical offset together. This keeps the same row and pixel
  visible. Wheel, touch, keyboard, scrollbar dragging, and resize use the same mounted window.
- On a data revision, derive the range from the browser's retained scroll position after it
  has clamped it to the new surface. Keep native scroll anchoring disabled while the grid
  manages this mapping. The internal surface limit can be lowered in browser tests.
- Reuse the grid's fixed row height, overscan, version signal, keyed rows and existing data
  provider. The browser sends a window update when buffered travel is consumed. The existing
  render bindings update spacers and rows together. Rows common to both windows retain their
  DOM nodes.

The decision applies to `BlgGrid`. The standalone `Virtualize<TItem>` follows ADR-0016.
See the [benchmark and end-of-scroll checks](../performance.md#bounded-scroll-surface).
