// Fails when the libraries use what the port forbids (plan §3, AGENTS.md): Blazor types, reflection, Reflection.Emit, dynamic
// code, the DLR, or a Microsoft.AspNetCore package. Comments and string literals are ignored: the XML docs name Dnet.Blazor's
// types on purpose.
//   node tools/check-forbidden-apis.mjs
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const sources = ["src"];
const rules = [
    [/\bMicrosoft\.AspNetCore\b/, "Microsoft.AspNetCore"],
    [/\b(ComponentBase|RenderFragment|RenderTreeBuilder|EventCallback|IJSRuntime|IJSObjectReference|JSInvokable|DotNetObjectReference|ElementReference|StateHasChanged|EditContext)\b/, "Blazor API"],
    [/\bSystem\.Reflection\b(?!\.Metadata)/, "System.Reflection"],
    [/\bReflection\.Emit\b|\bILGenerator\b|\bDynamicMethod\b/, "Reflection.Emit"],
    [/\bActivator\.CreateInstance\b|\bType\.GetType\s*\(|\.(GetProperties|GetProperty|GetMethods|GetMethod|GetFields|GetField|GetMembers|GetMember|GetConstructors|GetConstructor|InvokeMember)\s*\(|\bMakeGenericType\s*\(|\bMakeGenericMethod\s*\(/, "reflection"],
    [/\bdynamic\b/, "dynamic"],
    [/\bExpression\s*<\s*Func\b|\.Compile\s*\(\s*\)/, "expression compilation"],
];

const walk = (d) => readdirSync(d, { withFileTypes: true }).flatMap((e) =>
    e.isDirectory() ? (e.name === "bin" || e.name === "obj" ? [] : walk(join(d, e.name))) : [join(d, e.name)]);

// Blanks comments and string/char literals, keeping line numbers.
function strip(text, nwui) {
    let out = "";
    for (let i = 0; i < text.length;) {
        const two = text.slice(i, i + 2);
        if (nwui && two === "@*") { const end = text.indexOf("*@", i + 2); const stop = end < 0 ? text.length : end + 2; out += text.slice(i, stop).replace(/[^\n]/g, " "); i = stop; continue; }
        if (two === "//") { const end = text.indexOf("\n", i); const stop = end < 0 ? text.length : end; out += " ".repeat(stop - i); i = stop; continue; }
        if (two === "/*") { const end = text.indexOf("*/", i + 2); const stop = end < 0 ? text.length : end + 2; out += text.slice(i, stop).replace(/[^\n]/g, " "); i = stop; continue; }
        const c = text[i];
        if (c === '"' || c === "'") {
            const verbatim = text[i - 1] === "@";
            let j = i + 1;
            while (j < text.length && text[j] !== c && !(text[j] === "\n" && !verbatim)) { if (text[j] === "\\" && !verbatim) j++; j++; }
            out += c + text.slice(i + 1, j).replace(/[^\n]/g, " ") + (j < text.length ? text[j] : "");
            i = j + 1;
            continue;
        }
        out += c;
        i++;
    }
    return out;
}

const findings = [];
for (const dir of sources) {
    for (const file of walk(join(root, dir))) {
        const csproj = file.endsWith(".csproj");
        if (!file.endsWith(".cs") && !file.endsWith(".nwui") && !csproj) continue;
        const raw = readFileSync(file, "utf8");
        const text = csproj ? raw.replace(/<!--[\s\S]*?-->/g, (m) => m.replace(/[^\n]/g, " ")) : strip(raw, file.endsWith(".nwui"));
        text.split("\n").forEach((line, index) => {
            for (const [pattern, name] of rules) {
                if (pattern.test(line)) findings.push(`${relative(root, file)}:${index + 1}: ${name}: ${raw.split("\n")[index].trim()}`);
            }
        });
    }
}
if (findings.length) {
    console.error(findings.join("\n"));
    process.exit(1);
}
console.log("No forbidden API in src (Blazor types, reflection, Reflection.Emit, dynamic, expression compilation, ASP.NET Core packages).");
