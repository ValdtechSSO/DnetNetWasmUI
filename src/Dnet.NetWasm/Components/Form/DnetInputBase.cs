using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>
/// The shared behaviour of Dnet's text, text-area, number and date inputs (Dnet.Blazor's <c>DnetInputBase</c>
/// plus what the four inputs repeat): parsing with the rejected text kept, the field's validation classes and
/// <c>aria-invalid</c>, the debounced <c>OnStopTyping</c>, and the conversation with the surrounding
/// <see cref="DnetFormField"/> (label, clear button, error, disabled, asynchronous validation state).
/// </summary>
/// <remarks>
/// Bind it to a NetWasm.UI <see cref="Field{T}"/> (<see cref="Field"/>) for form validation, or use
/// <see cref="Value"/>/<see cref="DefaultValue"/>/<see cref="ValueChanged"/> on its own. With a field, a change
/// the user makes marks it touched — Dnet.Blazor's "modified" — and starts its asynchronous checks
/// (<see cref="DnetFieldValidation"/>); values written from code do neither, as in Dnet.Blazor.
/// </remarks>
public abstract class DnetInputBase<TValue> : Component
{
    private Signal<TValue>? uncontrolled;

    /// <summary>Controlled value (<c>@bind-Value</c>). Ignored when <see cref="Field"/> is set.</summary>
    public Signal<TValue>? Value { get; set; }

    /// <summary>Initial value when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
    public TValue DefaultValue { get; set; } = default!;

    /// <summary>Raised once per change the user makes (never for values written from code).</summary>
    public Action<TValue>? ValueChanged { get; set; }

    /// <summary>The form field the input edits and validates.</summary>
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

    /// <summary>The surrounding form field's channel, or <see langword="null"/>.</summary>
    protected IFormEventService? FormEvents { get; private set; }

    /// <summary>The native input once built (Dnet.Blazor's public <c>__inputReference</c>).</summary>
    public Element? InputElement { get; private set; }

    /// <summary>Moves the focus to the input.</summary>
    public void Focus() => InputElement?.Focus();

    /// <summary>The app's localizer, resolved while building (parsing messages use it later, in handlers).</summary>
    protected DnetLocalizer Localizer { get; private set; } = DnetLocalizer.SpanishFallback;

    /// <summary>The element's tag.</summary>
    protected virtual string Tag => "input";

    /// <summary>Attributes the component writes after the caller's (they win, as in Dnet.Blazor's markup).</summary>
    protected abstract Content[] ControlAttributes();

    /// <summary>Parses the text the user entered.</summary>
    protected abstract bool TryParseValueFromString(string? value, out TValue result, out string? validationErrorMessage);

    /// <summary>Formats a value as the input's text.</summary>
    protected virtual string? FormatValueAsString(TValue value) => value?.ToString();

    /// <summary>Whether an empty text means <c>default</c> without parsing (nullable value types).</summary>
    protected virtual bool EmptyIsDefault => false;

    /// <summary>Whether <c>change</c> also commits in immediate mode (the text area does).</summary>
    protected virtual bool ChangeCommitsWhenImmediate => false;

    /// <summary>Called for <c>input</c> events when not in immediate mode (the text area commits them too).</summary>
    protected virtual void OnNonImmediateInput(string? text)
    {
    }

    /// <summary>Called after the field heard the current text (initially, after a pause, a change or a clear).</summary>
    protected virtual void OnTextAnnounced()
    {
    }

    /// <summary>The current value. Tracked.</summary>
    protected TValue CurrentValue => Field is { } bound ? bound.Value : (Value ?? uncontrolled!).Value;

    /// <summary>The input's text: the rejected text after a parsing failure, otherwise the formatted value. Tracked.</summary>
    protected string? CurrentValueAsString => parsingFailed.Value ? incomingText.Value : FormatValueAsString(CurrentValue);

    private readonly Signal<bool> parsingFailed = new(false);
    private readonly Signal<string?> incomingText = new(null);
    private bool previousParsingFailed;
    private string? lastSeenText;

    private TValue Peek() => Field is { } bound ? bound.Peek() : (Value ?? uncontrolled!).Peek();

