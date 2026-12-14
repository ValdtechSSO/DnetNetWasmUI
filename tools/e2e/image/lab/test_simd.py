"""Unit checks for the matched Photon SIMD cohorts."""
import unittest

from compare_simd import NET, RUST, compare, summarize, direct_summary


def samples(name, times, eligible=(True, True, True)):
    return [{"Function": name, RUST: str(t), NET: "2", "Parity": "exact",
             "Eligible Rust/C#": str(t / 2) if ok else ""}
            for t, ok in zip(times, eligible, strict=True)]


class SimdTests(unittest.TestCase):
    def test_change_is_relative_to_recompiled_control_and_weights_functions_equally(self):
        a = samples("a", (100, 8, 6))
        b = samples("b", (10, 5, 6))
        c = samples("c", (20, 2, 1))
        report = summarize([(r, compare(r)) for r in (a, b, c)])
        self.assertEqual(report["common"]["rust_time_change_pct"], -25)
        self.assertEqual(report["common"]["csharp_time_change_pct"], 0)
        self.assertEqual(report["common"]["rust_over_csharp"], {"npm": 10, "control": 2.5, "simd": 3})
        self.assertEqual(report["rust_5ms_per_call"]["n"], 2)
        self.assertAlmostEqual(report["rust_5ms_per_call"]["rust_time_change_pct"], -2.5)

    def test_short_csharp_cannot_remove_a_slow_rust_function_from_the_rust_only_check(self):
        self.assertEqual(compare(samples("invert", (10, 10, 5), (True, False, True))),
                         (False, True, -50, 0))

    def test_direct_summary_keeps_close_and_filters_short_calls(self):
        rows = [[1, 10, 5, "simd", -50], [2, 4, 4, "close", 0], [1, 4, 1, "resolution", None]]
        summary = direct_summary(rows)
        self.assertEqual(summary, {"n": 2, "control": 0, "simd": 1, "close": 1,
                                   "rust_time_change_pct": -25, "long_n": 1, "long_change_pct": -50})

    def test_skip_special_checks_ownership_and_mismatches(self):
        for name, parity in (("run", "exact"), ("to_image_data", "exact"), ("oil", "ties"),
                             ("pink_noise", "trap"), ("blur", "mismatch")):
            rows = samples(name, (6, 8, 5), (True, True, False))
            rows[2]["Parity"] = parity
            self.assertEqual(compare(rows), (False, False, None, None))


if __name__ == "__main__":
    unittest.main()
