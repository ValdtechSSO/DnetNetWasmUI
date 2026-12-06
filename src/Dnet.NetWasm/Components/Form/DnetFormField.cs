using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Form;

/// <summary>What a form field gives the input inside it.</summary>
internal sealed class FormFieldContext
{
    internal FormFieldContext(IFormEventService events, Func<string?> label)
    {
        Events = events;
        Label = label;
    }

    internal IFormEventService Events { get; }

    /// <summary>The field's label: the name a parsing error uses when the input has no <c>DisplayName</c>.</summary>
    internal Func<string?> Label { get; }

    /// <summary>
    /// The control container, which selection panels anchor to (Dnet.Blazor's cascaded <c>FormField</c> reference).
    /// Set once the field has built it; read it from handlers.
    /// </summary>
    internal Element? ControlContainer { get; set; }
}

/// <summary>
/// The labelled frame around a Dnet input: floating label, required mark, prefix and suffix, clear button,
/// hint or error, asynchronous validation status and character counter. Port of <c>DnetFormField</c>; the input
/// inside reports to it through an <see cref="IFormEventService"/> the field provides to its content.
/// </summary>
public sealed class DnetFormField : Component
{
    internal static readonly Context<FormFieldContext?> Current = new("DnetFormField", null);

    /// <summary>Field background appearance. Fill is the default; Standard and Legacy use a transparent background.</summary>
    public Prop<FormAppearance> Appearance { get; set; } = FormAppearance.Fill;

    /// <summary>The input.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Content before the input.</summary>
    public Slot? PrefixContent { get; set; }

    /// <summary>Content after the input; clicks on it are reported to the input.</summary>
    public Slot? SufixContent { get; set; }

    /// <summary>Supporting text under the field.</summary>
    public Slot? HintContent { get; set; }

    /// <summary>Shown instead of the hint while the input reports an error.</summary>
    public Slot? ErrorContent { get; set; }

    /// <summary>Shows a clear button while the field holds a value. Read once, as in Dnet.Blazor.</summary>
    public bool UseClearButton { get; set; }

    /// <summary>Icon class shown in place of the clear button while the field is empty.</summary>
    public Prop<string?> EmptyIconClass { get; set; } = (string?)null;

    /// <summary>The label.</summary>
    public Prop<string?> Label { get; set; } = (string?)null;

    /// <summary>Shows the required mark next to the label.</summary>
    public Prop<bool> IsRequired { get; set; } = false;

