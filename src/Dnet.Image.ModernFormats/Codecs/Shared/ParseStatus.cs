// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Diagnostics;

namespace Dnet.Image.ModernFormats.Codecs;

internal readonly struct ParseStatus : IEquatable<ParseStatus>
{
    private ParseStatus(int requiredBytes, bool acceptsEndOfInput)
    {
        RequiredBytes = requiredBytes;
        AcceptsEndOfInput = acceptsEndOfInput;
    }

    public static ParseStatus Complete => default;

    public int RequiredBytes { get; }

    public bool AcceptsEndOfInput { get; }

    public bool IsComplete => RequiredBytes == 0;

    public static ParseStatus NeedMoreData(int requiredBytes)
    {
        Debug.Assert(requiredBytes > 0);
        return new ParseStatus(requiredBytes, acceptsEndOfInput: false);
    }

    public static ParseStatus NeedMoreDataOrEnd(int requiredBytes)
    {
        Debug.Assert(requiredBytes > 0);
        return new ParseStatus(requiredBytes, acceptsEndOfInput: true);
    }

    public bool Equals(ParseStatus other) => RequiredBytes == other.RequiredBytes && AcceptsEndOfInput == other.AcceptsEndOfInput;

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is ParseStatus other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(RequiredBytes, AcceptsEndOfInput);

    public override string ToString()
    {
        if (IsComplete)
            return "Complete";

        return AcceptsEndOfInput
            ? string.Create(CultureInfo.InvariantCulture, $"NeedMoreDataOrEnd({RequiredBytes})")
            : string.Create(CultureInfo.InvariantCulture, $"NeedMoreData({RequiredBytes})");
    }
}
