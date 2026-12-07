// Copies the marked regions of samples/Dnet.NetWasm.Examples into the guides, so every example in docs/guide compiles and runs
// (tools/check-external-consumer.sh builds and tests that app against the packed packages).
//   node tools/docs-snippets.mjs           rewrite the guides
//   node tools/docs-snippets.mjs --check   fail when a guide is stale or names an unknown snippet
// In the sources a region is delimited by lines containing <snippet name="…"> and </snippet> (in any comment syntax); in the
// Markdown, by <!-- snippet: name --> and <!-- /snippet -->.
import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, extname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const sourceDir = join(root, "samples/Dnet.NetWasm.Examples");
const guideDir = join(root, "docs/guide");
const languages = { ".cs": "csharp", ".nwui": "razor", ".mjs": "js", ".html": "html" };
const check = process.argv.includes("--check");

const walk = (d) => readdirSync(d, { withFileTypes: true }).flatMap((e) =>
    e.isDirectory() ? (["bin", "obj"].includes(e.name) ? [] : walk(join(d, e.name))) : [join(d, e.name)]);

const snippets = new Map();
for (const file of walk(sourceDir).filter((f) => languages[extname(f)])) {
    const lines = readFileSync(file, "utf8").split("\n");
    let open = null;
    lines.forEach((line, index) => {
        const start = line.match(/<snippet name="([^"]+)">/);
        if (start) { open = { name: start[1], from: index + 1 }; return; }
        if (line.includes("</snippet>") && open) {
            const body = lines.slice(open.from, index);
            const indent = Math.min(...body.filter((l) => l.trim()).map((l) => l.match(/^ */)[0].length));
            if (snippets.has(open.name)) throw new Error(`Snippet ${open.name} is defined twice.`);
            snippets.set(open.name, { language: languages[extname(file)], file: relative(root, file), code: body.map((l) => l.slice(indent)).join("\n") });
            open = null;
        }
    });
    if (open) throw new Error(`${relative(root, file)}: snippet ${open.name} is not closed.`);
}

const used = new Set();
const problems = [];
for (const file of readdirSync(guideDir).filter((f) => f.endsWith(".md")).map((f) => join(guideDir, f))) {
    const text = readFileSync(file, "utf8");
    const updated = text.replace(/<!-- snippet: ([\w-]+) -->\n[\s\S]*?<!-- \/snippet -->/g, (_, name) => {
        const snippet = snippets.get(name);
        if (!snippet) { problems.push(`${relative(root, file)}: unknown snippet ${name}`); return _; }
        used.add(name);
        return `<!-- snippet: ${name} -->\n\`\`\`${snippet.language}\n${snippet.code}\n\`\`\`\n<!-- /snippet -->`;
    });
    if (updated !== text) {
        if (check) problems.push(`${relative(root, file)} is stale`);
        else writeFileSync(file, updated);
    }
}
const unused = [...snippets.keys()].filter((name) => !used.has(name));
if (problems.length) {
    console.error(problems.join("\n") + "\nRun: node tools/docs-snippets.mjs");
    process.exit(1);
}
console.log(`${check ? "Guides are current" : "Guides updated"}: ${used.size} snippets from samples/Dnet.NetWasm.Examples` +
    (unused.length ? ` (not used: ${unused.join(", ")})` : "") + ".");
