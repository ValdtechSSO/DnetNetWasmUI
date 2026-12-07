// Vendors the Dnet.Blazor stylesheets, their token tooling and the control text catalog into this repository, unchanged, and
// records where each file came from in styles.upstream.json.
//
//   node tools/sync-upstream-css.mjs --from ../DnetBlazor     copy from a DnetBlazor checkout
//   node tools/sync-upstream-css.mjs --check                  verify the vendored files against the manifest
//
// The stylesheets do not depend on the Blazor renderer: they style plain classes and attributes, so
// the NetWasm.UI components render the same markup and reuse them as they are (ADR-0002). Only the
// repository paths inside the two token tools are rewritten; the manifest records that rewrite.
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
import { mkdirSync, readdirSync, readFileSync, writeFileSync, existsSync } from "node:fs";
import { dirname, join, relative, resolve, sep } from "node:path";

const root = resolve(import.meta.dirname, "..");
const manifestPath = join(root, "styles.upstream.json");
const args = process.argv.slice(2);
const check = args.includes("--check");
const fromIndex = args.indexOf("--from");

// [upstream directory or file, local directory or file, filter]
const mappings = [
    ["src/Dnet.Blazor/Components", "src/Dnet.NetWasm/Components", (f) => f.endsWith(".css")],
    // Renderer-independent browser code reused as is: custom elements with no Blazor dependency.
    ["src/Dnet.Blazor/Components/Spoiler/dnet-spoiler.js", "src/Dnet.NetWasm/Components/Spoiler/dnet-spoiler.js"],
    ["src/Dnet.Blazor/Components/PillTabs/dnet-pill-tabs.js", "src/Dnet.NetWasm/Components/PillTabs/dnet-pill-tabs.js"],
    ["src/Dnet.Blazor/wwwroot/styles/theme", "src/Dnet.NetWasm.Themes/styles/theme", (f) => f.endsWith(".css")],
    ["docs/styling/tokens.md", "docs/styling/tokens.md"],
    ["tools/css-tokens/baseline.json", "tools/css-tokens/baseline.json"],
    // The control text catalog. Not compiled as resources (NetWasm deploys none): the localization
    // generator turns it into static tables (ADR-0003).
    ["src/Dnet.Blazor/Localization/DnetStrings.resx", "src/Dnet.NetWasm/Localization/Resources/DnetStrings.resx"],
    ["src/Dnet.Blazor/Localization/DnetStrings.en.resx", "src/Dnet.NetWasm/Localization/Resources/DnetStrings.en.resx"],
    // The demo application's copy, so the showcase reads the same texts as the Blazor sample.
    ["samples/Dnet.Shared/Localization/SampleStrings.resx", "samples/Dnet.NetWasm.Showcase/Localization/Resources/SampleStrings.resx"],
    ["samples/Dnet.Shared/Localization/SampleStrings.en.resx", "samples/Dnet.NetWasm.Showcase/Localization/Resources/SampleStrings.en.resx"],
    ["samples/Dnet.Shared/wwwroot/css/site.css", "samples/Dnet.NetWasm.Showcase/wwwroot/css/site.css"],
    // The Blazor sample's page base (Bootstrap 4.3.1, MIT): the demo app's dependency, not the library's.
    ["samples/Dnet.Shared/wwwroot/css/bootstrap/bootstrap.min.css", "samples/Dnet.NetWasm.Showcase/wwwroot/css/bootstrap/bootstrap.min.css"],
];