    /// <summary>The channel to the input. Defaults to a new <see cref="FormEventService"/> per field.</summary>
    public IFormEventService? FormEventService { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var events = FormEventService ?? new FormEventService();
        var currentValue = new Signal<string?>(null);
        var liveValue = new Signal<string?>(null);
        var hasLiveValue = new Signal<bool>(false);
        var hasErrors = new Signal<bool>(false);
        var validationState = new Signal<FieldValidationState>(FieldValidationState.None);
        var hasFocus = new Signal<bool>(false);
        var disabled = new Signal<bool>(false);
        var maxCharacters = new Signal<int>(0);
        var useClearButton = UseClearButton;

        // Native edits are observed immediately; the input keeps its own binding and debounce, and its
        // value announcements stay authoritative (they replace what was observed).
        string? Displayed() => hasLiveValue.Value ? liveValue.Value : currentValue.Value;

        void OnError(bool value) => Scheduler.Batch(() => hasErrors.Value = value);
        void OnFocus(bool value) => Scheduler.Batch(() => hasFocus.Value = value);
        void OnCurrentValue(string? value) => Scheduler.Batch(() =>
        {
            currentValue.Value = value;
            hasLiveValue.Value = false;
        });
        void OnDisabled(bool value) => Scheduler.Batch(() => disabled.Value = value);
        void OnCharCount(Tuple<int, int> count) => Scheduler.Batch(() => maxCharacters.Value = count.Item2);
        void OnValidationState(FieldValidationState state) => Scheduler.Batch(() => validationState.Value = state);

        events.OnError += OnError;
        events.OnFocus += OnFocus;
        events.OnCurrentValue += OnCurrentValue;
        events.OnDisabled += OnDisabled;
        events.OnCharCount += OnCharCount;
        events.OnValidationState += OnValidationState;
        OnCleanup(() =>
        {
            events.OnError -= OnError;
            events.OnFocus -= OnFocus;
            events.OnCurrentValue -= OnCurrentValue;
            events.OnDisabled -= OnDisabled;
            events.OnCharCount -= OnCharCount;
            events.OnValidationState -= OnValidationState;
        });

        var context = new FormFieldContext(events, () => Label.Value);
        Provide(Current, context);

        string AppearanceName() => Appearance.Value switch
        {
            FormAppearance.Fill => "fill",
            FormAppearance.Standard => "standard",
            FormAppearance.Legacy => "legacy",
            _ => throw new ArgumentOutOfRangeException(nameof(Appearance), Appearance.Value, "Unknown form field appearance."),
        };

        string CssClass() => DnetClasses.Join(
            "dnet-form-field-plain-wrapper dnet-form-field-appearance-" + AppearanceName(),
            DnetClasses.When(!string.IsNullOrEmpty(Label.Value), "dnet-form-field-has-label"),
            DnetClasses.When(hasFocus.Value || !string.IsNullOrEmpty(Displayed()), "dnet-form-field-label-raised"));

        Node Header() => Div(Class("dnet-form-field-header"),
            Div(Class("dnet-form-field-plain-label-wrapper"),
                Label(Class("dnet-form-field-plain-label"), Text(() => Label.Value ?? string.Empty)),
                When(() => IsRequired.Value, () => Span(Attr("aria-hidden", "true"), Class("dnet-floating-label--required")))));

        Content ClearButton() => When(() => !string.IsNullOrEmpty(currentValue.Value),
            () => Div(Class("dnet-component-icon-wrapper"),
                Html.OnClick(() =>
                {
                    if (disabled.Peek()) return;
                    events.RaiseClearContent();
                }),
                Span(Class("dnet-component-icon dnet-component-clear-button"))),
            () => Div(Class("dnet-component-icon-wrapper"), Attr("aria-hidden", "true"),
                When(() => !string.IsNullOrWhiteSpace(EmptyIconClass.Value),
                    () => Span(Class(() => "dnet-component-icon " + EmptyIconClass.Value)))));

        Node Status(string textKey, bool faulted) => Div(Class("dnet-form-field-hint-wrapper"),
            Div(Class(faulted ? "dnet-hint dnet-form-field-validation-status dnet-form-field-validation-faulted" : "dnet-hint dnet-form-field-validation-status"),
                Attr("role", "status"),
                faulted ? Span(Class("dnet-form-field-faulted-icon"), Attr("aria-hidden", "true")) : Spread(),
                Text(() => localizer[textKey])));

        // Pending, then error, then faulted, then the hint: one branch at a time (a keyed single-item list
        // re-renders only when the branch changes).
        int InfoMode() => validationState.Value == FieldValidationState.Pending ? 0
            : hasErrors.Value ? 1
            : validationState.Value == FieldValidationState.Faulted ? 2
            : 3;

        Content InfoMessage() => Each(() => new[] { InfoMode() }, mode => mode, mode => mode switch
        {
            0 => Status("Form.ValidationChecking", faulted: false),
            1 => Div(Class("dnet-error"), ErrorContent is null ? Spread() : ErrorContent),
            2 => Status("Form.ValidationFaulted", faulted: true),
            _ => Div(Class("dnet-form-field-hint-wrapper"), Div(Class("dnet-hint"), HintContent is null ? Spread() : HintContent)),
        });

        Node Info() => Div(Class("dnet-form-field-plain-info"),
            InfoMessage(),
            When(() => maxCharacters.Value > 0,
                () => Div(Class("dnet-form-field-char-counter"),
                    Text(() => (Displayed()?.Length ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " / "
                        + maxCharacters.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))));

        var controlContainer = Div(Class(() => disabled.Value ? "dnet-form-field-plain-control-container dnet-control-disable" : "dnet-form-field-plain-control-container"),
                OnInput(e => Scheduler.Batch(() =>
                {
                    liveValue.Value = e.Value;
                    hasLiveValue.Value = true;
                })),
                PrefixContent is null ? Spread() : Div(Class("dnet-form-field-plain-prefix"), PrefixContent),
                Div(Class("dnet-form-field-plain-control"), ChildContent is null ? Spread() : ChildContent),
                When(() => validationState.Value == FieldValidationState.Pending,
                    () => Span(Class("dnet-form-field-pending-indicator"), Attr("aria-hidden", "true"))),
                useClearButton ? ClearButton() : Spread(),
                SufixContent is null ? Spread() : Div(Class("dnet-form-field-plain-suffix"), Html.OnClick(events.RaiseSufixContentClicked), SufixContent));
        context.ControlContainer = controlContainer;

        return Div(DnetAttributes.CallerFirst(Attributes, CssClass),
            When(() => !string.IsNullOrEmpty(Label.Value), Header),
            controlContainer,
            When(() => HintContent is not null || ErrorContent is not null || maxCharacters.Value > 0 || validationState.Value != FieldValidationState.None, Info));
    }
}
