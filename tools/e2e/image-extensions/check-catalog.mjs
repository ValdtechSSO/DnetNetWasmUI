// Check public entry-point coverage independently of the numerical tests.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { operations, browserOps } from "../../../samples/DnetImageLab/wwwroot/operations.mjs";

function members(project, type) {
    const file = new URL(`../../../docs/api/${project}/${project}.md`, import.meta.url);
    const section = readFileSync(file, "utf8").split(/^## /m).find(s => s.split(/[<\n]/)[0] === type);
    assert.ok(section, `Missing API section for ${type}`);
    return new Set([...section.matchAll(/^- `public (?:static )?[^\n`(]+? (\w+)\(/gm)]
        .map(m => m[1].toLowerCase()));
}

const core = "Dnet.Image";
const modern = "Dnet.Image.ModernFormats";
const image = members(modern, "ImageDocument16");
const surface = members(modern, "ImageBrowser16");
const helpers = new Map([
    ["run", members(core, "ImageBrowser")],
    ["base64_to_vec", members(core, "ImageBase64")],
    ["base64_to_image", members(modern, "ModernImage")]
]);
const aliases = new Map([
    ["crop_img_browser", "cropimagebrowser"],
    ["resize_img_browser", "resizeimagebrowser"],
    ["base64_to_image", "base64toimage16"]
]);
assert.equal(new Set(operations.map(op => op.id)).size, 148);
let pixels = 0, surfaces = 0;
for (const { id } of operations) {
    const methods = helpers.get(id) ?? (browserOps.has(id) ? surface : image);
    const method = aliases.get(id) ?? id.replaceAll("_", "").toLowerCase();
    assert.ok(methods.has(method), `Missing public method for ${id}`);
    if (methods === image) pixels++;
    if (methods === surface) surfaces++;
}
assert.deepEqual([pixels, surfaces, helpers.size], [138, 7, 3]);
console.log("148 public entries found (138 image operations, 7 surface operations and 3 data or DOM helpers).");
