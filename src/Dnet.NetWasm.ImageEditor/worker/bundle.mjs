// Bundle the SDK's generated module graph with the SDK's own Node and
// bundler. Keep the WASM, adapter and deployment integrity checks intact.
import { execFileSync } from "node:child_process";
import { copyFile, mkdir, readFile, readdir, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";

const [bundler, directory] = process.argv.slice(2);
const source = resolve(directory, "browser");
const work = resolve(directory, "bundle");
await mkdir(work, { recursive: true });
for (const name of await readdir(source)) {
    if (name.endsWith(".mjs")) await copyFile(join(source, name), join(work, name));
}
const entry = join(work, "Dnet.Image.Worker.mjs");
// The generated launcher otherwise adds modulepreload links on the page
// fallback for chunks already inside this bundle. Scope this binding to the
// launcher alone. dispatch.mjs still needs to detect the actual environment.
const launcher = await readFile(entry, "utf8");
await writeFile(entry, "const document = undefined;\n" + launcher);
const input = join(work, "dispatch.mjs");
await copyFile(new URL("dispatch.mjs", import.meta.url), input);
execFileSync(process.execPath, [bundler, "bundle", input, "--output", resolve(directory, "dispatch.mjs"),
    "--platform", "browser", "--minify", "true"], { stdio: "inherit" });
