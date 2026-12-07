using System;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>
/// Native date, date-time, month or time input bound to <c>DateTime</c> or <c>DateTimeOffset</c> (or their
/// nullable forms). Port of <c>DnetInputDate&lt;TValue&gt;</c>; <c>DateOnly</c>/<c>TimeOnly</c> need a .NET 6+
/// target and are not available from this netstandard2.1 library yet. Shared behaviour in <see cref="DnetInputCore{TValue}"/>.
/// </summary>
public sealed partial class DnetInputDate<TValue> : IDnetInput<TValue>
{
    private DnetInputCore<TValue> core = null!;

    /// <summary>Controlled value (<c>@bind-Value</c>). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<TValue>? Value { get; set; }

    /// <summary>Initial value when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public TValue DefaultValue { get; set; } = default!;

    /// <summary>Raised once per change the user makes (never for values written from code).</summary>
    public Action<TValue>? ValueChanged { get; set; }

    /// <summary>The form field the input edits and validates; a user change marks it touched and starts its asynchronous checks.</summary>
    public Field<TValue>? Field { get; set; }

    /// <summary>The name parsing errors use. Defaults to the surrounding <see cref="DnetFormField"/>'s label.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Disables the input.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Updates the value on every keystroke (<c>input</c>) instead of on <c>change</c>.</summary>
    public Prop<bool> ImmediateResponse { get; set; } = true;

    /// <summary>Pause after typing before <see cref="OnStopTyping"/> runs (immediate mode).</summary>
    public int DebounceTime { get; set; } = 300;

    /// <summary>Placeholder text.</summary>
    public Prop<string?> PlaceHolder { get; set; } = (string?)null;

    /// <summary>Raised with the text after the user stops typing for <see cref="DebounceTime"/> (immediate mode).</summary>
    public Action<string?>? OnStopTyping { get; set; }

    /// <summary>Raised when the surrounding field's clear button empties the input.</summary>
    public Action<bool>? OnClearInput { get; set; }

    /// <summary>The native element once built (Dnet.Blazor's public <c>__inputReference</c>).</summary>
    public Element? InputElement => inputElement;

    /// <summary>Moves the focus to the input.</summary>
    public void Focus() => InputElement?.Focus();

    /// <summary>The native input type and text format.</summary>
    public Prop<InputDateType> Type { get; set; } = InputDateType.Date;

    /// <summary>The parsing error; <c>{0}</c> is the field's name. Empty uses the localized text for <see cref="Type"/>.</summary>
    public string ParsingErrorMessage { get; set; } = string.Empty;

    /// <summary>Kept for compatibility.</summary>
    public bool IsRequired { get; set; }

    bool IDnetInput<TValue>.EmptyIsDefault => default(TValue) is null;

    bool IDnetInput<TValue>.ChangeCommitsWhenImmediate => false;

    partial void OnInit()
    {
        var t = typeof(TValue);
        if (t != typeof(DateTime) && t != typeof(DateTime?) && t != typeof(DateTimeOffset) && t != typeof(DateTimeOffset?))
            throw new InvalidOperationException($"The type '{t}' is not a supported date type.");
        core = new DnetInputCore<TValue>(this);
    }

    private (string Type, string Format) Kind() => Type.Value switch
    {
        InputDateType.Date => ("date", "yyyy-MM-dd"),
        InputDateType.DateTimeLocal => ("datetime-local", "yyyy-MM-ddTHH:mm:ss"),
        InputDateType.Month => ("month", "yyyy-MM"),
        InputDateType.Time => ("time", "HH:mm:ss"),
        _ => throw new InvalidOperationException($"Unsupported {nameof(InputDateType)} '{Type.Value}'."),
    };

    string? IDnetInput<TValue>.FormatValueAsString(TValue value) => value switch
    {
        DateTime d => d.ToString(Kind().Format, CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString(Kind().Format, CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    bool IDnetInput<TValue>.TryParseValueFromString(DnetInputCore<TValue> core, string? value, out TValue result, out string? validationErrorMessage)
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
        var message = !string.IsNullOrEmpty(ParsingErrorMessage) ? ParsingErrorMessage : core.Localizer[key];
        validationErrorMessage = message.Replace("{0}", core.FieldDisplayName());
        return false;
    }

    void IDnetInput<TValue>.OnNonImmediateInput(DnetInputCore<TValue> core, string? text)
    {
    }

    void IDnetInput<TValue>.OnTextAnnounced(DnetInputCore<TValue> core)
    {
    }
}
