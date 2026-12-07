// Builds docs/migration/component-matrix.md and docs/migration/dependency-scan.md from a DnetBlazor
// checkout (the source of truth) plus docs/migration/status.json (the port status, kept by hand).
//
//   node tools/inventory/build-matrix.mjs --from ../DnetBlazor
//
// Parameters are extracted with DnetBlazor's own tools/component-parameters.mjs, so the inventory
// counts what the fact sheet counts. Everything is read from source on each run.
import { execFileSync } from "node:child_process";
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { basename, extname, join, relative, resolve } from "node:path";
import { pathToFileURL } from "node:url";

const root = resolve(import.meta.dirname, "../..");
const args = process.argv.slice(2);
const fromIndex = args.indexOf("--from");
if (fromIndex < 0) {
    console.error("Usage: node tools/inventory/build-matrix.mjs --from <DnetBlazor checkout>");
    process.exit(2);
}
const upstream = resolve(args[fromIndex + 1]);
const commit = execFileSync("git", ["-C", upstream, "rev-parse", "HEAD"], { encoding: "utf8" }).trim();
const { extractParameters } = await import(pathToFileURL(join(upstream, "tools/component-parameters.mjs")).href);
const status = JSON.parse(readFileSync(join(root, "docs/migration/status.json"), "utf8"));

const componentsRoot = join(upstream, "src/Dnet.Blazor/Components");
const libraryRoot = join(upstream, "src/Dnet.Blazor");
const pagesRoot = join(upstream, "samples/Dnet.Shared/Pages");
const testRoots = [join(upstream, "tests/Dnet.Blazor.UnitTests"), join(upstream, "tests/Dnet.Blazor.BrowserTests")];

const walk = (dir) => !existsSync(dir) ? [] : readdirSync(dir, { withFileTypes: true }).flatMap((e) => {
    const p = join(dir, e.name);
    if (e.isDirectory()) return ["bin", "obj", "node_modules", "goldens"].includes(e.name) ? [] : walk(p);
    return [p];
});
const read = (p) => readFileSync(p, "utf8");
const rel = (p) => relative(upstream, p).split("\\").join("/");

