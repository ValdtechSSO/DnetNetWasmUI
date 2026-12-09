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

/// <summary>What a Dnet input gives <see cref="DnetInputCore{TValue}"/>: its public state and its parsing hooks.</summary>
internal interface IDnetInput<TValue>
{
    Signal<TValue>? Value { get; }

    TValue DefaultValue { get; }

    Action<TValue>? ValueChanged { get; }

    Field<TValue>? Field { get; }

    string? DisplayName { get; }

    Prop<bool> Disabled { get; }

    Prop<bool> ImmediateResponse { get; }

    int DebounceTime { get; }

    Action<string?>? OnStopTyping { get; }

    Action<bool>? OnClearInput { get; }

    /// <summary>Whether an empty text means <c>default</c> without parsing (nullable value types).</summary>
    bool EmptyIsDefault { get; }

    /// <summary>Whether <c>change</c> also commits in immediate mode (the text area does).</summary>
    bool ChangeCommitsWhenImmediate { get; }

    /// <summary>Parses the text the user entered.</summary>
    bool TryParseValueFromString(DnetInputCore<TValue> core, string? value, out TValue result, out string? validationErrorMessage);

    /// <summary>Formats a value as the input's text.</summary>
    string? FormatValueAsString(TValue value);

    /// <summary>Called for <c>input</c> events when not in immediate mode (the text area commits them too).</summary>
    void OnNonImmediateInput(DnetInputCore<TValue> core, string? text);

    /// <summary>Called after the field heard the current text (initially, after a pause, a change or a clear).</summary>
    void OnTextAnnounced(DnetInputCore<TValue> core);
}

/// <summary>
/// The shared behaviour of Dnet's text, text-area, number and date inputs (Dnet.Blazor's <c>DnetInputBase</c>
/// plus what the four inputs repeat): parsing with the rejected text kept, the field's validation classes and
/// <c>aria-invalid</c>, the debounced <c>OnStopTyping</c>, and the conversation with the surrounding
/// <see cref="DnetFormField"/> (label, clear button, error, disabled, asynchronous validation state).
/// </summary>
/// <remarks>
/// Each input's template renders its element and hands it <see cref="Attributes"/> and the handlers; a template
/// cannot inherit a base component, so the inputs compose this instead (ADR-0010). Create it in the input's
/// <c>OnInit</c>: it reads the surrounding field and registers its effects and cleanup there.
/// With a <see cref="Field{T}"/>, a change the user makes marks it touched (Dnet.Blazor's "modified") and starts
/// its asynchronous checks (<see cref="DnetFieldValidation"/>); values written from code do neither.
/// </remarks>
internal sealed class DnetInputCore<TValue>
{
    private readonly IDnetInput<TValue> input;
    private readonly Signal<TValue>? uncontrolled;
    private readonly Signal<bool> parsingFailed = new(false);
    private readonly Signal<string?> incomingText = new(null);
    private readonly FormFieldContext? formField;
    private readonly bool immediateAtBuild;
    private bool previousParsingFailed;
    private string? lastSeenText;
    private bool alive = true;
    private bool isFocused;
    private bool hasFocus;
    private CancellationTokenSource? debounce;

    internal DnetInputCore(IDnetInput<TValue> input)
    {
        this.input = input;
        if (input.Field is null && input.Value is null) uncontrolled = new Signal<TValue>(input.DefaultValue);
        var localizer = Localizer = DnetLocalization.Resolve();
        formField = Use(DnetFormField.Current);
        var events = FormEvents = formField?.Events;
        immediateAtBuild = input.ImmediateResponse.Value;
        lastSeenText = PeekText();

        // Initial announcements, as Dnet.Blazor's OnInitialized.
        if (events is not null)
        {
            if (!string.IsNullOrEmpty(lastSeenText))
            {
                hasFocus = true;
                events.RaiseFocus(true);
            }

            events.RaiseCurrentValue(lastSeenText);
            events.RaiseDisabledEvent(input.Disabled.Value);
            events.OnClearContent += Clear;
            input.OnTextAnnounced(this);
        }

        OnCleanup(() =>
        {
            alive = false;
            CancelDebounce();
            if (events is not null) events.OnClearContent -= Clear;
            if (previousParsingFailed) input.Field?.SetError(null);
        });

        // A value set from code (another input, a reset, an assistant filling the form) reaches the field
        // without an input event: its label, clear button and counter follow it too.
        new Effect(() =>
        {
            var text = input.FormatValueAsString(CurrentValue);
            if (string.Equals(text, lastSeenText, StringComparison.Ordinal)) return;
            lastSeenText = text;
            parsingFailed.Value = false;
            if (previousParsingFailed)
            {
                previousParsingFailed = false;
                input.Field?.SetError(null);
            }
            hasFocus = isFocused || !string.IsNullOrEmpty(text);
            events?.RaiseCurrentValue(text);
            events?.RaiseFocus(hasFocus);
            input.OnTextAnnounced(this);
        });

        // An existing parsing error follows the library's language (Dnet.Blazor re-parses on culture change),
        // without touching the value or the touched state.
        var cultureSeen = localizer.Culture;
        new Effect(() =>
        {
            var culture = localizer.Culture;
            if (ReferenceEquals(culture, cultureSeen)) return;
            cultureSeen = culture;
            if (!parsingFailed.Peek() || input.Field is not { } field) return;
            if (!input.TryParseValueFromString(this, incomingText.Peek(), out _, out var message)) field.SetError(message);
        });

        var disabledSeen = input.Disabled.Value;
        new Effect(() =>
        {
            var disabled = input.Disabled.Value;
            if (disabled == disabledSeen) return;
            disabledSeen = disabled;
            events?.RaiseDisabledEvent(disabled);
        });

        new Effect(() =>
        {
            if (!input.ImmediateResponse.Value) CancelDebounce();
        });

        if (input.Field is { } boundField && events is not null)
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
    }