// Razor-isolated sample stylesheets. Their class names are page-specific, so the showcase links them
// globally; the only rewrite removes the ::deep combinator that Razor CSS isolation needs.
const samplePageStyles = [
    "samples/Dnet.Shared/Shared/Showcase/DemoPage.razor.css",
    "samples/Dnet.Shared/Shared/Showcase/DemoCard.razor.css",
    "samples/Dnet.Shared/Pages/Buttons.razor.css",
    "samples/Dnet.Shared/Pages/Spinner.razor.css",
    "samples/Dnet.Shared/Pages/Chips.razor.css",
    "samples/Dnet.Shared/Pages/Spoiler.razor.css",
    "samples/Dnet.Shared/Pages/Timeline.razor.css",
    "samples/Dnet.Shared/Pages/Expansion.razor.css",
    "samples/Dnet.Shared/Pages/Tabs.razor.css",
    "samples/Dnet.Shared/Pages/PillTabs.razor.css",
    "samples/Dnet.Shared/Pages/CheckBox.razor.css",
    "samples/Dnet.Shared/Pages/RadioButton.razor.css",
    "samples/Dnet.Shared/Pages/Dialog.razor.css",
    "samples/Dnet.Shared/Pages/Toast.razor.css",
    "samples/Dnet.Shared/Pages/Tooltip.razor.css",
    "samples/Dnet.Shared/Pages/ConnectedPanel.razor.css",
    "samples/Dnet.Shared/Pages/FloatingPanel.razor.css",
    "samples/Dnet.Shared/Pages/ShowcaseContent/ProfileEditorContent.razor.css",
    "samples/Dnet.Shared/Pages/ShowcaseContent/ContactFilterContent.razor.css",
    "samples/Dnet.Shared/Pages/TooltipContent/TestTooltipContent.razor.css",
    "samples/Dnet.Shared/Pages/Autocomplete.razor.css",
    "samples/Dnet.Shared/Pages/FormValidation.razor.css",
    "samples/Dnet.Shared/Pages/List.razor.css",
    "samples/Dnet.Shared/Pages/DoubleList.razor.css",
    "samples/Dnet.Shared/Pages/PickList.razor.css",
    "samples/Dnet.Shared/Pages/Stepper.razor.css",
    "samples/Dnet.Shared/Pages/DatePicker.razor.css",
    "samples/Dnet.Shared/Pages/DynamicStepper.razor.css",
    "samples/Dnet.Shared/Pages/Forms.razor.css",
    "samples/Dnet.Shared/Pages/Tree.razor.css",
    "samples/Dnet.Shared/Pages/Theming.razor.css",
];
const stripDeep = (text) => text.replace(/::deep\s*/g, "");

// Pages that keep their styles in an inline <style> block: the block is extracted as is.
// A page that also has a .razor.css gets ".inline.css" so the two files do not collide.
const sampleInlineStyles = [
    "samples/Dnet.Shared/Pages/Badge.razor",
    "samples/Dnet.Shared/Pages/Slider.razor",
    "samples/Dnet.Shared/Pages/FloatingPanel.razor",
];
const extractStyle = (text) => {
    const match = /<style>([\s\S]*?)<\/style>/.exec(text);
    if (!match) throw new Error("No <style> block found.");
    return match[1].replace(/^\n/, "");
};

// Path rewrites for the tooling only. Stylesheets are copied byte for byte.
const toolRewrites = [
    ["src/Dnet.Blazor/wwwroot/styles/theme", "src/Dnet.NetWasm.Themes/styles/theme"],
    ['join("wwwroot", "styles", "theme")', 'join("Dnet.NetWasm.Themes", "styles", "theme")'],
    ["src/Dnet.Blazor/", "src/Dnet.NetWasm/"],
];
const tools = [
    ["tools/css-tokens/audit.mjs", "tools/css-tokens/audit.mjs"],
    ["tools/css-tokens/contrast.mjs", "tools/css-tokens/contrast.mjs"],
];

const sha256 = (buffer) => createHash("sha256").update(buffer).digest("hex");
const posix = (path) => path.split(sep).join("/");

function walk(directory) {
    return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
        const path = join(directory, entry.name);
        return entry.isDirectory() ? walk(path) : [path];
    });
}

function rewrite(text) {
    return toolRewrites.reduce((current, [from, to]) => current.split(from).join(to), text);
}

