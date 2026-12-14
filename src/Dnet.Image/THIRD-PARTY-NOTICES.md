# Third-party notices

## Photon and the C# port

Dnet.Image is a modified C# port of [photon-rs 0.3.3](https://github.com/silvia-odwyer/photon/tree/685f5b155b36c5611c08ca678bb78ddbab3edbac).
Copyright 2023, Silvia O'Dwyer. Apache-2.0, see LICENSE.md.
The port changes the language, API, memory management, browser bindings and algorithms.
It adds independent implementations and optimizations. The original Rust binary is used separately in DnetImageLab.

## Fonts and rasterization

Roboto-Regular.ttf (version 2.137) comes from photon-rs 0.3.3. Copyright 2011 Google Inc. All Rights Reserved. Apache-2.0 (see LICENSE.md). Dnet.Image keeps the original build input unchanged. The embedded data is a compressed adaptation containing the character map, horizontal metrics, updated glyph offsets and outlines without hint programs.

Text.cs and Roboto.cs adapt glyph positioning from rusttype 0.9.2 (Dylan Ede, Jeremy Soller and Alex Butler), contour processing from ttf-parser 0.6.2 (Evgeniy Reizner) and coverage calculations from ab_glyph_rasterizer 0.1.5 (Alex Butler) under Apache-2.0 (see LICENSE.md).

The rasterizer adapts font-rs (https://github.com/raphlinus/font-rs).
Copyright 2015 Google Inc. All rights reserved.
Modifications copyright (C) 2020 Alex Butler.
The C# adaptation uses the line and quadratic outline paths. Apache-2.0, see LICENSE.md.

## Noise, sampling, codecs and mathematics

SpatialEffects.cs adapts Gaurav Patel's perlin2d 0.2.6 under Apache-2.0 (see LICENSE.md). The C# implementation specializes the noise generator for Photon's fixed parameters and shares the smoothed lattice between samples.

The C# resampler, JPEG and VP8L encoders adapt the Rust image crate 0.24.9 by the image-rs Developers. Its MIT licence is included in LICENSE-image-MIT.

ResizeMath.cs adapts the finite, nonpositive part of expf from Rust libm 0.2.8. ColourMath.cs adapts the colour conversion ranges of powf, cbrtf, atanf, atan2f and the sine and cosine kernels from the same version. The implementations originated in FreeBSD msun. Conversion to float by Ian Lance Taylor, Cygnus Support. Debugging and optimizations by Bruce D. Evans.

    Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.

    Developed at SunPro, a Sun Microsystems, Inc. business.
    Permission to use, copy, modify, and distribute this
    software is freely granted, provided that this notice
    is preserved.

The libm crate's MIT licence follows.

Copyright (c) 2018 Jorge Aparicio

Permission is hereby granted, free of charge, to any
person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the
Software without restriction, including without
limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software
is furnished to do so, subject to the following
conditions:

The above copyright notice and this permission notice
shall be included in all copies or substantial portions
of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF
ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED
TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A
PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT
SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR
IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.

## JPEG

This software is based in part on the work of the Independent JPEG Group.
The C# encoder combines the two integer transform passes into one routine and follows the rounding of the Rust image adaptation of jfdctint.c. See README-IJG.txt for the original IJG 9a documentation and conditions.

## Colour conversions, seam carving, JPEG reconstruction, PNG, DEFLATE and WebP symbol order

ColourSpaces.cs, Multiple.cs and PerceptualColour.cs adapt Palette 0.6.1 (Copyright (c) 2015 Erik Hedvall) under the MIT terms below.

SeamCarving.cs and Text.cs adapt imageproc 0.23.0 (Copyright (c) 2015 PistonDevelopers). JpegReconstruction.cs and JpegDecoder.cs adapt the integer inverse transform, colour conversion and chroma upsampling in jpeg-decoder 0.3.1 (Copyright (c) 2016 The jpeg-decoder Developers). The MIT terms below apply to both adaptations.

PngEncoder.cs adapts adaptive filtering from png 0.17.14 (Copyright (c) 2015 nwin) and the fast compression code and tables from fdeflate 0.3.6. WebPSymbolOrder.cs adapts the Rust standard library's unstable sort for frequency tables (rust-lang/rust revision 3f43b1a636738f41c48df073c5bcb97a97bf8459, the Rust Project Developers). The MIT terms below apply to these adaptations.

Permission is hereby granted, free of charge, to any
person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the
Software without restriction, including without
limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software
is furnished to do so, subject to the following
conditions:

The above copyright notice and this permission notice
shall be included in all copies or substantial portions
of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF
ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED
TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A
PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT
SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR
IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
