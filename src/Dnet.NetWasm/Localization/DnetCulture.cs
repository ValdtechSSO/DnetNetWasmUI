using System;
using System.Text;

namespace Dnet.NetWasm.Localization;

/// <summary>
/// Formatting data for one culture. NetWasm runs in invariant globalization mode (no named cultures,
/// no ICU), so Dnet carries the data it needs for the cultures it supports, generated at build time
/// from desktop .NET (see ADR-0003). Formatting follows the .NET custom date/number patterns.
/// </summary>
public sealed class DnetCulture
{
    internal DnetCulture(
        string name, string language, string nativeName,
        string decimalSeparator, string groupSeparator, string negativeSign, int[] groupSizes, int percentPattern,
        DayOfWeek firstDayOfWeek,
        string shortDatePattern, string longDatePattern, string shortTimePattern, string longTimePattern,
        string yearMonthPattern, string monthDayPattern, string dateSeparator, string timeSeparator,
        string amDesignator, string pmDesignator,
        string[] monthNames, string[] abbreviatedMonthNames,
        string[] monthGenitiveNames, string[] abbreviatedMonthGenitiveNames,
        string[] dayNames, string[] abbreviatedDayNames, string[] shortestDayNames)
    {
        Name = name;
        Language = language;
        NativeName = nativeName;
        DecimalSeparator = decimalSeparator;
        GroupSeparator = groupSeparator;
        NegativeSign = negativeSign;
        GroupSizes = groupSizes;
        PercentPattern = percentPattern;
        FirstDayOfWeek = firstDayOfWeek;
        ShortDatePattern = shortDatePattern;
        LongDatePattern = longDatePattern;
        ShortTimePattern = shortTimePattern;
        LongTimePattern = longTimePattern;
        YearMonthPattern = yearMonthPattern;
        MonthDayPattern = monthDayPattern;
        DateSeparator = dateSeparator;
        TimeSeparator = timeSeparator;
        AmDesignator = amDesignator;
        PmDesignator = pmDesignator;
        MonthNames = monthNames;
        AbbreviatedMonthNames = abbreviatedMonthNames;
        MonthGenitiveNames = monthGenitiveNames;
        AbbreviatedMonthGenitiveNames = abbreviatedMonthGenitiveNames;
        DayNames = dayNames;
        AbbreviatedDayNames = abbreviatedDayNames;
        ShortestDayNames = shortestDayNames;
    }

    private DnetCulture(string name, DnetCulture data) : this(
        name, data.Language, data.NativeName, data.DecimalSeparator, data.GroupSeparator, data.NegativeSign,
        data.GroupSizes, data.PercentPattern, data.FirstDayOfWeek, data.ShortDatePattern, data.LongDatePattern,
        data.ShortTimePattern, data.LongTimePattern, data.YearMonthPattern, data.MonthDayPattern,
        data.DateSeparator, data.TimeSeparator, data.AmDesignator, data.PmDesignator, data.MonthNames,
        data.AbbreviatedMonthNames, data.MonthGenitiveNames, data.AbbreviatedMonthGenitiveNames,
        data.DayNames, data.AbbreviatedDayNames, data.ShortestDayNames)
    {
        IsApproximation = true;
    }

    /// <summary>The culture name, such as <c>es-ES</c>.</summary>
    public string Name { get; }

    /// <summary>The two-letter language: <c>es</c> or <c>en</c>.</summary>
    public string Language { get; }

    /// <summary>The culture's own display name.</summary>
    public string NativeName { get; }

    /// <summary>True when the name has no data of its own and uses its language's default formats.</summary>
    public bool IsApproximation { get; }

    /// <summary>The decimal separator.</summary>
    public string DecimalSeparator { get; }

    /// <summary>The digit group separator.</summary>
    public string GroupSeparator { get; }

    /// <summary>The negative sign.</summary>
    public string NegativeSign { get; }

    /// <summary>
    /// Digits per group, from the decimal point leftwards; the last size repeats and 0 stops grouping
    /// (.NET's <c>NumberGroupSizes</c>: <c>3</c> in most cultures, <c>3, 2</c> in en-IN).
    /// </summary>
    public int[] GroupSizes { get; }