    /// <summary>The text without registering a dependency.</summary>
    protected string? PeekText() => parsingFailed.Peek() ? incomingText.Peek() : FormatValueAsString(Peek());

    /// <summary>Sets the value as the user did (Dnet.Blazor's <c>CurrentValue</c> setter).</summary>
    protected void SetCurrentValue(TValue value)
    {
        if (EqualityComparer<TValue>.Default.Equals(value, Peek())) return;
        lastSeenText = FormatValueAsString(value);
        if (Field is { } field) field.Value = value;
        else if (Value is not null) Value.Value = value;
        else uncontrolled!.Value = value;
        ValueChanged?.Invoke(value);
        NotifyFieldChanged();
    }

    /// <summary>Parses and sets the text as the user entered it (Dnet.Blazor's <c>CurrentValueAsString</c> setter).</summary>
    protected void SetCurrentValueAsString(string? text)
    {
        Scheduler.Batch(() =>
        {
            incomingText.Value = text;
            if (previousParsingFailed) Field?.SetError(null);
            bool failed;
            if (EmptyIsDefault && string.IsNullOrEmpty(text))
            {
                failed = false;
                parsingFailed.Value = false;
                SetCurrentValue(default!);
            }
            else if (TryParseValueFromString(text, out var parsed, out var message))
            {
                failed = false;
                parsingFailed.Value = false;
                SetCurrentValue(parsed);
            }
            else
            {
                failed = true;
                parsingFailed.Value = true;
                if (Field is { } field)
                {
                    field.SetError(message);
                    field.MarkTouched();
                }
            }

            previousParsingFailed = failed;
        });
    }

    /// <summary>The name a parsing error gives the field.</summary>
    protected string FieldDisplayName() => DisplayName ?? formField?.Label() ?? string.Empty;

    private FormFieldContext? formField;

    private void NotifyFieldChanged()
    {
        if (Field is not { } field) return;
        field.MarkTouched();
        DnetFieldValidation.NotifyFieldChanged(field);
    }

    // Dnet.Blazor's FieldCssClass: modified/valid/invalid, only inside a form (an EditContext there, a Field here).
    private string? FieldCssClass()
    {
        if (Field is not { } field) return null;
        var valid = !field.ShowError;
        return field.Touched ? (valid ? "modified valid" : "modified invalid") : (valid ? "valid" : "invalid");
    }

