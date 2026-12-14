# Third-party notices

## AV1 specification tables

The generated files under Codecs/Avif/Av1/Tables contain tables transcribed through
Meziantou.Framework.Imaging from the [AV1 Bitstream & Decoding Process Specification](https://github.com/AOMediaCodec/av1-spec/tree/5e04f3f75e73a5898d7616c47c52f032144b8f80).
Copyright 2018, The Alliance for Open Media. See LICENSE-AV1.txt for the original notice
and disclaimer and https://aomedia.org/about/legal/ for AOMedia's licensing information.

The software licences in this package do not establish patent clearance for every codec or use.
In particular, assess HEVC licensing for HEIC in your markets before deployment.

## Channels, greyscale, noise, text and browser helpers

Channels16.cs, Monochrome16.cs, Noise16.cs, Text16.cs and ImageBrowser16.cs adapt photon-rs 0.3.3 (Copyright 2023 Silvia O'Dwyer, Apache-2.0, see LICENSE.md) through Dnet.Image. Text16.cs uses Dnet.Image's rasterizer and adapts imageproc 0.23.0 (Copyright (c) 2015 PistonDevelopers) under the following MIT terms.

```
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
```

## Effects and filters

Effects16.cs, SpatialEffects16.cs and Filters16.cs adapt photon-rs 0.3.3 (Copyright 2023 Silvia O'Dwyer, Apache-2.0) through Dnet.Image. The displacement noise in SpatialEffects16.cs adapts Gaurav Patel's perlin2d 0.2.6 under Apache-2.0. See LICENSE.md.

## Colour and blending

ColourSpaces16.cs, PerceptualColour16.cs and Multiple16.cs adapt photon-rs 0.3.3 (Copyright 2023 Silvia O'Dwyer, Apache-2.0, see LICENSE.md) and Palette 0.6.1 (Copyright (c) 2015 Erik Hedvall, MIT, see LICENSE-image-MIT) through Dnet.Image.

## Spatial operations

Convolution16.cs adapts the convolution kernels of photon-rs 0.3.3 (Copyright 2023 Silvia O'Dwyer, Apache-2.0, see LICENSE.md) through Dnet.Image. Resize16.cs follows the sampling conventions of image 0.24.9 through Dnet.Image (see LICENSE-image-MIT).

## Meziantou.Framework.Imaging

The managed codecs under Codecs, HeifOutput and JpegXlOutput are adapted from
[Meziantou.Framework.Imaging 1.2.26](https://github.com/meziantou/Meziantou.Framework/tree/e8fb38de476f63e24f38eba1afc49fc71d5206a4/src/Meziantou.Framework.Imaging).
The adaptation selects decoding and encoding paths, uses a single worker, and connects the image buffers, metadata and limits to Dnet.Image.
The WebP folder includes the VP8 key-frame encoder, sliding-window decoder, VP8L reader, alpha decoder, prediction, transforms, entropy coding, filtering and YUV conversion. The RIFF container and the alpha encoder use Dnet.Image.
Only the adapted source is included in this package.

```
MIT License

Copyright (c) Gérald Barré

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## libjxl

The JPEG XL decoder includes adaptations from
[libjxl 0.13.0](https://github.com/libjxl/libjxl/tree/v0.13.0)
via Meziantou.Framework.Imaging. These cover adaptive LF smoothing in JpegXlVarDctDecoder,
meta-channel shifts in JpegXlModularTransform and the error function in JpegXlSplines.
The lossy encoder also uses the adaptive quantization heuristic from
[libjxl 0.12.0](https://github.com/libjxl/libjxl/tree/v0.12.0) in JpegXlAdaptiveQuantization,
ported from lib/jxl/enc_adaptive_quantization.cc and lib/jxl/quantizer.cc.

```
Copyright (c) the JPEG XL Project Authors.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## jixel

- Project: jixel, a JPEG XL encoder
- Source: <https://github.com/awxkee/jixel>
- License: BSD-3-Clause OR Apache-2.0, used under BSD-3-Clause
- Version: commit 80d3aa2 (2026-11-05)
- Used for: the settings of the frames of the lossy JPEG XL encoder
  (`Codecs/JpegXl/Encoding/JpegXlVarDctEncoder.cs`): no Gabor-like filter, the weight of the adaptive
  quantization field by distance (`GetFieldStrength`), the zero thresholds of the coefficients (`GetZeroThresholds`),
  the iterations, first-iteration strength and sharpness of the edge-preserving filter, and the step of the LF values of
  X, from `src/frame/quantization.rs`, `src/adaptive_quant.rs` and `src/group.rs`.

```
Copyright (c) Radzivon Bartoshyk. All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

1.  Redistributions of source code must retain the above copyright notice, this
    list of conditions and the following disclaimer.

2.  Redistributions in binary form must reproduce the above copyright notice,
    this list of conditions and the following disclaimer in the documentation
    and/or other materials provided with the distribution.

3.  Neither the name of the copyright holder nor the names of its
    contributors may be used to endorse or promote products derived from
    this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```
