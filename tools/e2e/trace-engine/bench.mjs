// The trace engine benchmark: the same C# (samples/TraceViewer.Engine) on NetWasm and on Blazor WebAssembly, in one browser.
//   node tools/e2e/trace-engine/bench.mjs --build <name>=<kind>:<publish dir> ... --trace <file.nettrace[.gz]> ... [--runs 20]
//        [--steady 20] [--range 15000] [--timeout 900] [--out artifacts/trace-engine] [--chromium <path>]
// <kind> is "netwasm" (the engine's own publish: page/netwasm.html is served at its root) or "blazor" (a Blazor publish's
// wwwroot). tools/e2e/trace-engine/run.sh publishes the three builds and calls this; README.md explains what is measured.
//
// Every run is a new browser process with an empty profile, so nothing is cached: the page downloads the runtime from this
// machine, starts it, reads the trace and answers the queries (page/bench-page.mjs, the same file for every build). Builds take
// turns, run by run. No dependencies: the browser is driven over the DevTools protocol with Node's own WebSocket.
import { spawn } from "node:child_process";
import { createReadStream, createWriteStream, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { cpus, homedir, release, tmpdir, totalmem } from "node:os";
import { basename, dirname, extname, join, normalize, resolve, sep } from "node:path";
import { pipeline } from "node:stream/promises";
import { fileURLToPath } from "node:url";
import { brotliCompressSync, constants, createGunzip } from "node:zlib";

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, "../../..");

// ------------------------------------------------------------------ arguments

const args = process.argv.slice(2);
const options = { builds: [], traces: [], runs: 20, steady: 20, range: 15000, timeout: 900, out: join(root, "artifacts/trace-engine"), chromium: process.env.BENCH_CHROMIUM ?? "" };
for (let i = 0; i < args.length; i++) {
    const value = () => args[++i] ?? fail(`${args[i - 1]} needs a value`);
    switch (args[i]) {
        case "--build": {
            const match = /^(.+?)=(netwasm|blazor):(.+)$/.exec(value()) ?? fail("--build takes <name>=<netwasm|blazor>:<publish dir>");
            options.builds.push({ name: match[1], kind: match[2], dir: resolve(match[3]) });
            break;
        }
        case "--trace": options.traces.push(resolve(value())); break;
        case "--runs": options.runs = Number(value()); break;
        case "--steady": options.steady = Number(value()); break;
        case "--range": options.range = Number(value()); break;
        case "--timeout": options.timeout = Number(value()); break;
        case "--out": options.out = resolve(value()); break;
        case "--chromium": options.chromium = value(); break;
        default: fail(`unknown argument ${args[i]}`);
    }
}
if (options.builds.length === 0 || options.traces.length === 0) fail("give at least one --build and one --trace");
if (!(options.runs >= 1)) fail("--runs must be at least 1");

function fail(message) {
    console.error(`bench.mjs: ${message}`);
    process.exit(2);
}

// ------------------------------------------------------------------ the browser

// The headless Chromium the browser tests use: Microsoft.Playwright 1.61.0 (Directory.Packages.props) installs revision 1228,
// Chromium 149.0.7827.55, the browser of every other measurement in docs/migration/performance.md. Without that revision, the
// newest one installed; --chromium (or BENCH_CHROMIUM) names any other binary. The report says which version ran.
const PLAYWRIGHT_REVISION = 1228;

function findChromium() {
    if (options.chromium) return options.chromium;
    const cache = process.env.PLAYWRIGHT_BROWSERS_PATH ?? (process.platform === "darwin" ? join(homedir(), "Library/Caches/ms-playwright")
        : process.platform === "win32" ? join(process.env.LOCALAPPDATA ?? "", "ms-playwright") : join(homedir(), ".cache/ms-playwright"));
    const revision = name => Number(name.split("-")[1]);
    const revisions = existsSync(cache) ? readdirSync(cache).filter(name => /^chromium_headless_shell-\d+$/.test(name))
        .sort((a, b) => (revision(b) === PLAYWRIGHT_REVISION) - (revision(a) === PLAYWRIGHT_REVISION) || revision(b) - revision(a)) : [];
    for (const revision of revisions) {
        for (const folder of readdirSync(join(cache, revision))) {
            const binary = join(cache, revision, folder, process.platform === "win32" ? "chrome-headless-shell.exe" : "chrome-headless-shell");
            if (existsSync(binary)) return binary;
        }
    }
    fail(`no Playwright Chromium in ${cache}: install it (the browser tests' run.sh does) or pass --chromium <path>`);
}