    /// <summary>The app's localizer, resolved while building (parsing messages use it later, in handlers).</summary>
    internal DnetLocalizer Localizer { get; }

    /// <summary>The surrounding form field's channel, or <see langword="null"/>.</summary>
    internal IFormEventService? FormEvents { get; }

    /// <summary>The element's own class, written before the caller's (the date picker adds its own).</summary>
    internal string ElementClass { get; set; } = "mat-input-element";

    /// <summary>Whether <see cref="Attributes"/> writes <c>aria-invalid</c>/<c>aria-busy</c> (the range picker's group does not).</summary>
    internal bool WritesAriaState { get; set; } = true;

    /// <summary>The current value. Tracked.</summary>
    internal TValue CurrentValue => input.Field is { } bound ? bound.Value : (input.Value ?? uncontrolled!).Value;

    /// <summary>The input's text: the rejected text after a parsing failure, otherwise the formatted value. Tracked.</summary>
    internal string? CurrentValueAsString => parsingFailed.Value ? incomingText.Value : input.FormatValueAsString(CurrentValue);

    /// <summary>The element's <c>value</c>. Tracked.</summary>
    internal string Text() => CurrentValueAsString ?? string.Empty;

    private TValue Peek() => input.Field is { } bound ? bound.Peek() : (input.Value ?? uncontrolled!).Peek();

    /// <summary>The current value without registering a dependency.</summary>
    internal TValue PeekValue() => Peek();

    /// <summary>The text without registering a dependency.</summary>
    internal string? PeekText() => parsingFailed.Peek() ? incomingText.Peek() : input.FormatValueAsString(Peek());

    /// <summary>The name a parsing error gives the field.</summary>
    internal string FieldDisplayName() => input.DisplayName ?? formField?.Label() ?? string.Empty;

    /// <summary>
    /// The element's attributes up to the caller's: <c>aria-invalid</c> and <c>aria-busy</c> with a field,
    /// <see cref="ElementClass"/>, the caller's attributes, the field's validation classes, then
    /// <paramref name="ownAfter"/>, which replace the caller's (Dnet.Blazor writes them after <c>@attributes</c>).
    /// </summary>
    internal Content[] Attributes(Content[] caller, params Content[] ownAfter)
    {
        var own = new List<Content>();
        if (WritesAriaState && input.Field is { } f)
        {
            own.Add(Attr("aria-invalid", () => f.ShowError ? "true" : null));
            own.Add(Attr("aria-busy", () => DnetFieldValidation.IsValidationPending(f) ? "true" : null));
        }

        var classes = new Content[caller.Length + 2];
        classes[0] = Class(ElementClass);
        Array.Copy(caller, 0, classes, 1, caller.Length);
        classes[classes.Length - 1] = Class(() => FieldCssClass());
        var after = new Content[ownAfter.Length + 1];
        after[0] = Splat(classes);
        Array.Copy(ownAfter, 0, after, 1, ownAfter.Length);
        own.Add(Spread(after));

        // Dnet.Blazor stops keyup in immediate mode (@onkeyup:stopPropagation/preventDefault).
        if (immediateAtBuild) own.Add(On("keyup", _ => { }, ListenerFlags.StopPropagation | ListenerFlags.PreventDefault));
        return own.ToArray();
    }

