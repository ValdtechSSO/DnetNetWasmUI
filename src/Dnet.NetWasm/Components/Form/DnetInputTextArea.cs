using System;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>
/// Multi-line text input with an optional character limit and counter. Port of <c>DnetInputTextArea</c>; shared
/// behaviour in <see cref="DnetInputCore{TValue}"/>.
/// </summary>
public sealed partial class DnetInputTextArea : IDnetInput<string>
{
    private DnetInputCore<string> core = null!;

    /// <summary>Controlled value (<c>@bind-Value</c>). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<string>? Value { get; set; }

    /// <summary>Initial value when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public string DefaultValue { get; set; } = default!;

    /// <summary>Raised once per change the user makes (never for values written from code).</summary>
    public Action<string>? ValueChanged { get; set; }

    /// <summary>The form field the input edits and validates; a user change marks it touched and starts its asynchronous checks.</summary>
    public Field<string>? Field { get; set; }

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

    /// <summary>Character limit (<c>maxlength</c>) and the counter's maximum.</summary>
    public int MaxCharacters { get; set; }

    /// <summary>Kept for compatibility; Dnet.Blazor 6.2.1 does not render it.</summary>
    public string? Label { get; set; }

    /// <summary>Kept for compatibility.</summary>
    public bool IsRequired { get; set; }

    bool IDnetInput<string>.EmptyIsDefault => false;

    bool IDnetInput<string>.ChangeCommitsWhenImmediate => true;

    partial void OnInit() => core = new DnetInputCore<string>(this);

    // Dnet.Blazor writes type="text" and maxlength="@MaxCharacters" on the textarea. Without MaxCharacters that
    // is maxlength="0", which stops the user typing at all (verified in the 6.2.1 sample, /InputText); the port
    // writes maxlength only for a positive limit (blockers.md, B-12).
    private Content[] MaxLength() =>
        MaxCharacters > 0 ? [Attr("maxlength", MaxCharacters.ToString(CultureInfo.InvariantCulture))] : [];

    void IDnetInput<string>.OnNonImmediateInput(DnetInputCore<string> core, string? text)
    {
        // Dnet.Blazor's OnInput: commits the text, cut to MaxCharacters (only for a positive limit, B-12).
        if (MaxCharacters > 0 && text is not null && text.Length > MaxCharacters) text = text.Substring(0, MaxCharacters);
        core.SetCurrentValueAsString(text);
        core.FormEvents?.RaiseCurrentValue(core.PeekText());
    }

    void IDnetInput<string>.OnTextAnnounced(DnetInputCore<string> core) =>
        core.FormEvents?.RaiseCharCountEvent(new Tuple<int, int>(core.PeekText()?.Length ?? 0, MaxCharacters));

    bool IDnetInput<string>.TryParseValueFromString(DnetInputCore<string> core, string? value, out string result, out string? validationErrorMessage)
    {
        result = value!;
        validationErrorMessage = null;
        return true;
    }

    string? IDnetInput<string>.FormatValueAsString(string value) => value;
}
