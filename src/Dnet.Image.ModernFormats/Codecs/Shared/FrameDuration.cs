// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly struct FrameDuration : IEquatable<FrameDuration>, IComparable<FrameDuration>, IComparable
{
    private const long TicksPerSecond = TimeSpan.TicksPerSecond;

    private readonly long _numerator;

    // Stored as (denominator - 1) so that default(FrameDuration) is the valid value 0/1
    private readonly long _denominatorMinusOne;

    public FrameDuration(long numerator, long denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);

        if (numerator == 0)
        {
            _numerator = 0;
            _denominatorMinusOne = 0;
            return;
        }

        var gcd = GreatestCommonDivisor(numerator, denominator);
        _numerator = numerator / gcd;
        _denominatorMinusOne = (denominator / gcd) - 1;
    }

    public static FrameDuration Zero => default;

    public long Numerator => _numerator;

    public long Denominator => _denominatorMinusOne + 1;

    public bool IsZero => _numerator == 0;

    public double TotalSeconds => (double)_numerator / Denominator;

    public double TotalMilliseconds => (double)((Int128)_numerator * 1000) / Denominator;

    public static FrameDuration FromMilliseconds(long milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        return new FrameDuration(milliseconds, 1000);
    }

    public static FrameDuration FromTimeSpan(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(value), value, "The duration must not be negative.");

        return new FrameDuration(value.Ticks, TicksPerSecond);
    }

    public TimeSpan ToTimeSpan()
    {
        var denominator = (Int128)Denominator;
        var scaled = (Int128)_numerator * TicksPerSecond;
        var ticks = Int128.DivRem(scaled, denominator);
        var result = ticks.Quotient;
        if (ticks.Remainder * 2 >= denominator)
        {
            result++;
        }

        if (result > TimeSpan.MaxValue.Ticks)
            throw new OverflowException("The duration is too large to be represented as a TimeSpan.");

        return TimeSpan.FromTicks((long)result);
    }

    public FrameDuration Add(FrameDuration other)
    {
        if (other.IsZero)
            return this;

        if (IsZero)
            return other;

        if (Denominator == other.Denominator)
            return FromInt128((Int128)_numerator + other._numerator, Denominator);

        var numerator = ((Int128)_numerator * other.Denominator) + ((Int128)other._numerator * Denominator);
        return FromInt128(numerator, (Int128)Denominator * other.Denominator);
    }

    public FrameDuration Subtract(FrameDuration other)
    {
        if (other.IsZero)
            return this;

        var numerator = ((Int128)_numerator * other.Denominator) - ((Int128)other._numerator * Denominator);
        if (numerator < 0)
            throw new OverflowException("The difference is negative: a frame duration cannot be negative.");

        return FromInt128(numerator, (Int128)Denominator * other.Denominator);
    }

    public bool Equals(FrameDuration other) => _numerator == other._numerator && _denominatorMinusOne == other._denominatorMinusOne;

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FrameDuration other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(_numerator, _denominatorMinusOne);

    public int CompareTo(FrameDuration other)
    {
        var left = (Int128)_numerator * other.Denominator;
        var right = (Int128)other._numerator * Denominator;
        return left.CompareTo(right);
    }

    public int CompareTo(object? obj)
    {
        if (obj is null)
            return 1;

        if (obj is FrameDuration other)
            return CompareTo(other);

        throw new ArgumentException($"Object must be of type {nameof(FrameDuration)}.", nameof(obj));
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Numerator}/{Denominator} s");

    public static bool operator ==(FrameDuration left, FrameDuration right) => left.Equals(right);

    public static bool operator !=(FrameDuration left, FrameDuration right) => !left.Equals(right);

    public static bool operator <(FrameDuration left, FrameDuration right) => left.CompareTo(right) < 0;

    public static bool operator <=(FrameDuration left, FrameDuration right) => left.CompareTo(right) <= 0;

    public static bool operator >(FrameDuration left, FrameDuration right) => left.CompareTo(right) > 0;

    public static bool operator >=(FrameDuration left, FrameDuration right) => left.CompareTo(right) >= 0;

    public static FrameDuration operator +(FrameDuration left, FrameDuration right) => left.Add(right);

    public static FrameDuration operator -(FrameDuration left, FrameDuration right) => left.Subtract(right);

    private static FrameDuration FromInt128(Int128 numerator, Int128 denominator)
    {
        Debug.Assert(numerator >= 0 && denominator > 0);
        if (numerator == 0)
            return Zero;

        var gcd = GreatestCommonDivisor(numerator, denominator);
        numerator /= gcd;
        denominator /= gcd;
        if (numerator > long.MaxValue || denominator > long.MaxValue)
            throw new OverflowException("The result cannot be represented exactly as a frame duration: its normalized numerator or denominator exceeds 64 bits.");

        return new FrameDuration((long)numerator, (long)denominator);
    }

    private static Int128 GreatestCommonDivisor(Int128 a, Int128 b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }

    private static long GreatestCommonDivisor(long a, long b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}
