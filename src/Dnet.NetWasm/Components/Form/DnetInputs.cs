using System;
using System.Globalization;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>Single-line text input. Port of <c>DnetInputText</c>.</summary>
public sealed class DnetInputText : DnetInputBase<string>
{
    /// <inheritdoc />
    protected override Content[] ControlAttributes() => [Type("text")];

    /// <inheritdoc />
    protected override bool TryParseValueFromString(string? value, out string result, out string? validationErrorMessage)
    {
        result = value!;
        validationErrorMessage = null;
        return true;
    }
}

/// <summary>
/// Multi-line text input with an optional character limit and counter. Port of <c>DnetInputTextArea</c>.
/// </summary>
public sealed class DnetInputTextArea : DnetInputBase<string>
{
    /// <summary>Character limit (<c>maxlength</c>) and the counter's maximum.</summary>
    public int MaxCharacters { get; set; }

    /// <summary>Kept for compatibility; Dnet.Blazor 6.2.1 does not render it.</summary>
    public string? Label { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public bool IsRequired { get; set; }

    /// <inheritdoc />
    protected override string Tag => "textarea";

    /// <inheritdoc />
    protected override bool ChangeCommitsWhenImmediate => true;

    // Dnet.Blazor writes type="text" and maxlength="@MaxCharacters" on the textarea. Without MaxCharacters that
    // is maxlength="0", which stops the user typing at all (verified in the 6.2.1 sample, /InputText); the port
    // writes maxlength only for a positive limit (blockers.md, B-12).
    /// <inheritdoc />
    protected override Content[] ControlAttributes() =>
        MaxCharacters > 0
            ? [Type("text"), Attr("maxlength", MaxCharacters.ToString(CultureInfo.InvariantCulture))]
            : [Type("text")];

    /// <inheritdoc />
    protected override void OnNonImmediateInput(string? text)
    {
        // Dnet.Blazor's OnInput: commits the text, cut to MaxCharacters (only for a positive limit, B-12).
        if (MaxCharacters > 0 && text is not null && text.Length > MaxCharacters) text = text.Substring(0, MaxCharacters);
        SetCurrentValueAsString(text);
        FormEvents?.RaiseCurrentValue(PeekText());
    }

    /// <inheritdoc />
    protected override void OnTextAnnounced() =>
        FormEvents?.RaiseCharCountEvent(new Tuple<int, int>(PeekText()?.Length ?? 0, MaxCharacters));

    /// <inheritdoc />
    protected override bool TryParseValueFromString(string? value, out string result, out string? validationErrorMessage)
    {
        result = value!;
        validationErrorMessage = null;
        return true;
    }
}

/// <summary>
/// Native number input bound to <c>int</c>, <c>long</c>, <c>short</c>, <c>float</c>, <c>double</c>,
/// <c>decimal</c>, <c>uint</c>, <c>ushort</c> or <c>ulong</c> (or their nullable forms). Text is parsed and
/// formatted with the invariant culture, as the native input uses it. Port of <c>DnetInputNumber&lt;TValue&gt;</c>.
/// </summary>
public sealed class DnetInputNumber<TValue> : DnetInputBase<TValue>
{
    private string? parsingErrorMessage;

    /// <summary>Creates the input; it commits on <c>change</c> by default, as in Dnet.Blazor.</summary>
    public DnetInputNumber() => ImmediateResponse = false;

    /// <summary>The parsing error; <c>{0}</c> is the field's name. Defaults to the localized text.</summary>
    public string ParsingErrorMessage
    {
        get => parsingErrorMessage ?? "The {0} field must be a number.";
        set => parsingErrorMessage = value;
    }

    /// <summary>The <c>id</c> attribute (rendered only when set; use it or a caller <c>id</c>).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The <c>min</c> attribute.</summary>
    public Prop<string> Min { get; set; } = string.Empty;

    /// <summary>The <c>max</c> attribute.</summary>
    public Prop<string> Max { get; set; } = string.Empty;

    /// <summary>The <c>step</c> attribute.</summary>
    public Prop<string> Step { get; set; } = "any";

    /// <summary>Kept for compatibility.</summary>
    public bool IsRequired { get; set; }

    /// <inheritdoc />
    protected override bool EmptyIsDefault => default(TValue) is null;

    /// <inheritdoc />
    protected override Content[] ControlAttributes()
    {
        EnsureSupported();
        return
        [
            Type("number"),
            Style("margin-right:10px;"),
            Attr("min", () => Min.Value),
            Attr("max", () => Max.Value),
            Attr("step", () => Step.Value),
            string.IsNullOrEmpty(Id) ? Spread() : Html.Id(Id),
        ];
    }

    private static void EnsureSupported()
    {
        var t = typeof(TValue);
        if (t == typeof(int) || t == typeof(int?) || t == typeof(long) || t == typeof(long?) || t == typeof(short) || t == typeof(short?)
            || t == typeof(float) || t == typeof(float?) || t == typeof(double) || t == typeof(double?) || t == typeof(decimal) || t == typeof(decimal?)
            || t == typeof(uint) || t == typeof(uint?) || t == typeof(ushort) || t == typeof(ushort?) || t == typeof(ulong) || t == typeof(ulong?))
            return;
        throw new InvalidOperationException($"The type '{t}' is not a supported numeric type.");
    }

    /// <inheritdoc />
    protected override bool TryParseValueFromString(string? value, out TValue result, out string? validationErrorMessage)
    {
        if (NumberText.TryParse(value, out result))
        {
            validationErrorMessage = null;
            return true;
        }

        var message = parsingErrorMessage ?? Localizer["Form.NumberParsingError"];
        validationErrorMessage = message.Replace("{0}", FieldDisplayName());
        return false;
    }