    /// <summary>.NET's <c>PercentPositivePattern</c>: 0 is <c>n %</c>, 1 is <c>n%</c>, 2 is <c>%n</c>, 3 is <c>% n</c>.</summary>
    public int PercentPattern { get; }

    /// <summary>The first day of the week.</summary>
    public DayOfWeek FirstDayOfWeek { get; }

    /// <summary>The short date pattern (<c>d</c>).</summary>
    public string ShortDatePattern { get; }

    /// <summary>The long date pattern (<c>D</c>).</summary>
    public string LongDatePattern { get; }

    /// <summary>The short time pattern (<c>t</c>).</summary>
    public string ShortTimePattern { get; }

    /// <summary>The long time pattern (<c>T</c>).</summary>
    public string LongTimePattern { get; }

    /// <summary>The year-month pattern (<c>y</c>).</summary>
    public string YearMonthPattern { get; }

    /// <summary>The month-day pattern (<c>m</c>).</summary>
    public string MonthDayPattern { get; }

    /// <summary>The date separator that <c>/</c> stands for in a pattern.</summary>
    public string DateSeparator { get; }

    /// <summary>The time separator that <c>:</c> stands for in a pattern.</summary>
    public string TimeSeparator { get; }

    /// <summary>The AM designator.</summary>
    public string AmDesignator { get; }

    /// <summary>The PM designator.</summary>
    public string PmDesignator { get; }

    /// <summary>Month names, January first.</summary>
    public string[] MonthNames { get; }

    /// <summary>Abbreviated month names, January first.</summary>
    public string[] AbbreviatedMonthNames { get; }

    /// <summary>Month names used next to a day number.</summary>
    public string[] MonthGenitiveNames { get; }

    /// <summary>Abbreviated month names used next to a day number.</summary>
    public string[] AbbreviatedMonthGenitiveNames { get; }

    /// <summary>Day names, Sunday first.</summary>
    public string[] DayNames { get; }

    /// <summary>Abbreviated day names, Sunday first.</summary>
    public string[] AbbreviatedDayNames { get; }

    /// <summary>The shortest day names, Sunday first.</summary>
    public string[] ShortestDayNames { get; }

    internal DnetCulture WithName(string name) => new(name, this);

    /// <summary>Formats a whole number, with group separators when <paramref name="grouped"/> is true.</summary>
    public string FormatInteger(long value, bool grouped = false)
    {
        var negative = value < 0;
        // Work on the magnitude as ulong so long.MinValue does not overflow.
        var magnitude = negative ? unchecked((ulong)(-(value + 1)) + 1UL) : (ulong)value;
        var digits = magnitude.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var body = grouped ? Group(digits) : digits;
        return negative ? NegativeSign + body : body;
    }

    /// <summary>
    /// Formats a number like .NET's <c>N</c>/<c>F</c> format: <paramref name="decimals"/> fixed decimals,
    /// or, when null, the shortest round-trip digits. Group separators when <paramref name="grouped"/> is true.
    /// </summary>
    public string FormatNumber(double value, int? decimals = null, bool grouped = false)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var invariant = decimals is int fixedDecimals
            ? value.ToString("F" + fixedDecimals.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return Localize(invariant, grouped);
    }

