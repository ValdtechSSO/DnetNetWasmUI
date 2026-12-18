using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Dnet.Image.Animation;

// A composition is sampled for every frame, and a JsonElement scans an array from its start for
// each index, searches an object's text for each name and parses a number each time it is read.
// The document is therefore converted once, when it is parsed, into values that are indexed
// directly. The members mirror the JsonElement ones the player uses, including what they throw,
// so a malformed composition fails where and how it did before. The one difference is a member
// name that cannot be decoded: it never matches, where JsonElement threw once a lookup reached it.
internal readonly struct LottieValue
{
    // What a value without storage of its own is. Number tags also record what JsonElement would
    // answer to TryGetDouble and GetInt32 for the token.
    private sealed class Tag(JsonValueKind kind, bool real = false, bool integer = false)
    {
        internal readonly JsonValueKind Kind = kind;
        internal readonly bool Real = real, Integer = integer;
    }

    private sealed class Members(string?[] names, LottieValue[] values)
    {
        internal readonly string?[] Names = names;   // shared by every object with the same names in the same order
        internal readonly LottieValue[] Values = values;
    }

    private static readonly Tag Real = new(JsonValueKind.Number, true), Integer = new(JsonValueKind.Number, true, true),
        Invalid = new(JsonValueKind.Number), True = new(JsonValueKind.True), False = new(JsonValueKind.False),
        Null = new(JsonValueKind.Null),
        // A string that JsonElement cannot decode fails when it is read, not when the document is parsed.
        Unreadable = new(JsonValueKind.String);

    // Null when undefined. Otherwise a tag, a string, the members of an object, or the items of
    // an array: LottieValue[], or double[] when every item is a plain number.
    private readonly object? content;
    private readonly double number;

    private LottieValue(object? content, double number = 0) => (this.content, this.number) = (content, number);

    // What GetInt32 accepts is decided by the token's spelling, which a double does not keep. An
    // array is stored as plain doubles only if this rule gives the token's answer for every item.
    private static bool Whole(double value) => value == Math.Floor(value) && value >= int.MinValue && value <= int.MaxValue;

    internal static LottieValue From(JsonElement element) => new Reader().Read(element);

    private sealed class Reader
    {
        private readonly Dictionary<string, string> strings = [];
        private readonly Dictionary<int, string?[]> shapes = [];
        private readonly List<string?> names = [];

        private string Shared(string text)
        {
            if (text.Length > 32) return text;
            if (strings.TryGetValue(text, out string? kept)) return kept;
            strings.Add(text, text);
            return text;
        }

        internal LottieValue Read(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    var values = new LottieValue[element.GetPropertyCount()];
                    // Nested objects add their names after these and remove them again.
                    int first = names.Count, count = 0;
                    foreach (var member in element.EnumerateObject())
                    {
                        string? name = null;
                        try { name = Shared(member.Name); }
                        catch (InvalidOperationException) { }
                        names.Add(name);
                        values[count++] = Read(member.Value);
                    }
                    var shape = new HashCode();
                    for (int i = first; i < names.Count; i++) shape.Add(names[i] == null ? 0 : RuntimeHelpers.GetHashCode(names[i]!));
                    int key = shape.ToHashCode();
                    if (!shapes.TryGetValue(key, out var known) || !Same(known, first))
                        shapes[key] = known = names.GetRange(first, count).ToArray();
                    names.RemoveRange(first, count);
                    return new(new Members(known, values));
                case JsonValueKind.Array:
                    int length = element.GetArrayLength(), index = 0;
                    if (length == 0) return new(Array.Empty<LottieValue>());
                    double[]? numbers = null;
                    LottieValue[]? items = null;
                    foreach (var item in element.EnumerateArray())
                    {
                        if (items == null)
                        {
                            if (Number(item, out double value, out bool integer) && integer == Whole(value))
                            {
                                numbers ??= new double[length];
                                numbers[index++] = value;
                                continue;
                            }
                            // Not all plain numbers after all: keep the ones read so far as values.
                            items = new LottieValue[length];
                            for (int i = 0; i < index; i++) items[i] = Plain(numbers![i]);
                        }
                        items[index++] = Read(item);
                    }
                    return items == null ? new(numbers) : new(items);
                case JsonValueKind.String:
                    try { return new(Shared(element.GetString()!)); }
                    catch (InvalidOperationException) { return new(Unreadable); }
                case JsonValueKind.Number:
                    return Number(element, out double number, out bool whole) ? new(whole ? Integer : Real, number) : new(Invalid, number);
                case JsonValueKind.True: return new(True);
                case JsonValueKind.False: return new(False);
                default: return new(Null);
            }
        }

        private bool Same(string?[] known, int first)
        {
            if (known.Length != names.Count - first) return false;
            for (int i = 0; i < known.Length; i++)
                if (!ReferenceEquals(known[i], names[first + i])) return false;
            return true;
        }

        // Whether the element is a number that TryGetDouble reads, and whether GetInt32 accepts it.
        // Only a whole value in range can be spelled as a 32-bit integer, so only that case is asked.
        private static bool Number(JsonElement element, out double value, out bool integer)
        {
            integer = false;
            value = 0;
            if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out value)) return false;
            integer = Whole(value) && element.TryGetInt32(out _);
            return true;
        }
    }

    internal JsonValueKind ValueKind => content switch
    {
        Tag tag => tag.Kind,
        Members => JsonValueKind.Object,
        null => JsonValueKind.Undefined,
        string => JsonValueKind.String,
        _ => JsonValueKind.Array
    };

    private InvalidOperationException Mismatch() => new("The Lottie value is " + ValueKind + ".");

    // As in JsonElement, the last member with the name wins.
    internal bool TryGetProperty(string name, out LottieValue value)
    {
        if (content is not Members members) throw Mismatch();
        var names = members.Names;
        for (int i = names.Length - 1; i >= 0; i--)
            if (names[i] == name)
            {
                value = members.Values[i];
                return true;
            }
        value = default;
        return false;
    }

    internal int GetArrayLength() => content switch
    {
        LottieValue[] items => items.Length,
        double[] numbers => numbers.Length,
        _ => throw Mismatch()
    };

    internal LottieValue this[int index] => content switch
    {
        LottieValue[] items => items[index],
        double[] numbers => Plain(numbers[index]),
        _ => throw Mismatch()
    };

    private static LottieValue Plain(double value) => new(Whole(value) ? Integer : Real, value);

    internal Sequence EnumerateArray() => content is LottieValue[] or double[] ? new(this) : throw Mismatch();

    internal readonly struct Sequence(LottieValue array)
    {
        public Enumerator GetEnumerator() => new(array);
    }

    internal struct Enumerator(LottieValue array)
    {
        private readonly int length = array.GetArrayLength();
        private int index = -1;
        public readonly LottieValue Current => array[index];
        public bool MoveNext() => ++index < length;
    }

    internal string? GetString() => content switch
    {
        string text => text,
        Tag tag when ReferenceEquals(tag, Null) => null,
        _ => throw Mismatch()
    };

    internal bool TryGetDouble(out double value)
    {
        if (content is not Tag { Kind: JsonValueKind.Number } tag) throw Mismatch();
        value = number;
        return tag.Real;
    }

    internal int GetInt32()
    {
        if (content is not Tag { Kind: JsonValueKind.Number } tag) throw Mismatch();
        return tag.Integer ? (int)number : throw new FormatException("Expected a 32-bit integer.");
    }
}
