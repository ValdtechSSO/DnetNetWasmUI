using System;
using System.Globalization;
using System.Text.RegularExpressions;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.Components.Form
{
    /// <summary>
    /// Field rules with the meaning and default messages of the DataAnnotations attributes Dnet.Blazor models
    /// use (<c>[Required]</c>, <c>[Range]</c>, <c>[RegularExpression]</c>, <c>[EmailAddress]</c>,
    /// <c>[StringLength]</c>). NetWasm has no reflection, so rules are listed explicitly on each
    /// <see cref="Field{T}"/> instead of read from attributes:
    /// <code>new Field&lt;string&gt;("", DnetValidators.Required("Name"))</code>
    /// <c>displayName</c> replaces <c>{0}</c> in the default message, as the member name does in
    /// DataAnnotations; pass <c>errorMessage</c> to use your own text (<c>{0}</c> is still replaced).
    /// </summary>
    public static class DnetValidators
    {
        /// <summary><c>[Required]</c>: fails for <see langword="null"/>, and for empty or white-space text.</summary>
        public static Validator<T> Required<T>(string displayName, string? errorMessage = null) =>
            value =>
            {
                var missing = value is null || (value is string text && string.IsNullOrWhiteSpace(text));
                return missing ? Format(errorMessage ?? "The {0} field is required.", displayName) : null;
            };

        /// <summary><c>[Range(minimum, maximum)]</c> on a value type (<c>int</c>, <c>double</c>, <c>decimal</c>, <c>DateTime</c>…).</summary>
        public static Validator<T> Range<T>(T minimum, T maximum, string displayName, string? errorMessage = null)
            where T : struct, IComparable<T> =>
            value => value.CompareTo(minimum) >= 0 && value.CompareTo(maximum) <= 0
                ? null
                : Format(errorMessage ?? "The field {0} must be between {1} and {2}.", displayName, minimum, maximum);

        /// <summary><c>[Range(minimum, maximum)]</c> on a nullable value type; <see langword="null"/> passes, as in DataAnnotations.</summary>
        public static Validator<T?> NullableRange<T>(T minimum, T maximum, string displayName, string? errorMessage = null)
            where T : struct, IComparable<T>
        {
            var range = Range(minimum, maximum, displayName, errorMessage);
            return value => value is { } v ? range(v) : null;
        }

        /// <summary>
        /// <c>[RegularExpression(pattern)]</c>: non-empty text must match the whole pattern. Uses
        /// <see cref="Regex"/>, which adds to the download only in apps that call this rule.
        /// </summary>
        public static Validator<string> RegularExpression(string pattern, string displayName, string? errorMessage = null)
        {
            var regex = new Regex(pattern, RegexOptions.CultureInvariant);
            return value =>
            {
                if (string.IsNullOrEmpty(value)) return null;
                var match = regex.Match(value);
                return match.Success && match.Index == 0 && match.Length == value.Length
                    ? null
                    : Format(errorMessage ?? "The field {0} must match the regular expression '{1}'.", displayName, pattern);
            };
        }

        /// <summary><c>[EmailAddress]</c>: non-empty text needs exactly one <c>@</c>, neither first nor last.</summary>
        public static Validator<string> EmailAddress(string displayName, string? errorMessage = null) =>
            value =>
            {
                if (string.IsNullOrEmpty(value)) return null;
                var at = value.IndexOf('@');
                return at > 0 && at == value.LastIndexOf('@') && at != value.Length - 1
                    ? null
                    : Format(errorMessage ?? "The {0} field is not a valid e-mail address.", displayName);
            };

        /// <summary><c>[StringLength(maximumLength, MinimumLength = minimumLength)]</c>; <see langword="null"/> passes.</summary>
        public static Validator<string> StringLength(int maximumLength, string displayName, int minimumLength = 0, string? errorMessage = null) =>
            value =>
            {
                if (value is null) return null;
                if (value.Length <= maximumLength && value.Length >= minimumLength) return null;
                var message = errorMessage ?? (minimumLength > 0
                    ? "The field {0} must be a string with a minimum length of {2} and a maximum length of {1}."
                    : "The field {0} must be a string with a maximum length of {1}.");
                return Format(message, displayName, maximumLength, minimumLength);
            };

        private static string Format(string message, string displayName, params object[] arguments)
        {
            var all = new object[arguments.Length + 1];
            all[0] = displayName;
            Array.Copy(arguments, 0, all, 1, arguments.Length);
            return string.Format(CultureInfo.InvariantCulture, message, all);
        }
    }
}