    /// <inheritdoc />
    protected sealed override Node Build()
    {
        if (Field is null && Value is null) uncontrolled = new Signal<TValue>(DefaultValue);
        var localizer = Localizer = DnetLocalization.Resolve();
        formField = Use(DnetFormField.Current);
        var events = FormEvents = formField?.Events;
        var alive = true;
        var isFocused = false;
        var hasFocus = false;
        CancellationTokenSource? debounce = null;
        lastSeenText = PeekText();

        void CancelDebounce()
        {
            debounce?.Cancel();
            debounce = null;
        }

        async void Debounce()
        {
            CancelDebounce();
            var pending = debounce = new CancellationTokenSource();
            try
            {
                await Task.Delay(Math.Max(0, DebounceTime), pending.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (!alive || !ReferenceEquals(debounce, pending)) return;
            debounce = null;
            Scheduler.Batch(() =>
            {
                var text = PeekText();
                events?.RaiseCurrentValue(text);
                OnTextAnnounced();
                OnStopTyping?.Invoke(text);
            });
        }

        void Commit(string? text)
        {
            SetCurrentValueAsString(text);
            events?.RaiseCurrentValue(PeekText());
            OnTextAnnounced();
        }

        void Clear()
        {
            CancelDebounce();
            Scheduler.Batch(() =>
            {
                parsingFailed.Value = false;
                if (previousParsingFailed) Field?.SetError(null);
                previousParsingFailed = false;
                SetCurrentValue(default!);
                NotifyFieldChanged();
                lastSeenText = PeekText();
                events?.RaiseCurrentValue(lastSeenText);
                OnTextAnnounced();
                OnClearInput?.Invoke(true);
            });
        }

        // Initial announcements, as Dnet.Blazor's OnInitialized.
        if (events is not null)
        {
            if (!string.IsNullOrEmpty(lastSeenText))
            {
                hasFocus = true;
                events.RaiseFocus(true);
            }

            events.RaiseCurrentValue(lastSeenText);
            events.RaiseDisabledEvent(Disabled.Value);
            events.OnClearContent += Clear;
            OnTextAnnounced();
        }

        OnCleanup(() =>
        {
            alive = false;
            CancelDebounce();
            if (events is not null) events.OnClearContent -= Clear;
            if (previousParsingFailed) Field?.SetError(null);
        });

        // A value set from code (another input, a reset, an assistant filling the form) reaches the field
        // without an input event: its label, clear button and counter follow it too.
        new Effect(() =>
        {
            var text = FormatValueAsString(CurrentValue);
            if (string.Equals(text, lastSeenText, StringComparison.Ordinal)) return;
            lastSeenText = text;
            parsingFailed.Value = false;
            hasFocus = isFocused || !string.IsNullOrEmpty(text);
            events?.RaiseCurrentValue(text);
            events?.RaiseFocus(hasFocus);
            OnTextAnnounced();
        });

        // An existing parsing error follows the library's language (Dnet.Blazor re-parses on culture change),
        // without touching the value or the touched state.
        var cultureSeen = localizer.Culture;
        new Effect(() =>
        {
            var culture = localizer.Culture;
            if (ReferenceEquals(culture, cultureSeen)) return;
            cultureSeen = culture;
            if (!parsingFailed.Peek() || Field is not { } field) return;
            if (!TryParseValueFromString(incomingText.Peek(), out _, out var message)) field.SetError(message);
        });

        var disabledSeen = Disabled.Value;
        new Effect(() =>
        {
            var disabled = Disabled.Value;
            if (disabled == disabledSeen) return;
            disabledSeen = disabled;
            events?.RaiseDisabledEvent(disabled);
        });

        new Effect(() =>
        {
            if (!ImmediateResponse.Value) CancelDebounce();
        });

        if (Field is { } boundField && events is not null)
        {
            // The field shows an error once the user changed the value (Dnet.Blazor: messages && IsModified).
            new Effect(() => events.RaiseError(boundField.Error is not null && boundField.Touched));
            var reported = FieldValidationState.None;
            new Effect(() =>
            {
                var state = DnetFieldValidation.GetState(boundField);
                if (state == reported) return;
                reported = state;
                events.RaiseValidationState(state);
            });
        }

        var own = new List<Content>();
        if (Field is { } f)
        {
            own.Add(Attr("aria-invalid", () => f.ShowError ? "true" : null));
            own.Add(Attr("aria-busy", () => DnetFieldValidation.IsValidationPending(f) ? "true" : null));
        }

        own.Add(Class("mat-input-element"));
        own.AddRange(Attributes);
        own.Add(Class(() => FieldCssClass()));

        return InputElement = El(Tag,
            Splat(own.ToArray()),
            Html.Value(() => CurrentValueAsString ?? string.Empty),
            Attr("placeholder", () => PlaceHolder.Value),
            Html.Disabled(() => Disabled.Value),
            Spread(ControlAttributes()),
            Html.OnInput(e =>
            {
                if (ImmediateResponse.Value)
                {
                    SetCurrentValueAsString(e.Value);
                    Debounce();
                }
                else
                {
                    OnNonImmediateInput(e.Value);
                }
            }),
            Html.OnChange(e =>
            {
                if (!ImmediateResponse.Value || ChangeCommitsWhenImmediate) Commit(e.Value);
            }),
            // Dnet.Blazor stops keyup in immediate mode (@onkeyup:stopPropagation/preventDefault).
            ImmediateResponse.Value ? On("keyup", _ => { }, ListenerFlags.StopPropagation | ListenerFlags.PreventDefault) : Spread(),
            On("focus", () =>
            {
                isFocused = true;
                hasFocus = true;
                events?.RaiseFocus(true);
            }),
            On("blur", () =>
            {
                isFocused = false;
                if (string.IsNullOrEmpty(PeekText()))
                {
                    hasFocus = false;
                    events?.RaiseFocus(false);
                }
            }));
    }
}
