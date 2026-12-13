// Cursors contain offsets only. Keep the DOM bounded even for one very long line.
export function markdownPage(text, {offset, line}) {
    let stop = Math.min(offset + 120000, text.length);
    if (stop < text.length && /[\uD800-\uDBFF]/.test(text[stop-1])) stop--;
    const part = text.slice(offset,stop);
    const lines = [];
    let start = 0;
    while (lines.length < 3000 && start < part.length) {
        const end = part.indexOf("\n",start);
        if (end < 0) {
            // Defer a partial line unless it alone fills the entire page.
            if (start && stop < text.length) break;
            lines.push(part.slice(start));
            start = part.length;
            break;
        }
        lines.push(part.slice(start,end));
        start = end+1;
    }
    let position = offset+start;
    // A line of exactly 120,000 units can end just outside the slice.
    if (position === stop && text[position] === "\n" && text[position-1] !== "\n") position++;
    const last = line+lines.length-1;
    const next = position < text.length
        ? {offset:position,line:last + (text[position-1] === "\n" ? 1 : 0)} : null;
    return {lines,first:line,last,next};
}
