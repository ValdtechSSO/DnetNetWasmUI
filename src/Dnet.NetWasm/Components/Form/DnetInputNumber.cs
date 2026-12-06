using System;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>
/// Native number input bound to <c>int</c>, <c>long</c>, <c>short</c>, <c>float</c>, <c>double</c>,
/// <c>decimal</c>, <c>uint</c>, <c>ushort</c> or <c>ulong</c> (or their nullable forms). Text is parsed and
/// formatted with the invariant culture, as the native input uses it. Port of <c>DnetInputNumber&lt;TValue&gt;</c>;
/// it commits on <c>change</c> by default, as in Dnet.Blazor. Shared behaviour in <see cref="DnetInputCore{TValue}"/>.
/// </summary>
public sealed partial class DnetInputNumber<TValue> : IDnetInput<TValue>
{
    private string? parsingErrorMessage;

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
    public Prop<bool> ImmediateResponse { get; set; } = false;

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

    bool IDnetInput<TValue>.EmptyIsDefault => default(TValue) is null;

    bool IDnetInput<TValue>.ChangeCommitsWhenImmediate => false;

    partial void OnInit()
    {
        EnsureSupported();
        core = new DnetInputCore<TValue>(this);
    }

    // Dnet.Blazor writes style and id after the caller's attributes, so they replace a caller's; the port writes the
    // id only when it is set (a caller id stays otherwise).
    private Content[] OwnAfter() =>
        string.IsNullOrEmpty(Id) ? [Style("margin-right:10px;")] : [Style("margin-right:10px;"), Html.Id(Id)];

    private static void EnsureSupported()
    {
        var t = typeof(TValue);
        if (t == typeof(int) || t == typeof(int?) || t == typeof(long) || t == typeof(long?) || t == typeof(short) || t == typeof(short?)
            || t == typeof(float) || t == typeof(float?) || t == typeof(double) || t == typeof(double?) || t == typeof(decimal) || t == typeof(decimal?)
            || t == typeof(uint) || t == typeof(uint?) || t == typeof(ushort) || t == typeof(ushort?) || t == typeof(ulong) || t == typeof(ulong?))
            return;
        throw new InvalidOperationException($"The type '{t}' is not a supported numeric type.");
    }

    bool IDnetInput<TValue>.TryParseValueFromString(DnetInputCore<TValue> core, string? value, out TValue result, out string? validationErrorMessage)
    {
        if (NumberText.TryParse(value, out result))
        {
            validationErrorMessage = null;
            return true;
        }

        var message = parsingErrorMessage ?? core.Localizer["Form.NumberParsingError"];
        validationErrorMessage = message.Replace("{0}", core.FieldDisplayName());
        return false;
    }

    string? IDnetInput<TValue>.FormatValueAsString(TValue value) => NumberText.Format(value);

    void IDnetInput<TValue>.OnNonImmediateInput(DnetInputCore<TValue> core, string? text)
    {
    }

    void IDnetInput<TValue>.OnTextAnnounced(DnetInputCore<TValue> core)
    {
    }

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
