import test from "node:test";
import assert from "node:assert/strict";
import { callsFor, verdict, aggregate } from "../../../../samples/Dnet.NetWasm.PhotonLab/wwwroot/benchmark.mjs";

function record(rust, net, calls = 1, id = "invert", status = "exact") {
    const samples = [rust, net].map(values => values.map(ms => ({
        total: ms === null ? null : ms * 1e6,
        kernel: ms === null ? null : ms * 1e5
    })));
    return { id, status, samples, calls, runs: rust.length };
}

test("calibration is symmetric, memory bounded and limited by the slower engine", () => {
    const blocks = times => times.map(ms => ({ total: ms * 1e6, outputs: [{ pixels: new Uint8Array(4) }] }));
    assert.equal(callsFor("invert", blocks([1, 5]), 4), 10);
    assert.equal(callsFor("invert", blocks([5, 1]), 4), 10);
    assert.equal(callsFor("invert", blocks([0, 0]), 4), 64);
    assert.equal(callsFor("invert", blocks([0, 0]), 16 * 1024 ** 2), 2);
    assert.equal(callsFor("resample", blocks([0.3, 900]), 4), 1);
    assert.equal(callsFor("to_image_data", blocks([0, 0]), 4), 1);
    assert.equal(callsFor("pink_noise", [], 4), 1);
});

test("use both middle values, normalize by calls, and resolve each metric separately", () => {
    const row = record([6, 12, 4, 10], [4, 5, 5, 9], 10);
    const total = verdict(row, "total");
    assert.equal(total.outcome, "net");
    assert.equal(total.times[0].median, 0.8);
    assert.equal(total.ratio, 1.6);
    assert.equal(verdict(row, "kernel").outcome, "resolution");
    assert.equal(verdict(record([8], [0]), "total").outcome, "resolution");
    assert.equal(verdict(record([8], [null]), "total").outcome, "missing");
});

test("the absolute and relative ties include the boundary", () => {
    assert.equal(verdict(record([6], [7], 10), "total").outcome, "close");
    assert.equal(verdict(record([6], [7.1], 10), "total").outcome, "rust");
    assert.equal(verdict(record([105], [100]), "total").outcome, "close");
    assert.equal(verdict(record([105.1], [100]), "total").outcome, "net");
});

test("excluded times remain available, but cannot influence counts or ratios", () => {
    const excluded = ["ties", "trap", "reference", "random", "error", "mismatch"]
        .map(status => record([20], [5], 1, "op", status));
    excluded.push(record([20], [5], 1, "run"), record([20], [5], 1, "to_image_data"));
    for (const row of excluded) {
        const score = verdict(row, "total");
        assert.ok(score.times[0]);
        assert.equal(score.ratio, undefined);
    }
    assert.equal(aggregate(excluded, "total").ratio, null);
    const result = aggregate([...excluded, record([6], [12]), record([8], [8]), record([50], [10])], "total");
    assert.deepEqual(result, { net: 1, rust: 1, close: 1, scope: 2, resolution: 0, missing: 0, parity: 6, n: 3, ratio: 1 });
});

test("oil validates both winners, clears previous bins and rejects an invalid pixel", async () => {
    const { checkOil } = await import("../shared/verification.mjs");
    const width = 3, height = 2;
    const image = values => ({ width, height, pixels: Uint8Array.from(values.flatMap(v => [v, v, v, 255])) });
    const input = image([0, 0, 0, 0, 10, 250]);
    const managed = image([10, 10, 10, 10, 10, 10]);
    const rust = image([10, 250, 10, 10, 10, 250]);
    const check = () => checkOil(managed, rust, input.pixels, width, height, [1, 55]);
    assert.deepEqual(check(), { unique: 2, tied: 4, different: 2 });
    rust.pixels[4] = 249;
    assert.throws(check, /invalid winner/);
    rust.pixels[4] = 250;
    managed.pixels[3] = 0;
    assert.throws(check, /invalid winner/);
});
