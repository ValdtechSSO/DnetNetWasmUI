// <dnet-blgrid-behaviors hidden data-header="…" data-virtualize data-root-margin="…">: BlgGrid's browser behaviour, the
// counterpart of Dnet.Blazor's blg-interop.js (window.blginterop), as a renderer-independent light-DOM element
// (ADR-0006, ADR-0013). The element sits inside the grid's container (its parent) and:
//   - toggles blg-hover-class on every cell of the hovered row (row spans included) and moves focus between grid cells
//     with the arrow keys, Home/End and PageUp/PageDown, as blg-interop.js does. Beyond blg-interop.js (ADR-0021) the focus
//     also crosses the pinned zones, stops at the selection checkboxes and at the group rows' buttons, and reaches rows and
//     columns that are not mounted by scrolling to them first;
//   - gives the header, the totals and the horizontal scrollbar's row the room of the rows' vertical scrollbar where the
//     browser does not (the --_blg-gutter custom property on the grid);
//   - follows the pointer (mouse, pen or touch) and the arrow keys of the columns' resize handles
//     ([role=separator][data-blg-column]) and reports the width the column should have;
//   - drives the horizontal scrollbar from touch drags over the rows and from horizontal wheel gestures;
//   - cancels the default action of a click inside a data cell ([role=gridcell]), Dnet.Blazor's @onclick:preventDefault on its
//     data cells. The cells' click listeners are part of their template and shared by every cell, the selection checkbox's cell
//     too, so the cancelling cannot be one of them (the checkbox would never toggle);
//   - focuses a row's last rendered data cell when the grid calls focusRow(rowNodeId) (RowNode.FocusAsync), the cell Dnet.Blazor's
//     @ref keeps;
//   - reports to the grid, with a bubbling "change" event whose target value is the message:
//       "scroll|<scrollLeft>"                       the horizontal scrollbar moved;
//       "header-width|<scrollWidth>"                the centre header's complete width changed;
//       "before|<spacer>|<separation>|<container>"  the top virtualization spacer became visible;
//       "after|<spacer>|<separation>|<container>"   the bottom one did;
//       "window|<top>|<offsetRows>|<limit>|<height>"  bounded scroll surface and logical page offset;
//       "restore"                                   Escape on a maximized grid (no popup open);
//       "resize-start|<width>|<field>"              a resize handle was pressed; the column's drawn width;
//       "resize|<width>|<field>"                    the handle's pointer moved: the width the column should have;
//       "resize-end|<field>"                        the handle's pointer was released;
//       "resize-by|<width>|<delta>|<field>"         an arrow key on a handle: the drawn width and the pixels to add.
// The renderer never reads or writes `value`; the element writes only the hover class, the grid cells' tabindex, as
// blg-interop.js does, the centre containers' transform and that custom property. The grid has no row element: a row is the cells that share data-blg-row-index.
let blgPerfSheet = null;
function ensureBlgPerfStyles() {
    if (blgPerfSheet || typeof CSSStyleSheet === "undefined" || !("adoptedStyleSheets" in document)) return;
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(".blg-center-cols-container, .blg-header-container { will-change: transform; }"
        // The room of the rows' vertical scrollbar, where the browser does not reserve it itself (see #reserveGutter).
        + ".blg-header, .blg-body-horizontal-scroll { padding-right: var(--_blg-gutter, 0px); }"
        // The pinned zones of the rows keep their columns' width. The stylesheet lets them grow (flex: 1 0 auto), which the
        // header's cannot do next to a centre that takes the whole width: when the centre's rows are narrower than the room
        // they have (few rows, wide grid), the pinned zones took part of it and the rows were out of line with the header.
        // On small screens header and rows share one fixed centre and grow alike, so the rule is for the desktop layout.
        + "@media (min-width: 769px) { .blg-pinned-left-cols-container, .blg-pinned-right-cols-container { flex-grow: 0; } }"
        // A finger needs more than the mouse's strip to take a resize handle.
        + "@media (pointer: coarse) { .blg-header-cell > [role=separator][data-blg-column] { width: 16px !important; margin-inline: 0 !important; } }");
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
    blgPerfSheet = sheet;
}

// The zones' cell grids, in the order the focus crosses them.
const ZONES = [".blg-pinned-left-cols-container", ".blg-center-cols-container", ".blg-pinned-right-cols-container"];
const CENTER = 1;
// The columns of the stops that are not data cells.
const CHECKBOX = 0, GROUP = -1;
const DATA_CELL = '[role="gridcell"][tabindex]';
const EDITABLE = 'input:not([type="checkbox"]):not([type="radio"]), textarea, select, [contenteditable="true"]';
const RESIZE_HANDLE = '[role="separator"][data-blg-column]';
// A handle is on its column's right edge; the right zone's are on the left one, where a move to the left widens the column.
const resizeDirection = handle => handle.dataset.blgResize === "start" ? -1 : 1;
const drawnWidth = handle => Math.round(handle.closest(".blg-header-cell")?.getBoundingClientRect().width ?? 0);

class DnetBlgridBehaviors extends HTMLElement {
    #value = "";
    #cleanup = [];
    #headerWidth = -1;
    #virtual = null;
    #clearHover = null;
    #seeking = 0;
    #column = null;

