() => {
    const v = document.querySelector('.blg-viewport');
    const grid = v.querySelector('[role=grid]');
    const at = y => {
        const r = v.getBoundingClientRect();
        const cell = document.elementFromPoint(r.left + 25, r.top + y)?.closest('[role=gridcell]');
        return Number(cell?.getAttribute('aria-rowindex')) || 0;
    };
    const trace = [];
    function record(kind) {
        const first = grid.querySelector('[aria-colindex="1"]');
        trace.push({kind, scrollTop: v.scrollTop, top: at(2), bottom: at(v.clientHeight - 2),
            mounted: Number(first?.getAttribute('aria-rowindex')), count: grid.getAttribute('aria-rowcount')});
    }
    const behavior = document.querySelector('dnet-blgrid-behaviors');
    window.view = {
        trace, observe() {
            behavior.addEventListener('change', () => record(behavior.value.split('|')[0]));
            new MutationObserver(() => record('rows')).observe(grid, {subtree: true, childList: true});
        },
        v, grid, top: () => at(2), bottom: () => at(v.clientHeight - 2),
        seek: fraction => v.scrollTop = fraction * (v.scrollHeight - v.clientHeight),
        frames: async (count) => {
            while (count-- > 0) await new Promise(requestAnimationFrame);
        }
    };
}
