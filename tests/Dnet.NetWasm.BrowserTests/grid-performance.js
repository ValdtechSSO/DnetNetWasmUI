() => {
    const grid = document.querySelector(".blg-center-cols-container");
    const viewport = document.querySelector(".blg-viewport");
    // Both renderers expose the same cell semantics. Blazor renders cells without a row host.
    const cells = column => grid.querySelectorAll(`[role="gridcell"][aria-colindex="${column}"]`);
    const firstName = () => cells(1)[0]?.textContent.trim();
    const count = () => Number(grid.getAttribute("aria-rowcount"));
    const frame = () => new Promise(resolve => requestAnimationFrame(resolve));

    async function until(predicate, description) {
        const deadline = performance.now() + 30000;
        while (!predicate()) {
            if (performance.now() > deadline)
                throw Error(description + ": rowcount=" + count() + ", first row=" + firstName());
            await frame();
        }
    }

    window.gridPerf = {
        async ready(rows) {
            await until(() => count() === rows && firstName() === "Person 0", "Initial rows");
            await frame();
            await frame();
        },

        arm({operation, rows}) {
            const checks = {
                filter() {
                    const rendered = cells(1);
                    return count() === rows / 10 && rendered[0]?.textContent.trim() === "Match 9"
                        && Array.from(rendered).every(el => el.textContent.trim().startsWith("Match "));
                },
                refine() {
                    // "Match 9" after "Match": every rendered name starts with it, and fewer rows remain.
                    const rendered = cells(1);
                    return count() > 0 && count() < rows / 10 && rendered[0]?.textContent.trim() === "Match 9"
                        && Array.from(rendered).every(el => el.textContent.trim().startsWith("Match 9"));
                },
                sort() {
                    const rendered = cells(2);
                    return count() === rows && document.querySelector('[title="Rank"][aria-sort="ascending"]')
                        && rendered.length > 1 && Array.from(rendered).every((el, i) => el.textContent.trim() === String(i));
                },
                update() {
                    // The wide fixture's 17th column is the greeting: every mounted row is among the 1,000 updated ones.
                    const rendered = cells(17);
                    return rendered.length > 1 && Array.from(rendered).every(el => el.textContent.trim() === "Updated");
                },
                sortDecimal() {
                    // Sales ascending, after the first update: its 1,000 rows lead, the lowest is row 999's -1000.
                    return count() === rows && document.querySelector('[title="Sales"][aria-sort="ascending"]')
                        && salesAscending() && cells(19)[0]?.textContent.trim() === "-1000";
                },
                updateSorted() {
                    // The second update moves its rows below the first's: row 999 leads again, with -2000.
                    return count() === rows && salesAscending() && cells(19)[0]?.textContent.trim() === "-2000"
                        && Array.from(cells(17)).every(el => el.textContent.trim() === "Updated");
                },
                group() {
                    const labels = Array.from(grid.querySelectorAll(".blg-tree-group-content"), el => el.textContent.trim());
                    return count() === 10 && new Set(labels).size === 10
                        && labels.every(label => /^Team [0-9]$/.test(label));
                },
                sortSales() {
                    // Sales ascending without an update: rank 0's 0.5 leads.
                    return count() === rows && document.querySelector('[title="Sales"][aria-sort="ascending"]')
                        && salesAscending() && cells(19)[0]?.textContent.trim() === "0.5";
                },
                groupAge() {
                    // The wide fixture's ages, 18 to 92: 75 collapsed groups named by their number.
                    const labels = Array.from(grid.querySelectorAll(".blg-tree-group-content"), el => el.textContent.trim());
                    return count() === 75 && labels.length > 1 && labels.every(label => /^[0-9]{2}$/.test(label));
                },
                ungroup() {
                    // Any column: the grid may be scrolled sideways, and it mounts only the columns in view.
                    return count() === rows && !grid.querySelector(".blg-tree-group-content")
                        && grid.querySelectorAll('[role="gridcell"]').length > 1;
                },
            };
            function salesAscending() {
                const sales = Array.from(cells(19), el => Number(el.textContent.trim()));
                return sales.length > 1 && sales.every((value, i) => i === 0 || sales[i - 1] < value);
            }
            // Capture before the grid's handler. End one rAF after the expected DOM is observed in a frame.
            const event = operation === "filter" || operation === "refine" ? "input" : "click";
            this.result = new Promise((resolve, reject) => {
                const timer = setTimeout(() => reject(Error("Missing " + event + " for " + operation)), 30000);
                window.addEventListener(event, async () => {
                    clearTimeout(timer);
                    const start = performance.now();
                    try {
                        await frame();
                        await until(checks[operation], operation);
                        await frame();
                        resolve(performance.now() - start);
                    } catch (error) {
                        reject(error);
                    }
                }, {once: true, capture: true});
            });
        },

        // The columns at one end of the grid: the wide fixture mounts only those in view.
        async columns(end) {
            const horizontal = document.querySelector(".blg-body-horizontal-scroll-viewport");
            horizontal.scrollLeft = end ? horizontal.scrollWidth : 0;
            await until(() => cells(end ? 19 : 2).length > 1 || grid.querySelector(".blg-tree-group-content"), "Columns in view");
            await frame();
        },

        // The linear memory of the app's WebAssembly instance, which only grows: what the page has needed so far.
        memory() {
            const sizes = (window.__gridPerfMemories ?? []).map(memory => memory.buffer.byteLength);
            return sizes.length ? Math.max(...sizes) : null;
        },

        async endOfScroll(rows) {
            const start = performance.now();
            let lastVisible = null;
            let reached = false;
            do {
                viewport.scrollTop = viewport.scrollHeight;
                await frame();
                await frame();
                const bounds = viewport.getBoundingClientRect();
                const hit = document.elementFromPoint(bounds.left + 25, bounds.top + viewport.clientHeight - 2);
                lastVisible = hit?.closest('[role="gridcell"][aria-colindex="1"]')?.textContent.trim() ?? null;
                const last = Array.from(cells(1)).at(-1);
                if (last?.textContent.trim() === "Match " + (rows - 1)) {
                    const rect = last.getBoundingClientRect();
                    const top = Math.max(bounds.top, rect.top);
                    const bottom = Math.min(bounds.top + viewport.clientHeight, rect.bottom);
                    reached = bottom > top && last.contains(document.elementFromPoint(bounds.left + 25, (top + bottom) / 2));
                }
            } while (!reached && performance.now() - start < 5000);
            return { reached, lastVisible, scrollTop: viewport.scrollTop, scrollHeight: viewport.scrollHeight,
                viewportHeight: viewport.clientHeight,
                lastMountedTopRelativePx: Array.from(cells(1)).at(-1)?.getBoundingClientRect().top - viewport.getBoundingClientRect().top,
                lastMountedName: Array.from(cells(1)).at(-1)?.textContent.trim() };
        },

        async scroll() {
            const durationMs = 1200;
            const distance = 6000;
            const frames = [];
            let maxRows = 0;
            const bounds = viewport.getBoundingClientRect();
            const x = bounds.left + 25;
            const ys = [2, viewport.clientHeight / 2, viewport.clientHeight - 2].map(y => bounds.top + y);
            async function sweep(direction) {
                let blanks = 0;
                let moved = 0;
                let previous = await frame();
                const start = previous;
                while (moved < distance) {
                    const now = await frame();
                    frames.push(now - previous);
                    previous = now;
                    maxRows = Math.max(maxRows, cells(1).length);
                    if (ys.some(y => !document.elementFromPoint(x, y)?.closest('[role="gridcell"]'))) blanks++;
                    const next = Math.round(distance * Math.min(1, (now - start) / durationMs));
                    viewport.scrollBy(0, direction * (next - moved));
                    moved = next;
                }
                return blanks;
            }
            const blankDown = await sweep(1);
            // Verify 150 logical rows of travel, independently of any internal scrollTop rebasing.
            await until(() => {
                const visible = document.elementFromPoint(x, ys[1])?.closest('[role="gridcell"][aria-colindex="1"]');
                const index = Number(visible?.textContent.trim().split(" ")[1]);
                return index >= 150 && index < 150 + Math.ceil(viewport.clientHeight / 40);
            }, "Scrolled window");
            const blankUp = await sweep(-1);
            await until(() => firstName() === "Person 0", "Scroll reset");
            await frame();
            return { FramesMs: frames, MaxMountedRows: maxRows, DistancePx: distance,
                BlankSamples: blankDown + blankUp, BlankDown: blankDown, BlankUp: blankUp };
        },
    };
}