class Browser {
    static async launch(binary) {
        const browser = new Browser();
        browser.profile = mkdtempSync(join(tmpdir(), "trace-engine-bench-"));
        browser.process = spawn(binary, ["--headless", "--remote-debugging-port=0", `--user-data-dir=${browser.profile}`, "--no-first-run",
            "--no-default-browser-check", "--disable-background-networking", "--disable-extensions", "about:blank"], { stdio: ["ignore", "ignore", "pipe"] });
        const endpoint = await new Promise((done, failed) => {
            let text = "";
            browser.process.stderr.on("data", chunk => {
                text += chunk;
                const match = /DevTools listening on (ws:\/\/\S+)/.exec(text);
                if (match) done(match[1]);
            });
            browser.process.once("exit", code => failed(new Error(`Chromium exited (${code}) before it was ready:\n${text}`)));
        });
        browser.socket = new WebSocket(endpoint);
        await new Promise((done, failed) => { browser.socket.onopen = done; browser.socket.onerror = () => failed(new Error("no connection to Chromium")); });
        browser.socket.onmessage = event => browser.receive(JSON.parse(event.data));
        return browser;
    }

    pending = new Map();
    listeners = new Map();
    sequence = 0;
    problems = [];

    receive(message) {
        if (message.id !== undefined) {
            const waiting = this.pending.get(message.id);
            this.pending.delete(message.id);
            if (message.error) waiting?.failed(new Error(`${waiting.method}: ${message.error.message}`));
            else waiting?.done(message.result);
            return;
        }
        if (message.method === "Runtime.exceptionThrown") {
            const details = message.params.exceptionDetails;
            this.problems.push(details.exception?.description ?? details.text);
        }
        if (message.method === "Runtime.consoleAPICalled" && message.params.type === "error") {
            this.problems.push(message.params.args.map(arg => arg.value ?? arg.description ?? "").join(" "));
        }
        this.listeners.get(message.method)?.(message.params);
    }

    send(method, params = {}, sessionId) {
        const id = ++this.sequence;
        return new Promise((done, failed) => {
            this.pending.set(id, { done, failed, method });
            this.socket.send(JSON.stringify({ id, method, params, sessionId }));
        });
    }

    once(method) {
        return new Promise(done => this.listeners.set(method, params => { this.listeners.delete(method); done(params); }));
    }

