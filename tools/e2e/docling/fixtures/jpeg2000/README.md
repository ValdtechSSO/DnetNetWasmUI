# JPEG 2000 reference images

The input samples are synthetic. The test runner only needs the committed files. No native codec is linked or loaded by Dnet.Docling.

OpenJPEG 2.5.4 produced the following files from interleaved unsigned bytes. For byte index `i` starting at zero, the value is `(17*i + 5*floor(i/11) + 23) % 256`. All files use standard precincts and 64×64 code blocks except `smallblocks`, which uses 8×8. RGB streams use the multicomponent transform.

| File | Dimensions | Tile | Resolutions | Rates | Progression |
| --- | --- | --- | --- | --- | --- |
| small.j2c | 7×5 | 4×3 | 2 | 8, 2, 1 | LRCP |
| outer.j2c | 129×65 | 64×32 | 5 | 16, 8, 2, 1 | LRCP |
| smallblocks.j2c | 41×29 | 41×29 | 2 | 12, 6, 2, 1 | LRCP |
| rgb.jp2 | 17×12 | 9×7 | 3 | 6, 2, 1 | RLCP |
| rpcl.jp2 | 35×33 | 17×17 | 3 | 8, 3, 1 | RPCL |
| pcrl.jp2 | 43×29 | 17×14 | 3 | 8, 3, 1 | PCRL |
| cprl.jp2 | 17×12 | 9×7 | 3 | 8, 3, 1 | CPRL |
| tinyLossy.jp2 | 15×15 | 5×5 | 3 | 4, 1 | LRCP |

Only `tinyLossy` uses irreversible 9/7 coding. The corresponding `.rgb` file contains OpenJPEG's decoded bytes. Allow one level per channel for fixed-point rounding.

The two 9×7 sYCC files combine independently encoded one-resolution gray packets with sampling periods of 2×1 and 2×2 for Cb and Cr. The JP2 enumerated color space is 18. OpenJPEG's component API verified each plane against the input sequences. For sample index `j` in the respective plane, Y is `64+32*(j%4)`, Cb is `128+16*(j%5-2)` and Cr is `128+8*(j%7-3)`. The tests verify expansion and RGB conversion through the final odd row and column.