    /// <summary>Sets the value as the user did (Dnet.Blazor's <c>CurrentValue</c> setter).</summary>
    internal bool SetCurrentValue(TValue value)
    {
        if (EqualityComparer<TValue>.Default.Equals(value, Peek())) return false;
        lastSeenText = input.FormatValueAsString(value);
        if (input.Field is { } field) field.Value = value;
        else if (input.Value is not null) input.Value.Value = value;
        else uncontrolled!.Value = value;
        input.ValueChanged?.Invoke(value);
        NotifyFieldChanged();
        return true;
    }

    /// <summary>
    /// Sets a value the component produced for the user (a day chosen in a calendar): it replaces a rejected text and
    /// its error, without parsing (Dnet.Blazor's <c>CurrentValue</c> setter).
    /// </summary>
    internal void SetCurrentValueFromComponent(TValue value)
    {
        Scheduler.Batch(() =>
        {
            parsingFailed.Value = false;
            if (previousParsingFailed) input.Field?.SetError(null);
            previousParsingFailed = false;
            SetCurrentValue(value);
        });
    }

    /// <summary>Parses and sets the text as the user entered it (Dnet.Blazor's <c>CurrentValueAsString</c> setter).</summary>
    internal void SetCurrentValueAsString(string? text)
    {
        Scheduler.Batch(() =>
        {
            incomingText.Value = text;
            if (previousParsingFailed) input.Field?.SetError(null);
            bool failed;
            if (input.EmptyIsDefault && string.IsNullOrEmpty(text))
            {
                failed = false;
                parsingFailed.Value = false;
                SetCurrentValue(default!);
            }
            else if (input.TryParseValueFromString(this, text, out var parsed, out var message))
            {
                failed = false;
                parsingFailed.Value = false;
                SetCurrentValue(parsed);
            }
            else
            {
                failed = true;
                parsingFailed.Value = true;
                if (input.Field is { } field)
                {
                    field.SetError(message);
                    field.MarkTouched();
                }
            }

            previousParsingFailed = failed;
        });
    }

    /// <summary>The element's <c>input</c> handler.</summary>
    internal void Input(DomEvent e)
    {
        if (input.ImmediateResponse.Value)
        {
            SetCurrentValueAsString(e.Value);
            Debounce();
        }
        else
        {
            input.OnNonImmediateInput(this, e.Value);
        }
    }

    /// <summary>The element's <c>change</c> handler.</summary>
    internal void Change(DomEvent e)
    {
        if (!input.ImmediateResponse.Value || input.ChangeCommitsWhenImmediate) Commit(e.Value);
    }

    /// <summary>The element's <c>focus</c> handler.</summary>
    internal void Focus()
    {
        isFocused = true;
        hasFocus = true;
        FormEvents?.RaiseFocus(true);
    }

    /// <summary>The element's <c>blur</c> handler.</summary>
    internal void Blur()
    {
        isFocused = false;
        if (string.IsNullOrEmpty(PeekText()))
        {
            hasFocus = false;
            FormEvents?.RaiseFocus(false);
        }
    }

    private void NotifyFieldChanged()
    {
        if (input.Field is not { } field) return;
        field.MarkTouched();
        DnetFieldValidation.NotifyFieldChanged(field);
    }

    // Dnet.Blazor's FieldCssClass: modified/valid/invalid, only inside a form (an EditContext there, a Field here).
    private string? FieldCssClass()
    {
        if (input.Field is not { } field) return null;
        var valid = !field.ShowError;
        return field.Touched ? (valid ? "modified valid" : "modified invalid") : (valid ? "valid" : "invalid");
    }

    private void CancelDebounce()
    {
        debounce?.Cancel();
        debounce = null;
    }

    private async void Debounce()
    {
        CancelDebounce();
        var pending = debounce = new CancellationTokenSource();
        try
        {
            try
            {
                await Task.Delay(Math.Max(0, input.DebounceTime), pending.Token);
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
                FormEvents?.RaiseCurrentValue(text);
                input.OnTextAnnounced(this);
                input.OnStopTyping?.Invoke(text);
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
        finally
        {
            if (ReferenceEquals(debounce, pending)) debounce = null;
            pending.Dispose();
        }
    }

    private void Commit(string? text)
    {
        SetCurrentValueAsString(text);
        FormEvents?.RaiseCurrentValue(PeekText());
        input.OnTextAnnounced(this);
    }

    private void Clear()
    {
        CancelDebounce();
        Scheduler.Batch(() =>
        {
            parsingFailed.Value = false;
            if (previousParsingFailed) input.Field?.SetError(null);
            previousParsingFailed = false;
            if (!SetCurrentValue(default!)) NotifyFieldChanged();
            lastSeenText = PeekText();
            FormEvents?.RaiseCurrentValue(lastSeenText);
            input.OnTextAnnounced(this);
            input.OnClearInput?.Invoke(true);
        });
    }
}