    async close() {
        try { this.socket.close(); } catch { }
        const exited = new Promise(done => this.process.once("exit", done));
        this.process.kill("SIGKILL");
        await exited;
        rmSync(this.profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
    }
}

let chromiumVersion = "";

// One run: a new browser, the page, its result.
async function measure(binary, url) {
    const browser = await Browser.launch(binary);
    try {
        chromiumVersion ||= (await browser.send("Browser.getVersion")).product;
        const { targetId } = await browser.send("Target.createTarget", { url: "about:blank" });
        const { sessionId } = await browser.send("Target.attachToTarget", { targetId, flatten: true });
        await browser.send("Runtime.enable", {}, sessionId);
        await browser.send("Page.enable", {}, sessionId);
        const loaded = browser.once("Page.loadEventFired");
        await browser.send("Page.navigate", { url }, sessionId);
        await loaded;
        let timer;
        const evaluated = await Promise.race([
            browser.send("Runtime.evaluate", {
                expression: "Promise.resolve(window.benchResult ?? { ok: false, error: 'the page did not start the benchmark' }).then(JSON.stringify)",
                awaitPromise: true, returnByValue: true,
            }, sessionId),
            new Promise((_, failed) => { timer = setTimeout(() => failed(new Error(`no result after ${options.timeout} s\n${browser.problems.join("\n")}`)), options.timeout * 1000); }),
        ]).finally(() => clearTimeout(timer));
        if (evaluated.exceptionDetails) throw new Error(evaluated.exceptionDetails.exception?.description ?? evaluated.exceptionDetails.text);
        const result = JSON.parse(evaluated.result.value);
        if (!result.ok) throw new Error(`${result.error}\n${browser.problems.join("\n")}`);
        return result;
    } finally {
        await browser.close();
    }
}

// ------------------------------------------------------------------ the server

const types = {
    ".html": "text/html; charset=utf-8", ".mjs": "text/javascript", ".js": "text/javascript", ".wasm": "application/wasm",
    ".json": "application/json", ".css": "text/css", ".map": "application/json",
};

// Serves one build at its own origin and notes what the page asks for. Nothing is compressed and nothing is cached: download time
// over the loopback is the same few milliseconds for every build, and sizes are reported apart.
function serve(build, traceFile) {
    const base = build.kind === "blazor" ? join(build.dir, "wwwroot") : build.dir;
    if (!existsSync(base)) fail(`${build.name}: ${base} does not exist (publish the build first)`);
    build.requested = new Set();
    const server = createServer((request, response) => {
        const path = decodeURIComponent(new URL(request.url, "http://localhost").pathname);
        let file;
        if (path === "/__bench/trace") file = traceFile.path;
        else if (path === "/__bench/bench-page.mjs") file = join(here, "page/bench-page.mjs");
        else if (path === "/" && build.kind === "netwasm") file = join(here, "page/netwasm.html");
        else {
            file = normalize(join(base, path === "/" ? "index.html" : path));
            if (!file.startsWith(base + sep)) file = "";
        }
        if (!file || !existsSync(file) || !statSync(file).isFile()) {
            response.writeHead(404).end();
            return;
        }
        if (!path.startsWith("/__bench/")) build.requested.add(file);
        response.writeHead(200, {
            "Content-Type": types[extname(file)] ?? "application/octet-stream",
            "Content-Length": statSync(file).size,
            "Cache-Control": "no-store",
            // Cross-origin isolation: performance.now() then resolves 5 µs instead of 100 µs. Neither runtime uses threads.
            "Cross-Origin-Opener-Policy": "same-origin",
            "Cross-Origin-Embedder-Policy": "require-corp",
        });
        createReadStream(file).pipe(response);
    });
    return new Promise(done => server.listen(0, "127.0.0.1", () => {
        build.server = server;
        build.origin = `http://127.0.0.1:${server.address().port}`;
        done();
    }));
}

// ------------------------------------------------------------------ numbers

// As GridPerformanceTests: the median averages the two middle values, p95 is the nearest rank.
function summarize(values) {
    const sorted = [...values].sort((a, b) => a - b);
    return {
        median: (sorted[(sorted.length - 1) >> 1] + sorted[sorted.length >> 1]) / 2,
        p95: sorted[Math.ceil(sorted.length * 0.95) - 1],
        min: sorted[0], max: sorted[sorted.length - 1],
    };
}

const middle = values => summarize(values).median;
const ms = value => value >= 100 ? value.toFixed(0) : value >= 10 ? value.toFixed(1) : value.toFixed(2);
const cell = stats => `${ms(stats.median)} / ${ms(stats.p95)}`;
const kib = bytes => (bytes / 1024).toFixed(1);
const times = value => value >= 10 ? `${value.toFixed(0)}×` : `${value.toFixed(1)}×`;

const metrics = [
    ["ready", "Runtime ready", run => run.times.readyMs],
    ["read", "Read", run => run.times.readMs],
    ["build", "Build profile", run => run.times.buildMs],
    ["wholeFirst", "Whole trace, first", run => run.times.wholeFirstMs],
    ["rangeFirst", "Range, first", run => run.times.rangeFirstMs],
    ["transfer", "Chunks handed over, not read", run => run.times.transferMs],
    ["secondRead", "Read, 2nd load", run => run.times.secondReadMs],
    ["secondBuild", "Build, 2nd load", run => run.times.secondBuildMs],
    ["wholeSteady", "Whole trace, warm", run => middle(run.times.wholeSteady)],
    ["rangeSteady", "Range, warm", run => middle(run.times.rangeSteady)],
    ["timelineSteady", "Timeline, warm", run => middle(run.times.timelineSteady)],
];

function sizes(build) {
    const rows = [...build.requested].map(file => {
        const data = readFileSync(file);
        return {
            file: file.startsWith(build.dir + sep) ? file.slice(build.dir.length + 1) : `(harness) ${basename(file)}`,
            raw: data.length,
            brotli: brotliCompressSync(data, { params: { [constants.BROTLI_PARAM_QUALITY]: 11 } }).length,
        };
    }).sort((a, b) => b.brotli - a.brotli);
    return { files: rows.length, raw: rows.reduce((sum, row) => sum + row.raw, 0), brotli: rows.reduce((sum, row) => sum + row.brotli, 0), rows };
}

// ------------------------------------------------------------------ one trace

async function prepare(trace) {
    const head = readFileSync(trace).subarray(0, 2);
    if (!(head[0] === 0x1f && head[1] === 0x8b)) return { path: trace, name: basename(trace), temporary: false };
    // The bundled sample is gzipped; the engine reads the trace itself.
    const path = join(mkdtempSync(join(tmpdir(), "trace-engine-trace-")), basename(trace).replace(/\.gz$/, ""));
    await pipeline(createReadStream(trace), createGunzip(), createWriteStream(path));
    return { path, name: basename(path), temporary: true };
}

async function benchmark(binary, trace) {
    const file = await prepare(trace);
    const builds = options.builds.map(build => ({ ...build, runs: [] }));
    try {
        for (const build of builds) await serve(build, file);
        const query = `?steady=${options.steady}&range=${options.range}`;
        // Run 0 is a warm-up of the machine (file cache, the browser's first start) and is not counted.
        for (let run = 0; run <= options.runs; run++) {
            for (const build of builds) {
                if (run === 1) build.downloaded = sizes(build);   // what one cold page load asked for
                const result = await measure(binary, `${build.origin}/${query}`);
                process.stderr.write(`${file.name} ${build.name} ${run === 0 ? "warm-up" : `run ${run}/${options.runs}`}: ready ${ms(result.times.readyMs)} ms, ` +
                    `read ${ms(result.times.readMs)} ms, build ${ms(result.times.buildMs)} ms, whole ${ms(result.times.wholeFirstMs)} ms\n`);
                if (run > 0) build.runs.push(result);
            }
        }
    } finally {
        for (const build of builds) build.server?.close();
        if (file.temporary) rmSync(dirname(file.path), { recursive: true, force: true });
    }

    // Every build must have read the same trace and answered the same.
    const expected = JSON.stringify(builds[0].runs[0].answers);
    const disagreements = [];
    for (const build of builds) {
        for (const [index, run] of build.runs.entries()) {
            if (JSON.stringify(run.answers) !== expected) disagreements.push(`${build.name} run ${index + 1}: ${JSON.stringify(run.answers)}`);
            if (!run.answers.secondLoad) disagreements.push(`${build.name} run ${index + 1}: the second load answered differently`);
        }
    }

    const first = builds[0].runs[0];
    const report = {
        trace: file.name, bytes: first.bytes, chunks: first.chunks, answers: first.answers,
        rangeMs: [first.rangeFromMs, first.rangeToMs], runs: options.runs, steady: options.steady,
        crossOriginIsolated: builds.every(build => build.runs.every(run => run.isolated)),
        identicalAnswers: disagreements.length === 0, disagreements,
        builds: builds.map(build => ({
            name: build.name, kind: build.kind, downloaded: build.downloaded,
            stats: Object.fromEntries(metrics.map(([key, , pick]) => [key, summarize(build.runs.map(pick))])),
            samples: build.runs.map(run => run.times),
        })),
    };
    return report;
}

// ------------------------------------------------------------------ the report

function markdown(reports, environment) {
    const lines = [];
    lines.push(`Chromium ${environment.chromium}, ${environment.cpu}, ${environment.os}. ${options.runs} measured runs per build and trace after one ` +
        `discarded warm-up, each in a new browser process with an empty profile; builds take turns. Times are median / p95 in milliseconds.`, "");

    lines.push(`| Download until the engine answers | Files | Raw | Brotli q11 | Brotli ÷ ${reports[0].builds[0].name} | Largest files (Brotli KiB) |`, "|---|---:|---:|---:|---:|---|");
    for (const build of reports[0].builds) {
        // Blazor's file names carry a ten-character fingerprint before the extension.
        const plain = file => build.kind === "blazor" ? basename(file).replace(/\.[a-z0-9]{10}(?=\.[a-z]+$)/, "") : basename(file);
        const largest = build.downloaded.rows.slice(0, 3).map(row => `\`${plain(row.file)}\` ${kib(row.brotli)}`).join(", ");
        lines.push(`| ${build.name} | ${build.downloaded.files} | ${kib(build.downloaded.raw)} KiB | ${kib(build.downloaded.brotli)} KiB | ` +
            `${times(build.downloaded.brotli / reports[0].builds[0].downloaded.brotli)} | ${largest} |`);
    }
    lines.push("");

    for (const report of reports) {
        const a = report.answers;
        lines.push(`**${report.trace}**: ${(report.bytes / (1 << 20)).toFixed(1)} MiB in ${report.chunks} chunks, ${a.events.toLocaleString("en-US")} events, ` +
            `${a.samples.toLocaleString("en-US")} samples, ${a.threads} threads, ${(a.durationMs / 1000).toFixed(1)} s. ` +
            `The range is ${(report.rangeMs[0] / 1000).toFixed(2)}–${(report.rangeMs[1] / 1000).toFixed(2)} s (${a.range.samples.toLocaleString("en-US")} samples). ` +
            (report.identicalAnswers ? "Every build gave the same answers in every run." : `THE BUILDS DISAGREE:\n${report.disagreements.join("\n")}`), "");
        const table = (title, keys) => {
            const chosen = metrics.filter(([key]) => keys.includes(key));
            lines.push(`| ${title} | ${chosen.map(([, label]) => label).join(" | ")} |`, `|---|${chosen.map(() => "---:").join("|")}|`);
            for (const build of report.builds) lines.push(`| ${build.name} | ${chosen.map(([key]) => cell(build.stats[key])).join(" | ")} |`);
            const reference = report.builds[0];
            for (const build of report.builds.slice(1)) {
                lines.push(`| ${build.name} ÷ ${reference.name} (medians) | ${chosen.map(([key]) => times(build.stats[key].median / reference.stats[key].median)).join(" | ")} |`);
            }
            lines.push("");
        };
        table("First load in a new browser", ["ready", "read", "build", "wholeFirst", "rangeFirst"]);
        table("Warmed up, same page", ["transfer", "secondRead", "secondBuild", "wholeSteady", "rangeSteady", "timelineSteady"]);
    }
    return lines.join("\n");
}

const binary = findChromium();
const reports = [];
for (const trace of options.traces) reports.push(await benchmark(binary, trace));
const environment = {
    chromium: chromiumVersion.replace(/^.*\//, ""), cpu: `${cpus()[0].model} (${cpus().length} cores, ${Math.round(totalmem() / 2 ** 30)} GiB)`,
    os: `${process.platform} ${release()} ${process.arch}`, node: process.version, date: new Date().toISOString(),
};
const text = markdown(reports, environment);
mkdirSync(options.out, { recursive: true });
writeFileSync(join(options.out, "results.json"), JSON.stringify({ environment, options: { runs: options.runs, steady: options.steady, range: options.range }, reports }, null, 2));
writeFileSync(join(options.out, "report.md"), text + "\n");
console.log(text);
if (reports.some(report => !report.identicalAnswers)) process.exit(1);
