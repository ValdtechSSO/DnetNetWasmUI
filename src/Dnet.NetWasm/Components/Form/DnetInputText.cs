using System;
using System.Globalization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>Single-line text input. Port of <c>DnetInputText</c>; shared behaviour in <see cref="DnetInputCore{TValue}"/>.</summary>
public sealed partial class DnetInputText : IDnetInput<string>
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

    bool IDnetInput<string>.EmptyIsDefault => false;

    bool IDnetInput<string>.ChangeCommitsWhenImmediate => false;

    partial void OnInit() => core = new DnetInputCore<string>(this);

    bool IDnetInput<string>.TryParseValueFromString(DnetInputCore<string> core, string? value, out string result, out string? validationErrorMessage)
    {
        result = value!;
        validationErrorMessage = null;
        return true;
    }

    string? IDnetInput<string>.FormatValueAsString(string value) => value;

    void IDnetInput<string>.OnNonImmediateInput(DnetInputCore<string> core, string? text)
    {
    }

    void IDnetInput<string>.OnTextAnnounced(DnetInputCore<string> core)
    {
    }
}
