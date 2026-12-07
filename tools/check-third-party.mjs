// Verifies that the third-party files listed in third-party.json are present and unchanged (SHA-256).
//   node tools/check-third-party.mjs
import { createHash } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const manifest = JSON.parse(readFileSync(join(root, "third-party.json"), "utf8"));
const failures = [];
let count = 0;
for (const component of manifest.components) {
    for (const file of component.files) {
        const path = join(root, file.path);
        count++;
        if (!existsSync(path)) { failures.push(`${file.path}: missing`); continue; }
        const actual = createHash("sha256").update(readFileSync(path)).digest("hex");
        if (actual !== file.sha256) failures.push(`${file.path}: SHA-256 ${actual}, expected ${file.sha256} (${component.name} ${component.version})`);
    }
}
if (failures.length) {
    console.error(failures.join("\n"));
    process.exit(1);
}
console.log(`Third-party files unchanged: ${count} files of ${manifest.components.map((c) => `${c.name} ${c.version}`).join(", ")}.`);