    /// <inheritdoc />
    protected override string? FormatValueAsString(TValue value) => NumberText.Format(value);

    // Explicit per-type parsing and formatting (no reflection, no BindConverter): NumberStyles.Number and the
    // invariant culture, as BindConverter does for the native input.
    private static class NumberText
    {
        private const NumberStyles Styles = NumberStyles.Number;

        internal static bool TryParse(string? text, out TValue result)
        {
            result = default!;
            var c = CultureInfo.InvariantCulture;
            var t = typeof(TValue);
            object? parsed = null;
            if (t == typeof(int) || t == typeof(int?)) { if (int.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(long) || t == typeof(long?)) { if (long.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(short) || t == typeof(short?)) { if (short.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(float) || t == typeof(float?)) { if (float.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(double) || t == typeof(double?)) { if (double.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(decimal) || t == typeof(decimal?)) { if (decimal.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(uint) || t == typeof(uint?)) { if (uint.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(ushort) || t == typeof(ushort?)) { if (ushort.TryParse(text, Styles, c, out var v)) parsed = v; }
            else if (t == typeof(ulong) || t == typeof(ulong?)) { if (ulong.TryParse(text, Styles, c, out var v)) parsed = v; }
            if (parsed is null) return false;
            result = (TValue)parsed;
            return true;
        }

        internal static string? Format(TValue value)
        {
            var c = CultureInfo.InvariantCulture;
            return value switch
            {
                null => null,
                int v => v.ToString(c),
                long v => v.ToString(c),
                short v => v.ToString(c),
                float v => v.ToString(c),
                double v => v.ToString(c),
                decimal v => v.ToString(c),
                uint v => v.ToString(c),
                ushort v => v.ToString(c),
                ulong v => v.ToString(c),
                _ => throw new InvalidOperationException($"Unsupported type {value.GetType()}"),
            };
        }
    }
}

/// <summary>
/// Native date, date-time, month or time input bound to <c>DateTime</c> or <c>DateTimeOffset</c> (or their
/// nullable forms). Port of <c>DnetInputDate&lt;TValue&gt;</c>; <c>DateOnly</c>/<c>TimeOnly</c> need a .NET 6+
/// target and are not available from this netstandard2.1 library yet.
/// </summary>
public sealed class DnetInputDate<TValue> : DnetInputBase<TValue>
{
    /// <summary>The native input type and text format.</summary>
    public Prop<InputDateType> Type { get; set; } = InputDateType.Date;

    /// <summary>The parsing error; <c>{0}</c> is the field's name. Empty uses the localized text for <see cref="Type"/>.</summary>
    public string ParsingErrorMessage { get; set; } = string.Empty;

    /// <summary>Kept for compatibility.</summary>
    public bool IsRequired { get; set; }

    /// <inheritdoc />
    protected override bool EmptyIsDefault => default(TValue) is null;

    private (string Type, string Format) Kind() => Type.Value switch
    {
        InputDateType.Date => ("date", "yyyy-MM-dd"),
        InputDateType.DateTimeLocal => ("datetime-local", "yyyy-MM-ddTHH:mm:ss"),
        InputDateType.Month => ("month", "yyyy-MM"),
        InputDateType.Time => ("time", "HH:mm:ss"),
        _ => throw new InvalidOperationException($"Unsupported {nameof(InputDateType)} '{Type.Value}'."),
    };

    /// <inheritdoc />
    protected override Content[] ControlAttributes()
    {
        var t = typeof(TValue);
        if (t != typeof(DateTime) && t != typeof(DateTime?) && t != typeof(DateTimeOffset) && t != typeof(DateTimeOffset?))
            throw new InvalidOperationException($"The type '{t}' is not a supported date type.");
        return [Attr("type", () => Kind().Type)];
    }

    /// <inheritdoc />
    protected override string? FormatValueAsString(TValue value) => value switch
    {
        DateTime d => d.ToString(Kind().Format, CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString(Kind().Format, CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    /// <inheritdoc />
    protected override bool TryParseValueFromString(string? value, out TValue result, out string? validationErrorMessage)
    {
        result = default!;
        var t = typeof(TValue);
        if (t == typeof(DateTime) || t == typeof(DateTime?))
        {
            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                result = (TValue)(object)d;
                validationErrorMessage = null;
                return true;
            }
        }
        else if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var o))
        {
            result = (TValue)(object)o;
            validationErrorMessage = null;
            return true;
        }

        var key = Type.Value switch
        {
            InputDateType.Date => "Form.DateParsingError",
            InputDateType.DateTimeLocal => "Form.DateTimeParsingError",
            InputDateType.Month => "Form.MonthParsingError",
            InputDateType.Time => "Form.TimeParsingError",
            _ => throw new InvalidOperationException($"Unsupported {nameof(InputDateType)} '{Type.Value}'."),
        };
        var message = !string.IsNullOrEmpty(ParsingErrorMessage) ? ParsingErrorMessage : Localizer[key];
        validationErrorMessage = message.Replace("{0}", FieldDisplayName());
        return false;
    }
}

/// <summary>A read-only property row: name and value. Port of <c>PropertyDisplay</c>.</summary>
public sealed class PropertyDisplay : Component
{
    /// <summary>The property name.</summary>
    public Prop<string?> Property { get; set; } = (string?)null;

    /// <summary>The value.</summary>
    public Slot? ChildContent { get; set; }

    /// <inheritdoc />
    protected override Node Build() =>
        Div(Class("dnet-property-form-group"),
            Span(Class("dnet-property-name"), Text(() => Property.Value ?? string.Empty)),
            Span(Class("dnet-property-value"), ChildContent is null ? Spread() : ChildContent));
}
