// <dnet-blgrid-behaviors hidden data-header="…" data-virtualize data-root-margin="…">: BlgGrid's browser behaviour, the
// counterpart of Dnet.Blazor's blg-interop.js (window.blginterop), as a renderer-independent light-DOM element
// (ADR-0006, ADR-0013). The element sits inside the grid's container (its parent) and:
//   - toggles blg-hover-class on every cell of the hovered row (row spans included) and moves focus between grid cells
//     with the arrow keys, Home/End and PageUp/PageDown, as blg-interop.js does;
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
//       "mouseleave"                                the pointer left the grid.
// The renderer never reads or writes `value`; the element writes only the hover class and the grid cells' tabindex, as
// blg-interop.js does. The grid has no row element: a row is the cells that share data-blg-row-index.
let blgPerfSheet = null;
function ensureBlgPerfStyles() {
    if (blgPerfSheet || typeof CSSStyleSheet === "undefined" || !("adoptedStyleSheets" in document)) return;
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(".blg-center-cols-container, .blg-header-container { will-change: transform; }");
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
    blgPerfSheet = sheet;
}

class DnetBlgridBehaviors extends HTMLElement {
    #value = "";
    #cleanup = [];
    #headerWidth = -1;
    #virtual = null;
    #clearHover = null;

    get value() {
        return this.#value;
    }

    connectedCallback() {
        const grid = this.parentElement;
        if (!grid) return;
        ensureBlgPerfStyles();
        this.#listen(grid, "mouseleave", () => this.#report("mouseleave"));
        this.#hover(grid);
        this.#listen(grid, "click", event => {
            if (event.target.closest?.('[role="gridcell"]')) event.preventDefault();
        });
        this.#listen(grid, "keydown", event => this.#keyDown(grid, event));
        this.#listen(document, "keydown", event => this.#escape(grid, event));
        this.#horizontalScroll(grid);
        this.#measureHeader(grid);
        if (this.hasAttribute("data-virtualize")) this.#virtualize(grid);
    }

    disconnectedCallback() {
        for (const dispose of this.#cleanup.splice(0)) dispose();
        this.#virtual?.dispose();
        this.#virtual = null;
        this.#headerWidth = -1;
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

    #keyDown(grid, event) {
        const key = event.key;
        if (key !== "ArrowLeft" && key !== "ArrowRight" && key !== "ArrowUp" && key !== "ArrowDown"
            && key !== "Home" && key !== "End" && key !== "PageUp" && key !== "PageDown") {
            return;
        }
        const cell = event.target.closest?.('[role="gridcell"]');
        const center = grid.querySelector(".blg-center-cols-container");
        if (!cell || !center || !center.contains(cell)) return;
        const cells = Array.from(center.querySelectorAll('[role="gridcell"]'));
        const row = Number(cell.getAttribute("aria-rowindex"));
        const column = Number(cell.getAttribute("aria-colindex"));
        const sameRow = candidate => Number(candidate.getAttribute("aria-rowindex")) === row;
        const candidatesInRow = cells.filter(sameRow);
        let target = null;
        if (key === "ArrowLeft") {
            target = candidatesInRow.filter(candidate => Number(candidate.getAttribute("aria-colindex")) < column).pop();
        } else if (key === "ArrowRight") {
            target = candidatesInRow.find(candidate => Number(candidate.getAttribute("aria-colindex")) > column);
        } else if (key === "ArrowUp" || key === "ArrowDown") {
            // The rows that hold a detail panel's space have no grid cells: the focus moves past them.
            const step = key === "ArrowUp" ? -1 : 1;
            let next = row + step;
            while (center.querySelector(`.blg-row-detail-space[data-blg-row-index="${next}"]`)) next += step;
            target = cells.find(candidate => Number(candidate.getAttribute("aria-rowindex")) === next && Number(candidate.getAttribute("aria-colindex")) === column);
        } else if (key === "Home") {
            target = event.ctrlKey ? cells[0] : candidatesInRow[0];
        } else if (key === "End") {
            target = event.ctrlKey ? cells[cells.length - 1] : candidatesInRow[candidatesInRow.length - 1];
        } else {
            const visibleRows = [...new Set(cells.map(candidate => candidate.getAttribute("aria-rowindex")))];
            const currentRow = visibleRows.indexOf(String(row));
            const pageRow = key === "PageUp"
                ? visibleRows[Math.max(0, currentRow - Math.max(1, visibleRows.length - 1))]
                : visibleRows[Math.min(visibleRows.length - 1, currentRow + Math.max(1, visibleRows.length - 1))];
            target = cells.find(candidate => candidate.getAttribute("aria-rowindex") === pageRow && Number(candidate.getAttribute("aria-colindex")) === column);
        }

        event.preventDefault();
        if (!target) return;
        const activeTabStops = center.querySelectorAll('[role="gridcell"][tabindex="0"]');
        for (let i = 0; i < activeTabStops.length; i++) activeTabStops[i].setAttribute("tabindex", "-1");
        if (cell.getAttribute("tabindex") !== "-1") cell.setAttribute("tabindex", "-1");
        target.setAttribute("tabindex", "0");
        target.focus();
        if (key === "ArrowLeft" || key === "ArrowRight" || key === "Home" || key === "End") {
            const clipper = grid.querySelector(".blg-center-cols-clipper");
            const scrollbar = grid.querySelector(".blg-body-horizontal-scroll-viewport");
            if (clipper && scrollbar && scrollbar.scrollWidth > scrollbar.clientWidth) {
                const cRect = clipper.getBoundingClientRect();
                const tRect = target.getBoundingClientRect();
                if (tRect.right > cRect.right) scrollbar.scrollLeft += tRect.right - cRect.right;
                else if (tRect.left < cRect.left) scrollbar.scrollLeft -= cRect.left - tRect.left;
            }
        }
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