    get value() {
        return this.#value;
    }

    connectedCallback() {
        const grid = this.parentElement;
        if (!grid) return;
        ensureBlgPerfStyles();
        this.#hover(grid);
        this.#listen(grid, "click", event => {
            if (event.target.closest?.('[role="gridcell"]')) event.preventDefault();
        });
        this.#listen(grid, "keydown", event => this.#keyDown(grid, event));
        this.#listen(document, "keydown", event => this.#escape(grid, event));
        this.#reserveGutter(grid);
        this.#horizontalScroll(grid);
        this.#resizeColumns(grid);
        this.#measureHeader(grid);
        if (this.hasAttribute("data-virtualize")) this.#virtualize(grid);
    }

    disconnectedCallback() {
        for (const dispose of this.#cleanup.splice(0)) dispose();
        this.#virtual?.dispose();
        this.#virtual = null;
        this.#headerWidth = -1;
        cancelAnimationFrame(this.#seeking);
        this.#seeking = 0;
    }

    focusRow(rowNodeId) {
        const grid = this.parentElement;
        if (!grid) return;
        const cells = grid.querySelectorAll(`[role="gridcell"][data-blg-row-id="${CSS.escape(String(rowNodeId))}"]`);
        cells[cells.length - 1]?.focus();
    }

    #report(message) {
        this.#value = message;
        this.dispatchEvent(new Event("change", { bubbles: true }));
    }

    #listen(target, type, handler, options) {
        target.addEventListener(type, handler, options);
        this.#cleanup.push(() => target.removeEventListener(type, handler, options));
    }

    #hover(grid) {
        let hoveredRowIndex = null;
        let hoveredCells = [];
        const setHoveredRow = rowIndex => {
            const activeCellsAreCurrent = hoveredCells.length > 0
                && hoveredCells.every(cell => cell.isConnected && Number(cell.dataset.blgRowIndex) === hoveredRowIndex);
            if (hoveredRowIndex === rowIndex && activeCellsAreCurrent) return;
            hoveredCells.forEach(cell => cell.classList.remove("blg-hover-class"));
            hoveredCells = [];
            hoveredRowIndex = rowIndex;
            if (rowIndex === null) return;
            const cellsStartingOnRow = grid.querySelectorAll(`[data-blg-row-index="${rowIndex}"]`);
            const spanningCandidates = grid.querySelectorAll('[data-blg-row-index][data-blg-row-span]:not([data-blg-row-span="1"])');
            if (spanningCandidates.length === 0) {
                hoveredCells = Array.from(cellsStartingOnRow);
            } else {
                const seen = new Set(cellsStartingOnRow);
                for (let i = 0; i < spanningCandidates.length; i++) {
                    const cell = spanningCandidates[i];
                    const start = Number(cell.dataset.blgRowIndex);
                    const span = Number(cell.dataset.blgRowSpan);
                    if (start < rowIndex && rowIndex < start + span) seen.add(cell);
                }
                hoveredCells = Array.from(seen);
            }
            for (let i = 0; i < hoveredCells.length; i++) hoveredCells[i].classList.add("blg-hover-class");
        };
        this.#listen(grid, "mouseover", event => {
            const cell = event.target.closest?.("[data-blg-row-index]");
            if (cell && grid.contains(cell)) setHoveredRow(Number(cell.dataset.blgRowIndex));
        });
        this.#clearHover = () => setHoveredRow(null);
        this.#cleanup.push(() => { this.#clearHover = null; });
        this.#listen(grid, "mouseleave", this.#clearHover);
        const viewport = grid.querySelector(".blg-viewport");
        if (viewport) this.#listen(viewport, "scroll", () => { if (hoveredCells.length > 0) setHoveredRow(null); }, { passive: true });
    }

    // Escape brings a maximized grid back, wherever the focus is; not while a popup (the advanced filter) is open.
    #escape(grid, event) {
        if (event.key !== "Escape" || event.defaultPrevented || !grid.classList.contains("blg-grid-maximized")
            || document.querySelector(".cdk-overlay-container .cdk-overlay-pane")) {
            return;
        }

        event.preventDefault();
        this.#report("restore");
    }

    // The keys of a focused cell. A row's stops are, zone by zone, its data cells, its selection checkbox and, on a group
    // row, the group's button. Left/Right and Home/End move along them; Up/Down and PageUp/PageDown keep the column (a group
    // row remembers it, so moving on returns to it); Ctrl+Home and Ctrl+End go to the first and the last row. Left and Right
    // on a group's button collapse and expand the group first. A row or a centre column that is not mounted is scrolled to.
    #keyDown(grid, event) {
        const key = event.key;
        const target = event.target instanceof Element ? event.target : null;
        if (!target) return;
        if (target.matches(RESIZE_HANDLE)) {
            this.#resizeKey(target, event);
            return;
        }
        if (key === " " && target.matches('[role="gridcell"]')) {
            // Space clicks the cell (the grid's own listener): it does not scroll the rows as well.
            event.preventDefault();
            return;
        }
        if (key !== "ArrowLeft" && key !== "ArrowRight" && key !== "ArrowUp" && key !== "ArrowDown"
            && key !== "Home" && key !== "End" && key !== "PageUp" && key !== "PageDown") {
            return;
        }
        // The keys of a field inside a cell template are the field's.
        if (target.closest(EDITABLE)) return;
        const cell = target.closest("[data-blg-row-index]");
        const zone = cell ? ZONES.findIndex(selector => cell.parentElement?.matches(selector)) : -1;
        if (zone < 0 || cell.classList.contains("blg-row-detail-space")) return;
        event.preventDefault();

        const row = Number(cell.dataset.blgRowIndex);
        const stops = this.#rowStops(grid, row);
        const index = stops.findIndex(stop => stop === target || stop.contains(target));
        const current = index >= 0 ? stops[index] : null;
        const here = current ? this.#place(current) : { row, zone, col: GROUP };
        if (here.col !== GROUP) this.#column = { zone: here.zone, col: here.col };
        const want = here.col !== GROUP ? this.#column : this.#column || { zone: CENTER, col: 1 };
        const columns = Number(this.dataset.columns || 0);
        const viewport = grid.querySelector(".blg-viewport");
        const scrollbar = grid.querySelector(".blg-body-horizontal-scroll-viewport");
        const centerCell = (stop, col) => !!stop && this.#place(stop).zone === CENTER && this.#place(stop).col === col;

        if (key === "ArrowLeft" || key === "ArrowRight") {
            const step = key === "ArrowRight" ? 1 : -1;
            if (current && here.col === GROUP) {
                const expanded = current.getAttribute("aria-expanded") === "true";
                if (step === 1 ? !expanded : expanded) {
                    current.click();
                    return;
                }
            }
            const next = index >= 0 ? stops[index + step] : step === 1 ? stops[0] : null;
            // With a window of centre columns, the neighbour may be a column that is not mounted.
            let col = 0;
            if (columns > 0 && here.col !== GROUP) {
                const beyond = next ? this.#place(next) : null;
                const leaves = !beyond || beyond.zone !== here.zone;
                if (here.zone === CENTER && here.col >= 1) col = here.col + step;
                else if (step === 1 && here.zone === CENTER) col = 1;
                // From the left zone the centre's own checkbox comes first.
                else if (step === 1 && here.zone < CENTER && leaves && !(beyond && beyond.zone === CENTER && beyond.col < 1)) col = 1;
                else if (step === -1 && here.zone > CENTER && leaves) col = columns;
                if (col < 1 || col > columns) col = 0;
            }
            if (col > 0 && !centerCell(next, col)) {
                this.#seek(grid, true, () => this.#rowStops(grid, row).find(stop => centerCell(stop, col)), () => {
                    if (!scrollbar) return;
                    const page = Math.max(40, scrollbar.clientWidth / 2);
                    scrollbar.scrollLeft = col === 1 ? 0 : col === columns ? scrollbar.scrollWidth : scrollbar.scrollLeft + step * page;
                });
            } else if (next) {
                this.#focusStop(grid, next, true);
            }
            return;
        }

        const last = this.#lastRow(grid);
        if (key === "Home" || key === "End") {
            const end = key === "End";
            const targetRow = !event.ctrlKey ? row : this.#dataRow(grid, end ? last : 1, end ? -1 : 1, last);
            this.#seek(grid, true, () => {
                const candidates = this.#rowStops(grid, targetRow);
                const stop = end ? candidates[candidates.length - 1] : candidates[0];
                if (!stop || columns <= 0) return stop;
                const place = this.#place(stop);
                const edge = place.zone !== CENTER || place.col < 1 || place.col === (end ? columns : 1);
                return edge ? stop : null;
            }, () => {
                if (event.ctrlKey && viewport) viewport.scrollTop = end ? viewport.scrollHeight : 0;
                if (scrollbar) scrollbar.scrollLeft = end ? scrollbar.scrollWidth : 0;
            });
            return;
        }

        const up = key === "ArrowUp" || key === "PageUp";
        const direction = up ? -1 : 1;
        const rowHeight = Number((this.dataset.geometry || "").split("|")[1]) || cell.offsetHeight || 40;
        let step = 1;
        if (key === "ArrowDown") step = Math.max(1, Number(cell.dataset.blgRowSpan) || 1);
        else if (key === "PageUp" || key === "PageDown") step = Math.max(1, Math.floor((viewport ? viewport.clientHeight : 0) / rowHeight) - 1);
        const first = Math.min(Math.max(row + direction * step, 1), last);
        if (first === row) return;
        // The rows that hold a detail panel's space have no grid cells: the focus moves past them.
        const resolve = () => this.#dataRow(grid, first, direction, last);
        if (resolve() === row) return;
        this.#seek(grid, false, () => {
            const targetRow = resolve();
            return targetRow === row ? null : this.#stopInRow(grid, targetRow, want);
        }, () => {
            if (viewport) viewport.scrollTop += (resolve() - row) * rowHeight;
        });
    }

    // The elements of a row that take the focus, in the order of the zones and of the columns.
    #rowStops(grid, row) {
        const stops = [];
        let button = null, hasButton = false;
        for (const selector of ZONES) {
            const zone = grid.querySelector(selector);
            if (!zone) continue;
            const cells = zone.querySelectorAll(`[data-blg-row-index="${row}"]`);
            for (let i = 0; i < cells.length; i++) {
                const cell = cells[i];
                if (cell.matches(DATA_CELL)) {
                    stops.push(cell);
                    continue;
                }
                const stop = cell.querySelector(":scope > input[type=checkbox], .blg-tree-group-content > .blg-tree-toggle");
                if (stop) {
                    stops.push(stop);
                    hasButton ||= stop.tagName === "BUTTON";
                } else if (cell.getAttribute("role") !== "gridcell") {
                    // A group row without its wide cell (no centre columns) has a button per column: the first one stands for it.
                    button ??= cell.querySelector(".blg-tree-toggle");
                }
            }
        }
        if (!hasButton && button) stops.push(button);
        return stops;
    }

    // Where a stop is: its row, its zone and its column there (the checkbox and the group's button have columns of their own).
    #place(stop) {
        const cell = stop.closest("[data-blg-row-index]");
        const zone = ZONES.findIndex(selector => cell.parentElement?.matches(selector));
        const col = stop === cell ? Number(cell.getAttribute("aria-colindex")) : stop.tagName === "INPUT" ? CHECKBOX : GROUP;
        return { row: Number(cell.dataset.blgRowIndex), zone, col };
    }

    // The last row: the virtual list's count, or the last mounted row of a page.
    #lastRow(grid) {
        if (this.hasAttribute("data-virtualize")) {
            const count = Number((this.dataset.geometry || "").split("|")[0]);
            if (count > 0) return count;
        }
        let last = 0;
        for (const selector of ZONES) {
            const cell = grid.querySelector(selector)?.lastElementChild;
            if (cell?.dataset.blgRowIndex) last = Math.max(last, Number(cell.dataset.blgRowIndex));
        }
        return last;
    }

    // The row to stop at: `row`, or the next one in `direction` that is not a detail panel's space (the other way at the end).
    // A row that is not mounted is taken as it is; it is looked at again once it is.
    #dataRow(grid, row, direction, last) {
        const isSpace = candidate => !!grid.querySelector(`.blg-row-detail-space[data-blg-row-index="${candidate}"]`);
        let candidate = row;
        while (candidate >= 1 && candidate <= last && isSpace(candidate)) candidate += direction;
        if (candidate >= 1 && candidate <= last) return candidate;
        candidate = row;
        while (candidate >= 1 && candidate <= last && isSpace(candidate)) candidate -= direction;
        return Math.min(Math.max(candidate, 1), Math.max(1, last));
    }

    // The stop of a row for a column: the same column, the cell whose row span covers it, the group's button, or the nearest stop.
    #stopInRow(grid, row, want) {
        const stops = this.#rowStops(grid, row);
        if (stops.length === 0) return null;
        const places = stops.map(stop => this.#place(stop));
        const exact = places.findIndex(place => place.zone === want.zone && place.col === want.col);
        if (exact >= 0) return stops[exact];
        if (want.col >= 1) {
            const zone = grid.querySelector(ZONES[want.zone]);
            const spanning = zone ? zone.querySelectorAll(`${DATA_CELL}[aria-colindex="${want.col}"][data-blg-row-span]:not([data-blg-row-span="1"])`) : [];
            for (let i = 0; i < spanning.length; i++) {
                const from = Number(spanning[i].dataset.blgRowIndex);
                if (from < row && row < from + Number(spanning[i].dataset.blgRowSpan)) return spanning[i];
            }
        }
        const group = places.findIndex(place => place.col === GROUP);
        if (group >= 0) return stops[group];
        let nearest = -1;
        for (let i = 0; i < places.length; i++) {
            if (places[i].zone === want.zone && places[i].col <= want.col) nearest = i;
        }
        return stops[nearest >= 0 ? nearest : 0] ?? null;
    }

    // Focuses what `find` returns. When it is not mounted, `reveal` scrolls to it and `find` is asked again each frame, for a
    // second and a half at most, while the grid mounts the rows or the columns of the new position.
    #seek(grid, remember, find, reveal) {
        cancelAnimationFrame(this.#seeking);
        this.#seeking = 0;
        const found = find();
        if (found) {
            this.#focusStop(grid, found, remember);
            return;
        }
        reveal();
        const until = performance.now() + 1500;
        const again = () => {
            this.#seeking = 0;
            if (!this.isConnected) return;
            const stop = find();
            if (stop) this.#focusStop(grid, stop, remember);
            else if (performance.now() < until) this.#seeking = requestAnimationFrame(again);
        };
        this.#seeking = requestAnimationFrame(again);
    }

    #focusStop(grid, stop, remember) {
        if (stop.matches(DATA_CELL)) {
            const tabStops = grid.querySelectorAll('.blg-viewport [role="gridcell"][tabindex="0"]');
            for (let i = 0; i < tabStops.length; i++) tabStops[i].setAttribute("tabindex", "-1");
            stop.setAttribute("tabindex", "0");
        }
        stop.focus();
        const place = this.#place(stop);
        if (remember && place.col !== GROUP) this.#column = { zone: place.zone, col: place.col };
        // A centre cell that the columns' scroll hides is brought into view; a group row is as wide as the columns.
        if (place.zone !== CENTER || place.col === GROUP) return;
        const clipper = grid.querySelector(".blg-center-cols-clipper");
        const scrollbar = grid.querySelector(".blg-body-horizontal-scroll-viewport");
        if (clipper && scrollbar && scrollbar.scrollWidth > scrollbar.clientWidth) {
            // The cell's place among the columns, whatever the scroll that is being applied: its layout position, not its box.
            const cell = stop.closest("[data-blg-row-index]") || stop;
            const left = cell.offsetLeft, right = left + cell.offsetWidth;
            const view = clipper.clientWidth, at = scrollbar.scrollLeft;
            // A cell wider than the view shows its start.
            if (left < at || right - left > view) scrollbar.scrollLeft = left;
            else if (right > at + view) scrollbar.scrollLeft = right - view;
        }
    }

    // Left and Right on a resize handle move it by 10 pixels, by 50 with Shift.
    #resizeKey(handle, event) {
        if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
        event.preventDefault();
        const step = (event.shiftKey ? 50 : 10) * (event.key === "ArrowRight" ? 1 : -1) * resizeDirection(handle);
        this.#report(`resize-by|${drawnWidth(handle)}|${step}|${handle.dataset.blgColumn}`);
    }

    // A resize handle keeps its pointer (mouse, pen or touch) from the press to the release, wherever it goes, and the grid is
    // told the width its column should have, once per frame.
    #resizeColumns(grid) {
        let drag = null, frame = 0;
        const flush = () => {
            frame = 0;
            if (!drag || drag.width === drag.reported) return;
            drag.reported = drag.width;
            this.#report(`resize|${drag.width}|${drag.column}`);
        };
        const move = event => {
            if (!drag || event.pointerId !== drag.pointer) return;
            drag.width = drag.start + Math.round(event.clientX - drag.x) * drag.direction;
            if (!frame) frame = requestAnimationFrame(flush);
        };
        const end = event => {
            if (!drag || (event && event.pointerId !== drag.pointer)) return;
            if (frame) cancelAnimationFrame(frame);
            flush();
            const { handle, column } = drag;
            drag = null;
            handle.removeEventListener("pointermove", move);
            handle.removeEventListener("pointerup", end);
            handle.removeEventListener("pointercancel", end);
            this.#report(`resize-end|${column}`);
        };
        this.#listen(grid, "pointerdown", event => {
            const handle = event.target instanceof Element ? event.target.closest(RESIZE_HANDLE) : null;
            if (!handle || event.button !== 0 || drag || !grid.contains(handle)) return;
            // No text selection and no focus change in the page while the column is dragged.
            event.preventDefault();
            const start = drawnWidth(handle);
            drag = { handle, column: handle.dataset.blgColumn, pointer: event.pointerId, x: event.clientX, start, width: start, reported: start, direction: resizeDirection(handle) };
            try { handle.setPointerCapture(event.pointerId); } catch { /* A pointer that is already gone: the release follows. */ }
            handle.addEventListener("pointermove", move);
            handle.addEventListener("pointerup", end);
            handle.addEventListener("pointercancel", end);
            this.#report(`resize-start|${start}|${drag.column}`);
        });
        this.#cleanup.push(() => end(null));
    }

    // The rows' vertical scrollbar takes room from the rows. The stylesheet asks the header, the totals and the horizontal
    // scrollbar's row for the same room with scrollbar-gutter, which WebKit does not give to a box that does not scroll: the
    // header and the totals are then wider than the rows (columns that grow are drawn out of line with their cells) and the
    // horizontal scrollbar ends before the last column's edge. The room that is missing is measured and set as a custom
    // property on the grid, which a rule of this element's style sheet turns into those boxes' padding.
    #reserveGutter(grid) {
        const viewport = grid.querySelector(".blg-viewport");
        const header = grid.querySelector(".blg-header");
        if (!viewport || !header) return;
        let reserved = 0;
        const measure = () => {
            const style = getComputedStyle(header);
            const borders = (parseFloat(style.borderLeftWidth) || 0) + (parseFloat(style.borderRightWidth) || 0);
            const own = Math.max(0, header.offsetWidth - header.clientWidth - Math.round(borders));
            const missing = Math.max(0, viewport.offsetWidth - viewport.clientWidth - own);
            if (missing === reserved) return;
            reserved = missing;
            if (missing > 0) grid.style.setProperty("--_blg-gutter", missing + "px");
            else grid.style.removeProperty("--_blg-gutter");
        };
        const size = new ResizeObserver(measure);
        size.observe(viewport);
        this.#cleanup.push(() => {
            size.disconnect();
            grid.style.removeProperty("--_blg-gutter");
        });
        measure();
    }

    // The body has no native horizontal scroll: the columns move with the grid's own scrollbar. Touch drags over the rows
    // and horizontal wheel gestures (and Shift + wheel) drive that scrollbar; its scroll event and the centre clipper's
    // width are reported to the grid so offscreen columns are virtualized.
    #horizontalScroll(grid) {
        let scrollbarEl = grid.querySelector(".blg-body-horizontal-scroll-viewport");
        let clipEl = grid.querySelector(".blg-center-cols-clipper");
        let headerEl = grid.querySelector(".blg-header-container");
        let centerEl = grid.querySelector(".blg-center-cols-container");
        const scrollbar = () => (scrollbarEl && scrollbarEl.isConnected)
            ? scrollbarEl
            : (scrollbarEl = grid.querySelector(".blg-body-horizontal-scroll-viewport"));
        const clipper = () => (clipEl && clipEl.isConnected)
            ? clipEl
            : (clipEl = grid.querySelector(".blg-center-cols-clipper"));
        const getHeader = () => (headerEl && headerEl.isConnected)
            ? headerEl
            : (headerEl = grid.querySelector(".blg-header-container"));
        const getCenter = () => (centerEl && centerEl.isConnected)
            ? centerEl
            : (centerEl = grid.querySelector(".blg-center-cols-container"));
        let cachedClipWidth = clipEl ? clipEl.clientWidth : 0;
        let cachedScrollbarWidth = scrollbarEl ? scrollbarEl.clientWidth : 0;
        const hidden = element => !element || (cachedScrollbarWidth <= 0 && (cachedScrollbarWidth = element.clientWidth) <= 0);
        let startX = 0, startY = 0, scrollStartX = 0, touchStart = null;
        let lastLeft = -1, lastWidth = -1;

        const reportHorizontal = (leftOverride) => {
            const element = scrollbar();
            const left = leftOverride !== undefined ? leftOverride : (element ? element.scrollLeft : 0);
            let width = cachedClipWidth;
            if (width <= 0) {
                const clip = clipper();
                if (clip) width = cachedClipWidth = clip.clientWidth;
            }
            if (left === lastLeft && width === lastWidth) return;
            const leftChanged = left !== lastLeft;
            lastLeft = left;
            lastWidth = width;
            if (leftChanged) {
                const px = Math.floor(Math.max(0, left));
                const tx = px === 0 ? "" : `translateX(-${px}px)`;
                const h = getHeader();
                const c = getCenter();
                if (h) h.style.transform = tx;
                if (c) c.style.transform = tx;
            }
            this.#report(width > 0 ? `scroll-js|${left}|${width}` : `scroll-js|${left}`);
        };

        this.#listen(grid, "scroll", event => {
            const target = event.target;
            if (target === scrollbarEl || (target instanceof Element && target.classList.contains("blg-body-horizontal-scroll-viewport"))) {
                scrollbarEl = target;
                reportHorizontal(target.scrollLeft);
            }
        }, true);

        const resize = new ResizeObserver(entries => {
            let clipChanged = false;
            for (const entry of entries) {
                const w = entry.contentBoxSize?.[0]?.inlineSize ?? entry.contentRect.width;
                if (entry.target === clipEl) {
                    const rounded = Math.round(w);
                    if (rounded !== cachedClipWidth) {
                        cachedClipWidth = rounded;
                        clipChanged = true;
                    }
                } else if (entry.target === scrollbarEl) {
                    cachedScrollbarWidth = Math.round(w);
                }
            }
            if (clipChanged) reportHorizontal();
        });
        if (clipEl) resize.observe(clipEl);
        if (scrollbarEl) resize.observe(scrollbarEl);
        this.#cleanup.push(() => resize.disconnect());
        if (cachedClipWidth > 0) reportHorizontal();

        this.#listen(grid, "touchstart", event => {
            const element = scrollbar();
            if (touchStart !== null || event.touches.length === 0 || !event.target.closest?.(".blg-center-cols-container") || hidden(element)) return;
            startX = event.touches[0].clientX;
            startY = event.touches[0].clientY;
            scrollStartX = element.scrollLeft;
            touchStart = event.touches[0];
        }, { passive: true });

        this.#listen(grid, "touchmove", event => {
            if (touchStart === null) return;
            const touch = [...event.touches].find(candidate => candidate.identifier === touchStart.identifier);
            if (!touch) return;
            const deltaX = touch.clientX - startX;
            const deltaY = touch.clientY - startY;
            if (Math.abs(deltaX) <= Math.abs(deltaY) || Math.abs(deltaX) <= 10) return;
            event.preventDefault();
            const element = scrollbar();
            element.scrollLeft = scrollStartX - deltaX;
            reportHorizontal(element.scrollLeft);
        }, { passive: false });

        const touchEnd = () => { touchStart = null; };
        this.#listen(grid, "touchend", touchEnd, { passive: true });
        this.#listen(grid, "touchcancel", touchEnd, { passive: true });

        this.#listen(grid, "wheel", event => {
            let deltaX = event.deltaX;
            let deltaY = event.deltaY;
            if (event.shiftKey && deltaX === 0) {
                deltaX = deltaY;
                deltaY = 0;
            }

            if (Math.abs(deltaX) <= Math.abs(deltaY)) return;
            const element = scrollbar();
            if (!event.target.closest?.(".blg-viewport") || hidden(element)) return;
            const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? cachedScrollbarWidth : 1;
            const before = element.scrollLeft;
            element.scrollLeft = before + deltaX * unit;
            const after = element.scrollLeft;
            // At either end the gesture is left to the page (history swipes).
            if (after !== before) {
                event.preventDefault();
                reportHorizontal(after);
            }
        }, { passive: false });
    }

    // Dnet.Blazor measures the centre header's scrollWidth after each header render; the element measures it whenever the
    // grid or centre header resizes, or when header columns/template change (ignoring transform-only scroll mutations and body updates).
    #measureHeader(grid) {
        let frame = 0;
        let lastTemplate = "";
        const getHeader = () => {
            const header = this.dataset.header ? document.getElementById(this.dataset.header) : null;
            return header && grid.contains(header) ? header : null;
        };
        const measure = () => {
            frame = 0;
            const header = getHeader();
            if (!header) return;
            lastTemplate = header.style.gridTemplateColumns;
            const width = header.scrollWidth;
            if (width === this.#headerWidth) return;
            this.#headerWidth = width;
            this.#report(`header-width|${width}`);
        };
        const schedule = () => { if (!frame) frame = requestAnimationFrame(measure); };
        const resize = new ResizeObserver(schedule);
        resize.observe(grid);
        const header = getHeader();
        let mutation = null;
        if (header) {
            resize.observe(header);
            mutation = new MutationObserver(records => {
                for (const record of records) {
                    if (record.type === "childList" || header.style.gridTemplateColumns !== lastTemplate) {
                        schedule();
                        return;
                    }
                }
            });
            mutation.observe(header, { attributes: true, attributeFilter: ["style"], childList: true });
        }

        this.#cleanup.push(() => {
            resize.disconnect();
            mutation?.disconnect();
            if (frame) cancelAnimationFrame(frame);
        });
        schedule();
    }

    // Blazor's virtualization observers (blg-interop.js init): the spacers before and after the rendered rows are the first and
    // last children of .blg-viewport.
    #virtualize(grid) {
        const viewport = grid.querySelector(".blg-viewport");
        if (!viewport) return;
        const rootMargin = Number(this.dataset.rootMargin || 50);
        let spacers = null;
        let intersection = null;
        const spacerObservers = [];

        const closestScrollContainer = element => {
            for (let current = element; current; current = current.parentElement) {
                if (getComputedStyle(current).overflowY !== "visible") return current;
            }

            return null;
        };

        const stop = () => {
            intersection?.disconnect();
            intersection = null;
            spacerObservers.splice(0).forEach(observer => observer.disconnect());
            spacers = null;
        };

        let paged = false;
        let rowHeight = 40, extraRows = 0, limit = 0, reportDistance = 40;
        let cachedClientHeight = 0, surfaceHeight = 0;
        let offset = 0, lastTop = 0, reportedTop = NaN, pageAnchor = 0;
        let dragging = false, touchHeld = false, localUntil = 0, idleTimer;
        const syncMetrics = () => {
            cachedClientHeight = viewport.clientHeight;
        };
        const clientHeight = () => cachedClientHeight || viewport.clientHeight;
        const maxTop = () => Math.max(0, (surfaceHeight || viewport.scrollHeight) - clientHeight());
        const logicalTop = () => lastTop + offset * rowHeight;
        const stride = () => Math.max(4 * clientHeight(), Math.min(32768, limit / 32));
        const reportWindow = () => {
            reportedTop = lastTop;
            this.#report(`window|${lastTop}|${offset}|${limit}|${clientHeight()}`);
        };
        const seek = (top, refreshMetrics = false) => {
            if (refreshMetrics || cachedClientHeight <= 0) syncMetrics();
            const physicalMax = refreshMetrics
                ? Math.max(0, viewport.scrollHeight - clientHeight())
                : maxTop();
            lastTop = top;
            offset = Math.round(extraRows * Math.min(1, top / (physicalMax || 1)));
            pageAnchor = logicalTop();
            reportWindow();
        };
        const settle = () => {
            if (!paged || dragging || touchHeld) return;
            localUntil = 0;
            if (Math.abs(logicalTop() - pageAnchor) < stride()) return;
            // Keep a full gesture's worth of native travel on each side. Move by whole rows
            // so that repositioning the scrollbar preserves the exact pixel inside the row.
            const logical = logicalTop();
            const physicalMax = maxTop();
            const logicalMax = physicalMax + extraRows * rowHeight;
            const reserve = Math.min(physicalMax / 2, 2 * stride());
            const target = Math.min(Math.max(logical * physicalMax / logicalMax, Math.min(reserve, logical)),
                physicalMax - Math.min(reserve, logicalMax - logical));
            const nextOffset = Math.max(0, Math.min(extraRows, Math.round((logical - target) / rowHeight)));
            pageAnchor = logical;
            if (nextOffset === offset) return;
            offset = nextOffset;
            viewport.scrollTop = logical - offset * rowHeight;
            lastTop = viewport.scrollTop;
            reportWindow();
        };
        const idle = () => {
            clearTimeout(idleTimer);
            idleTimer = setTimeout(settle, 160);
        };
        const localInput = () => { localUntil = performance.now() + 200; };
        this.#listen(viewport, "wheel", localInput, { passive: true });
        this.#listen(viewport, "keydown", localInput, true);
        this.#listen(viewport, "touchstart", () => { touchHeld = true; }, { passive: true });
        const touchEnd = () => { touchHeld = false; localInput(); idle(); };
        this.#listen(viewport, "touchend", touchEnd);
        this.#listen(viewport, "touchcancel", touchEnd);
        this.#listen(viewport, "pointerdown", event => {
            const rect = viewport.getBoundingClientRect();
            // Overlay scrollbars occupy no layout gutter, but still target the viewport.
            const gutter = Math.max(16, rect.width - viewport.clientWidth);
            dragging = event.target === viewport && (event.clientX >= rect.right - gutter
                || event.clientX <= rect.left + gutter);
        });
        const pointerEnd = () => { dragging = false; idle(); };
        this.#listen(window, "pointerup", pointerEnd);
        this.#listen(window, "pointercancel", pointerEnd);
        this.#listen(viewport, "scrollend", idle);
        this.#listen(viewport, "scroll", () => {
            if (!paged) return;
            const top = Math.max(0, Math.min(maxTop(), viewport.scrollTop));
            if (lastTop === top) return;
            const local = touchHeld || performance.now() <= localUntil;
            if (dragging || top === 0 || top === maxTop() || (!local && Math.abs(top - lastTop) > clientHeight())) {
                seek(top);
            } else {
                lastTop = top;
                if (local) localInput(); // Includes continued inertial motion.
                if (Math.abs(top - reportedTop) >= reportDistance) reportWindow();
            }
            idle();
        }, { passive: true });

        const start = () => {
            const first = viewport.firstElementChild;
            const last = viewport.lastElementChild;
            if (paged || !first || !last || first === last || first.classList.contains("blg-viewport-wrapper") || last.classList.contains("blg-viewport-wrapper")) {
                stop();
                return;
            }

            if (spacers && spacers[0] === first && spacers[1] === last) return;
            stop();
            spacers = [first, last];
            const [before, after] = spacers;
            const root = closestScrollContainer(before);
            (root || document.documentElement).style.overflowAnchor = "none";
            intersection = new IntersectionObserver(entries => {
                for (const entry of entries) {
                    if (paged || !entry.isIntersecting) continue;
                    const beforeRect = before.getBoundingClientRect();
                    const afterRect = after.getBoundingClientRect();
                    const separation = afterRect.top - beforeRect.bottom;
                    const container = entry.rootBounds ? entry.rootBounds.height : innerHeight;
                    if (entry.target === before) {
                        this.#report(`before|${entry.intersectionRect.top - entry.boundingClientRect.top}|${separation}|${container}`);
                    } else if (entry.target === after && after.offsetHeight > 0) {
                        // Both spacers are visible at start-up; only the "before" one asks for the initial rows.
                        this.#report(`after|${entry.boundingClientRect.bottom - entry.intersectionRect.bottom}|${separation}|${container}`);
                    }
                }
            }, { root, rootMargin: `${rootMargin}px`, threshold: 0 });
            for (const spacer of spacers) {
                intersection.observe(spacer);
                // Without thresholds a resized spacer that stays visible raises no new callback: observe it again.
                const observer = new MutationObserver(() => {
                    intersection.unobserve(spacer);
                    intersection.observe(spacer);
                });
                observer.observe(spacer, { attributes: true });
                spacerObservers.push(observer);
            }
        };

        const configure = () => {
            this.#clearHover?.();
            const [count, height, , overscan] = (this.dataset.geometry || "").split("|").map(Number);
            limit = Number(this.dataset.surfaceLimit);
            const wasPaged = paged;
            rowHeight = Math.max(1, height);
            // Update every row so vertical scroll keeps steady per-frame main-thread commits (99.7% full frames at 120 Hz)
            // instead of bursting multiple rows every few frames and triggering compositor-only partial frames.
            reportDistance = Math.max(1, Math.min(rootMargin, rowHeight));
            const surfaceRows = Math.max(1, Math.floor(limit / rowHeight));
            surfaceHeight = Math.min(count || 0, surfaceRows) * rowHeight;
            extraRows = Math.max(0, count - surfaceRows);
            paged = extraRows > 0;
            if (paged || wasPaged) {
                viewport.style.overflowAnchor = "none";
                // Dataset changes preserve the browser's (possibly clamped) physical position.
                // Re-read it after the new spacer sizes have taken effect.
                seek(Math.max(0, viewport.scrollTop), true);
            }
            start();
        };
        const geometry = new MutationObserver(configure);
        geometry.observe(this, { attributes: true, attributeFilter: ["data-geometry", "data-surface-limit"] });
        const size = new ResizeObserver(() => {
            syncMetrics();
            if (paged) reportWindow();
        });
        size.observe(viewport);
        const children = new MutationObserver(start);
        children.observe(viewport, { childList: true });
        configure();
        this.#virtual = {
            dispose: () => {
                clearTimeout(idleTimer);
                geometry.disconnect();
                size.disconnect();
                children.disconnect();
                stop();
            },
        };
    }
}

if (!customElements.get("dnet-blgrid-behaviors")) customElements.define("dnet-blgrid-behaviors", DnetBlgridBehaviors);