const patterns = {
    js: /\bIJSRuntime\b|\bIJSObjectReference\b|\bDotNetObjectReference\b|\bJSInvokable\b|\bInvoke(?:Void)?Async\s*</,
    interop: /\bDnetInterop\b/,
    reflection: /\.GetPropert(?:y|ies)\s*\(|\bPropertyInfo\b|\bMethodInfo\b|\bActivator\.|\bGetCustomAttributes?\b|\bType\.GetType\s*\(|\.GetField\s*\(|\bBindingFlags\b/,
    expression: /\bExpression<|\bExpression\.(?:Lambda|Property|Parameter|Call)\b|\.Compile\s*\(\s*\)/,
    dynamicLinq: /System\.Linq\.Dynamic|\bDynamicExpressionParser\b/,
    dataAnnotations: /System\.ComponentModel\.DataAnnotations|\bValidationAttribute\b|\bDisplayAttribute\b|\[Required\b|\[Display\b/,
    editContext: /\bEditContext\b|\bFieldIdentifier\b|\bInputBase</,
    resx: /\bResourceManager\b|\bIStringLocalizer\b/,
    dynamic: /\bdynamic\b\s+\w/,
    timers: /\bSystem\.Threading\.Timer\b|\bnew Timer\s*\(|\bTask\.Delay\b/,
    renderTree: /\bRenderTreeBuilder\b|\bBuildRenderTree\b/,
    cascading: /\bCascadingParameter\b|\bCascadingValue\b/,
    elementRef: /\bElementReference\b/,
};

function scan(files) {
    const hits = {};
    for (const [name, pattern] of Object.entries(patterns)) {
        hits[name] = files.filter((f) => pattern.test(read(f))).map(rel);
    }
    return hits;
}

function publicTypes(files) {
    const types = [];
    for (const f of files) {
        if (f.endsWith(".razor")) {
            types.push(basename(f, ".razor") + (/@typeparam\s+(\w+)/.exec(read(f)) ? "<" + /@typeparam\s+(\w+)/.exec(read(f))[1] + ">" : ""));
        } else if (f.endsWith(".cs")) {
            for (const m of read(f).matchAll(/public\s+(?:sealed\s+|static\s+|abstract\s+|partial\s+)*(class|enum|record|interface|struct)\s+(\w+(?:<[^>]+>)?)/g)) {
                types.push(m[2] + (m[1] === "enum" ? " (enum)" : m[1] === "interface" ? " (interface)" : ""));
            }
        }
    }
    return [...new Set(types)];
}

function tokens(files) {
    const set = new Set();
    for (const f of files.filter((x) => x.endsWith(".css"))) {
        for (const m of read(f).matchAll(/var\(\s*(--dnet-(?!sys-|ref-)[a-z0-9-]+)/g)) set.add(m[1]);
    }
    return [...set].sort();
}

function cssClasses(files) {
    const set = new Set();
    for (const f of files.filter((x) => x.endsWith(".css"))) {
        for (const m of read(f).matchAll(/\.((?:dnet|blg|bl)-[a-zA-Z0-9_-]+)/g)) set.add(m[1]);
    }
    return set.size;
}

function parameters(files) {
    const all = [];
    for (const f of files.filter((x) => x.endsWith(".razor") || x.endsWith(".razor.cs"))) {
        for (const p of extractParameters(read(f))) all.push({ ...p, file: basename(f) });
    }
    return all;
}

const allPages = walk(pagesRoot).filter((f) => f.endsWith(".razor"));
const allTests = testRoots.flatMap(walk).filter((f) => f.endsWith(".cs"));
const families = readdirSync(componentsRoot, { withFileTypes: true })
    .filter((e) => e.isDirectory() && e.name !== "Assets")
    .map((e) => e.name)
    .sort();

const rows = [];
const details = [];
for (const family of families) {
    const files = walk(join(componentsRoot, family));
    const code = files.filter((f) => [".razor", ".cs", ".js"].includes(extname(f)) || f.endsWith(".razor.cs"));
    const params = parameters(files);
    const events = params.filter((p) => /EventCallback|Func<.*Task|Action/.test(p.type));
    const slots = params.filter((p) => /RenderFragment/.test(p.type));
    const hits = scan(code);
    const familyKey = family.toLowerCase();
    const aliases = status.families[family]?.samples ?? [family];
    const pages = allPages.filter((p) => aliases.some((a) => basename(p, ".razor").toLowerCase() === a.toLowerCase() || rel(p).toLowerCase().includes("/" + a.toLowerCase() + "/")));
    const tests = allTests.filter((t) => basename(t).toLowerCase().includes(familyKey) || aliases.some((a) => basename(t).toLowerCase().startsWith(a.toLowerCase())));
    const jsFiles = files.filter((f) => f.endsWith(".js")).map(rel);
    const lines = code.concat(files.filter((f) => f.endsWith(".css"))).reduce((n, f) => n + read(f).split("\n").length, 0);
    const st = status.families[family] ?? {};
    const risk = [
        hits.js.length || hits.interop.length || jsFiles.length ? "JS" : "",
        hits.reflection.length ? "reflection" : "",
        hits.expression.length ? "expressions" : "",
        hits.dataAnnotations.length || hits.editContext.length ? "forms" : "",
        hits.cascading.length ? "cascading" : "",
        hits.renderTree.length ? "render-tree" : "",
    ].filter(Boolean).join(", ");
    rows.push({ family, st, lines, params: params.length, events: events.length, slots: slots.length, tokens: tokens(files).length, pages: pages.length, tests: tests.length, risk });
    details.push([
        `### ${family}`,
        "",
        `- **Phase / status:** ${st.phase ?? "?"} / \`${st.status ?? "pending"}\`${st.target ? ` — target: ${st.target}` : ""}`,
        st.notes ? `- **Notes:** ${st.notes}` : null,
        `- **Public types:** ${publicTypes(files).join(", ") || "—"}`,
        `- **Parameters (${params.length}):** ${params.map((p) => `${p.name}: \`${p.type}\``).join(", ") || "—"}`,
        `- **Events (${events.length}):** ${events.map((p) => p.name).join(", ") || "—"}`,
        `- **Slots (${slots.length}):** ${slots.map((p) => p.name).join(", ") || "—"}`,
        `- **Public tokens read (${tokens(files).length}), CSS classes (${cssClasses(files)}):** ${tokens(files).join(" ") || "—"}`,
        `- **JS:** ${[...jsFiles, ...hits.js, ...hits.interop].filter((v, i, a) => a.indexOf(v) === i).join(", ") || "—"}`,
        `- **Risks found in source:** ${Object.entries(hits).filter(([k, v]) => v.length && !["js", "interop"].includes(k)).map(([k, v]) => `${k} (${v.map((x) => basename(x)).join(", ")})`).join("; ") || "—"}`,
        `- **Samples:** ${pages.map(rel).join(", ") || "—"}`,
        `- **Upstream tests:** ${tests.map((t) => basename(t)).join(", ") || "—"}`,
        `- **Target tests:** ${(st.tests ?? []).join(", ") || "—"}`,
        `- **Commit:** ${st.commit ?? "—"}`,
        "",
    ].filter((l) => l !== null).join("\n"));
}

const table = [
    "| Family | Phase | Status | Target | Lines | Params | Events | Slots | Tokens | Samples | Upstream tests | Risks |",
    "|---|---:|---|---|---:|---:|---:|---:|---:|---:|---:|---|",
    ...rows.map((r) => `| ${r.family} | ${r.st.phase ?? "?"} | \`${r.st.status ?? "pending"}\` | ${r.st.target ?? "—"} | ${r.lines} | ${r.params} | ${r.events} | ${r.slots} | ${r.tokens} | ${r.pages} | ${r.tests} | ${r.risk || "—"} |`),
];

const counts = rows.reduce((acc, r) => { const s = r.st.status ?? "pending"; acc[s] = (acc[s] ?? 0) + 1; return acc; }, {});
writeFileSync(join(root, "docs/migration/component-matrix.md"), [
    "# Component matrix",
    "",
    `Generated by \`tools/inventory/build-matrix.mjs\` from DnetBlazor \`${commit}\` and \`docs/migration/status.json\`. Do not edit by hand: change the status file and regenerate.`,
    "",
    `Status counts: ${Object.entries(counts).map(([k, v]) => `\`${k}\` ${v}`).join(", ")}. Valid states: \`pending\`, \`in-progress\`, \`blocked\`, \`implemented-unverified\`, \`verified\`, \`not-applicable\`.`,
    "",
    "A family is `verified` only when its target components have unit tests, a showcase page, browser tests that ran against the AOT-published showcase in Chromium, Firefox and WebKit, computed-style parity with the Blazor sample, and a pixel comparison against the official Linux goldens. `implemented-unverified` means some of that evidence is still missing; the notes say which. Columns count source facts: *Params* are `[Parameter]` properties across the family's `.razor` files, *Events* the callback parameters, *Slots* the `RenderFragment` parameters, *Tokens* the public `--dnet-<component>-*` tokens its stylesheets read.",
    "",
    ...table,
    "",
    "## Details",
    "",
    ...details,
].join("\n"));

// Library-wide dependency scan (Phase 0, step 3).
const libFiles = walk(libraryRoot).filter((f) => !rel(f).includes("/wwwroot/") && [".razor", ".cs", ".js"].includes(extname(f)));
const libHits = scan(libFiles);
const staticAssets = walk(join(libraryRoot, "wwwroot")).map((f) => `${rel(f)} (${statSync(f).size} B)`);
const jsSources = walk(join(componentsRoot)).filter((f) => f.endsWith(".js")).map((f) => `${rel(f)} (${read(f).split("\n").length} lines)`);
const csproj = read(join(libraryRoot, "Dnet.Blazor.csproj"));
const packages = [...csproj.matchAll(/PackageReference Include="([^"]+)" Version="([^"]+)"/g)].map((m) => `${m[1]} ${m[2]}`);
writeFileSync(join(root, "docs/migration/dependency-scan.md"), [
    "# Dependency scan",
    "",
    `Generated by \`tools/inventory/build-matrix.mjs\` from DnetBlazor \`${commit}\`. Pattern matches in \`src/Dnet.Blazor\` (excluding \`wwwroot\`), one line per file. A match is a place to inspect, not a verdict.`,
    "",
    "## Package references",
    "",
    ...packages.map((p) => `- ${p}`),
    "",
    ...Object.entries(libHits).flatMap(([name, files]) => [`## ${name} (${files.length})`, "", ...(files.length ? files.map((f) => `- ${f}`) : ["- none"]), ""]),
    "## JavaScript sources",
    "",
    ...jsSources.map((f) => `- ${f}`),
    "",
    "## Static web assets (wwwroot)",
    "",
    ...staticAssets.map((f) => `- ${f}`),
    "",
].join("\n"));
console.log(`Wrote component-matrix.md (${rows.length} families) and dependency-scan.md from ${commit}.`);
