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
    private readonly Func<Element?> controlContainer;

    internal FormFieldContext(IFormEventService events, Func<string?> label, Func<Element?> controlContainer)
    {
        Events = events;
        Label = label;
        this.controlContainer = controlContainer;
    }

    internal IFormEventService Events { get; }

    /// <summary>The field's label: the name a parsing error uses when the input has no <c>DisplayName</c>.</summary>
    internal Func<string?> Label { get; }

    /// <summary>
    /// The control container, which selection panels anchor to (Dnet.Blazor's cascaded <c>FormField</c> reference).
    /// Null until the field has built it; read it from handlers.
    /// </summary>
    internal Element? ControlContainer => controlContainer();
}

/// <summary>
/// The labelled frame around a Dnet input: floating label, required mark, prefix and suffix, clear button,
/// hint or error, asynchronous validation status and character counter. Port of <c>DnetFormField</c>; the input
/// inside reports to it through an <see cref="IFormEventService"/> the field provides to its content.
/// </summary>
public sealed partial class DnetFormField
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

    private readonly Signal<string?> currentValue = new(null);
    private readonly Signal<string?> liveValue = new(null);
    private readonly Signal<bool> hasLiveValue = new(false);
    private readonly Signal<bool> hasErrors = new(false);
    private readonly Signal<FieldValidationState> validationState = new(FieldValidationState.None);
    private readonly Signal<bool> hasFocus = new(false);
    private readonly Signal<bool> disabled = new(false);
    private readonly Signal<int> maxCharacters = new(0);
    private DnetLocalizer localizer = null!;
    private IFormEventService events = null!;
    private Computed<bool> hasDisplayedText = null!;

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        hasDisplayedText = new Computed<bool>(() => !string.IsNullOrEmpty(Displayed()));
        var channel = events = FormEventService ?? new FormEventService();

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

        channel.OnError += OnError;
        channel.OnFocus += OnFocus;
        channel.OnCurrentValue += OnCurrentValue;
        channel.OnDisabled += OnDisabled;
        channel.OnCharCount += OnCharCount;
        channel.OnValidationState += OnValidationState;
        OnCleanup(() =>
        {
            channel.OnError -= OnError;
            channel.OnFocus -= OnFocus;
            channel.OnCurrentValue -= OnCurrentValue;
            channel.OnDisabled -= OnDisabled;
            channel.OnCharCount -= OnCharCount;
            channel.OnValidationState -= OnValidationState;
        });

        Provide(Current, new FormFieldContext(channel, () => Label.Value, () => controlContainer));
    }

    // Native edits are observed immediately; the input keeps its own binding and debounce, and its
    // value announcements stay authoritative (they replace what was observed).
    private string? Displayed() => hasLiveValue.Value ? liveValue.Value : currentValue.Value;

    private void ObserveInput(DomEvent e) => Scheduler.Batch(() =>
    {
        liveValue.Value = e.Value;
        hasLiveValue.Value = true;
    });

    private void Clear()
    {
        if (disabled.Peek()) return;
        events.RaiseClearContent();
    }

    private string AppearanceName() => Appearance.Value switch
    {
        FormAppearance.Fill => "fill",
        FormAppearance.Standard => "standard",
        FormAppearance.Legacy => "legacy",
        _ => throw new ArgumentOutOfRangeException(nameof(Appearance), Appearance.Value, "Unknown form field appearance."),
    };

    private string CssClass() => DnetClasses.Join(
        "dnet-form-field-plain-wrapper dnet-form-field-appearance-" + AppearanceName(),
        DnetClasses.When(!string.IsNullOrEmpty(Label.Value), "dnet-form-field-has-label"),
        DnetClasses.When(hasFocus.Value || hasDisplayedText.Value, "dnet-form-field-label-raised"));

    private int InfoMode() => validationState.Value == FieldValidationState.Pending ? 0
        : hasErrors.Value ? 1
        : validationState.Value == FieldValidationState.Faulted ? 2
        : 3;

    private string CharCount() =>
        (Displayed()?.Length ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " / "
        + maxCharacters.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