if (check) {
    const manifest = JSON.parse(readFileSync(manifestPath, "utf8"));
    const failures = [];
    for (const file of manifest.files) {
        const path = join(root, file.local);
        if (!existsSync(path)) {
            failures.push(`missing ${file.local}`);
            continue;
        }
        const actual = sha256(readFileSync(path));
        if (actual !== file.localSha256) {
            failures.push(`changed ${file.local}`);
        }
    }
    if (failures.length) {
        console.error(`Vendored Dnet styles differ from styles.upstream.json (${manifest.source.commit}):`);
        for (const failure of failures) console.error(`  ${failure}`);
        console.error("Edit the stylesheet in DnetBlazor and re-run the sync, or record the divergence in an ADR.");
        process.exit(1);
    }
    console.log(`Vendored Dnet styles match ${manifest.source.commit} (${manifest.files.length} files).`);
    process.exit(0);
}

if (fromIndex < 0 || !args[fromIndex + 1]) {
    console.error("Usage: node tools/sync-upstream-css.mjs --from <DnetBlazor checkout> | --check");
    process.exit(2);
}

const upstream = resolve(args[fromIndex + 1]);
const commit = execFileSync("git", ["-C", upstream, "rev-parse", "HEAD"], { encoding: "utf8" }).trim();
const dirty = execFileSync("git", ["-C", upstream, "status", "--porcelain", "--", "src", "docs/styling", "tools/css-tokens"], { encoding: "utf8" }).trim();
if (dirty) {
    console.error("The DnetBlazor checkout has uncommitted style changes; sync only from a commit.");
    process.exit(1);
}

const files = [];
function copy(upstreamRelative, localRelative, transform) {
    const source = readFileSync(join(upstream, upstreamRelative));
    const output = transform ? Buffer.from(transform(source.toString("utf8")), "utf8") : source;
    const target = join(root, localRelative);
    mkdirSync(dirname(target), { recursive: true });
    writeFileSync(target, output);
    files.push({
        upstream: posix(upstreamRelative),
        local: posix(localRelative),
        upstreamSha256: sha256(source),
        localSha256: sha256(output),
        ...(transform ? { rewritten: true } : {}),
    });
}

for (const [from, to, filter] of mappings) {
    const absolute = join(upstream, from);
    if (!filter) {
        copy(from, to);
        continue;
    }
    for (const path of walk(absolute).filter(filter).sort()) {
        const rel = relative(absolute, path);
        copy(join(from, rel), join(to, rel));
    }
}
for (const [from, to] of tools) {
    copy(from, to, rewrite);
}
for (const from of sampleInlineStyles) {
    const hasPageStyles = samplePageStyles.includes(`${from}.css`);
    const name = from.split("/").pop().replace(".razor", hasPageStyles ? ".inline.css" : ".css");
    copy(from, join("samples/Dnet.NetWasm.Showcase/wwwroot/css/samples", name), extractStyle);
}
for (const from of samplePageStyles) {
    const name = from.split("/").pop().replace(".razor.css", ".css");
    copy(from, join("samples/Dnet.NetWasm.Showcase/wwwroot/css/samples", name), stripDeep);
}

// Sample data the demos load at run time, copied unchanged.
const sampleData = [
    ["samples/Dnet.ClientSide/wwwroot/sample-data/person_500.json", "samples/Dnet.NetWasm.Showcase/wwwroot/sample-data/person_500.json"],
];
for (const [from, to] of sampleData) {
    copy(from, to);
}

const manifest = {
    source: { repository: "https://github.com/ValdtechSSO/DnetBlazor", commit },
    note: "Generated by tools/sync-upstream-css.mjs. Stylesheets are byte-identical to the source commit; tools are path-rewritten.",
    files,
};
writeFileSync(manifestPath, JSON.stringify(manifest, null, 2) + "\n");
console.log(`Vendored ${files.length} files from ${commit}.`);