    /// <summary>Formats a decimal like <see cref="FormatNumber(double, int?, bool)"/>.</summary>
    public string FormatNumber(decimal value, int? decimals = null, bool grouped = false)
    {
        var invariant = decimals is int fixedDecimals
            ? value.ToString("F" + fixedDecimals.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Localize(invariant, grouped);
    }

    /// <summary>
    /// Formats a value for display in this culture: numbers with this culture's separators (no grouping,
    /// as <c>Convert.ToString(value, culture)</c> does), dates with the short date and time patterns,
    /// anything else with its own <c>ToString()</c>.
    /// </summary>
    public string FormatValue(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        int i => FormatInteger(i),
        long l => FormatInteger(l),
        short s => FormatInteger(s),
        byte b => FormatInteger(b),
        sbyte sb => FormatInteger(sb),
        ushort us => FormatInteger(us),
        uint ui => FormatInteger(ui),
        ulong ul => ul.ToString(System.Globalization.CultureInfo.InvariantCulture),
        double d => FormatNumber(d),
        float f => Localize(f.ToString("R", System.Globalization.CultureInfo.InvariantCulture), grouped: false),
        decimal m => FormatNumber(m),
        DateTime dt => FormatDate(dt, ShortDatePattern) + " " + FormatDate(dt, LongTimePattern),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>
    /// Formats a date with a standard format letter (<c>d</c>, <c>D</c>, <c>t</c>, <c>T</c>, <c>g</c>,
    /// <c>G</c>, <c>f</c>, <c>F</c>, <c>y</c>, <c>m</c>) or a .NET custom pattern.
    /// </summary>
    public string FormatDate(DateTime value, string format)
    {
        var pattern = format switch
        {
            "d" => ShortDatePattern,
            "D" => LongDatePattern,
            "t" => ShortTimePattern,
            "T" => LongTimePattern,
            "g" => ShortDatePattern + " " + ShortTimePattern,
            "G" => ShortDatePattern + " " + LongTimePattern,
            "f" => LongDatePattern + " " + ShortTimePattern,
            "F" => LongDatePattern + " " + LongTimePattern,
            "y" or "Y" => YearMonthPattern,
            "m" or "M" => MonthDayPattern,
            _ => format,
        };
        return FormatPattern(value, pattern);
    }

    /// <summary>
    /// Converts a number formatted with the invariant culture (for example with a custom pattern such as
    /// <c>0.########</c>) to this culture's decimal separator and negative sign.
    /// </summary>
    public string FromInvariantNumber(string invariant) => Localize(invariant, grouped: false);

    private string Localize(string invariant, bool grouped)
    {
        var negative = invariant.Length > 0 && invariant[0] == '-';
        if (!negative && !grouped && invariant.IndexOf('.') < 0)
        {
            return invariant;
        }

        var start = negative ? 1 : 0;
        var point = invariant.IndexOf('.', start);
        var whole = point < 0
            ? (start == 0 ? invariant : invariant.Substring(start))
            : invariant.Substring(start, point - start);
        var fraction = point < 0 ? null : invariant.Substring(point + 1);
        var body = (grouped ? Group(whole) : whole) + (fraction is null ? string.Empty : DecimalSeparator + fraction);
        // .NET writes negative zero results such as "-0.0" without a sign only for integers; keep the sign
        // whenever any digit is non-zero, as N/F formatting does.
        return negative && HasNonZeroDigit(body) ? NegativeSign + body : body;
    }

    private static bool HasNonZeroDigit(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c >= '1' && c <= '9')
            {
                return true;
            }
        }

        return false;
    }

    private string Group(string digits)
    {
        // Split from the right with GroupSizes, as .NET's N format does.
        var size = GroupSizes.Length > 0 ? GroupSizes[0] : 0;
        if (size <= 0 || digits.Length <= size || string.IsNullOrEmpty(GroupSeparator))
        {
            return digits;
        }

        var separator = GroupSeparator;
        var separatorCount = 0;
        var remaining = digits.Length;
        var sizeIndex = 0;
        while (size > 0 && remaining > size)
        {
            separatorCount++;
            remaining -= size;
            if (sizeIndex < GroupSizes.Length - 1)
            {
                sizeIndex++;
                size = GroupSizes[sizeIndex];
            }
        }

        var totalLength = digits.Length + separatorCount * separator.Length;
        var buffer = new char[totalLength];
        var write = totalLength;
        var read = digits.Length;
        sizeIndex = 0;
        size = GroupSizes[0];
        while (size > 0 && read > size)
        {
            read -= size;
            write -= size;
            digits.CopyTo(read, buffer, write, size);
            write -= separator.Length;
            separator.CopyTo(0, buffer, write, separator.Length);
            if (sizeIndex < GroupSizes.Length - 1)
            {
                sizeIndex++;
                size = GroupSizes[sizeIndex];
            }
        }

        if (read > 0)
        {
            digits.CopyTo(0, buffer, 0, read);
        }

        return new string(buffer);
    }

