// Adapted from libm 0.2.8's expf (FreeBSD msun). See THIRD-PARTY-NOTICES.md.
namespace Dnet.Photon;

internal static class ResizeMath
{
    // Match the f32 exponential in Photon's WASM. Gaussian only requests finite nonpositive exponents
    // near the kernel support. A one-ulp weight difference can move a channel across a half-byte tie.
    internal static float GaussianExp(float x)
    {
        if (-x <= 0.00006103515625f) return 1f + x;
        var exponent = 0;
        var hi = x;
        float lo = 0;
        if (-x > 0.3465735912f)
        {
            exponent = -x > 1.03972077f ? (int)(1.4426950216f * x - 0.5f) : -1;
            hi = x - exponent * 0.69314575195f;
            lo = exponent * 0.0000014286067653f;
            x = hi - lo;
        }

        var square = x * x;
        var c = x - square * (0.16666625440f + square * -0.0027667332906f);
        var reduced = 1f + (x * c / (2f - c) - lo + hi);
        return reduced * BitConverter.Int32BitsToSingle((exponent + 127) << 23);
    }
}