    private string FormatPattern(DateTime value, string pattern)
    {
        var sb = new StringBuilder(pattern.Length + 16);
        for (var i = 0; i < pattern.Length;)
        {
            var c = pattern[i];
            var run = 1;
            while (i + run < pattern.Length && pattern[i + run] == c)
            {
                run++;
            }

            switch (c)
            {
                case 'd':
                    if (run == 1) sb.Append(value.Day);
                    else if (run == 2) Pad(sb, value.Day, 2);
                    else if (run == 3) sb.Append(AbbreviatedDayNames[(int)value.DayOfWeek]);
                    else sb.Append(DayNames[(int)value.DayOfWeek]);
                    break;
                case 'M':
                    if (run == 1) sb.Append(value.Month);
                    else if (run == 2) Pad(sb, value.Month, 2);
                    else if (run == 3) sb.Append((IsUseGenitiveForm(pattern, i, run) ? AbbreviatedMonthGenitiveNames : AbbreviatedMonthNames)[value.Month - 1]);
                    else sb.Append((IsUseGenitiveForm(pattern, i, run) ? MonthGenitiveNames : MonthNames)[value.Month - 1]);
                    break;
                case 'y':
                    if (run <= 2) Pad(sb, value.Year % 100, run);
                    else Pad(sb, value.Year, run);
                    break;
                case 'H':
                    Pad(sb, value.Hour, Math.Min(run, 2));
                    break;
                case 'h':
                    Pad(sb, value.Hour % 12 == 0 ? 12 : value.Hour % 12, Math.Min(run, 2));
                    break;
                case 'm':
                    Pad(sb, value.Minute, Math.Min(run, 2));
                    break;
                case 's':
                    Pad(sb, value.Second, Math.Min(run, 2));
                    break;
                case 't':
                    var designator = value.Hour < 12 ? AmDesignator : PmDesignator;
                    sb.Append(run == 1 && designator.Length > 0 ? designator.Substring(0, 1) : designator);
                    break;
                case '/':
                    for (var k = 0; k < run; k++) sb.Append(DateSeparator);
                    break;
                case ':':
                    for (var k = 0; k < run; k++) sb.Append(TimeSeparator);
                    break;
                case '\'':
                case '"':
                    // A quoted literal: everything up to the matching quote, as is.
                    var end = pattern.IndexOf(c, i + 1);
                    if (end < 0) end = pattern.Length;
                    sb.Append(pattern, i + 1, end - i - 1);
                    i = end + 1;
                    continue;
                case '\\':
                    if (i + 1 < pattern.Length) sb.Append(pattern[i + 1]);
                    i += 2;
                    continue;
                default:
                    sb.Append(c, run);
                    break;
            }

            i += run;
        }

        return sb.ToString();
    }

    private static void Pad(StringBuilder sb, int value, int width)
    {
        if (value >= 0)
        {
            if (width == 2 && value < 100)
            {
                sb.Append((char)('0' + value / 10));
                sb.Append((char)('0' + value % 10));
                return;
            }

            if (width == 4 && value < 10000)
            {
                sb.Append((char)('0' + value / 1000));
                sb.Append((char)('0' + (value / 100) % 10));
                sb.Append((char)('0' + (value / 10) % 10));
                sb.Append((char)('0' + value % 10));
                return;
            }
        }

        var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (var k = text.Length; k < width; k++)
        {
            sb.Append('0');
        }

        sb.Append(text);
    }

    // .NET's DateTimeFormat.IsUseGenitiveForm, verbatim in behaviour: the nearest run of 'd' before the
    // month token, then after it, decides; a run of one or two means a day number. Quotes are not
    // skipped, so "MMMM 'de' yyyy" uses the genitive names, as .NET does.
    private static bool IsUseGenitiveForm(string format, int index, int tokenLength)
    {
        int i;
        int repeat = 0;
        for (i = index - 1; i >= 0 && format[i] != 'd'; i--)
        {
        }

        if (i >= 0)
        {
            while (--i >= 0 && format[i] == 'd')
            {
                repeat++;
            }

            if (repeat <= 1)
            {
                return true;
            }
        }

        for (i = index + tokenLength; i < format.Length && format[i] != 'd'; i++)
        {
        }

        if (i < format.Length)
        {
            repeat = 0;
            while (++i < format.Length && format[i] == 'd')
            {
                repeat++;
            }

            if (repeat <= 1)
            {
                return true;
            }
        }

        return false;
    }
}
