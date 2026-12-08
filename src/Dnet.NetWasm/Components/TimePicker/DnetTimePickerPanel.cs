using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.TimePicker;

/// <summary>
/// The list of times a <see cref="DnetTimePicker"/> opens, connected to the input or as a touch dialog with Cancel.
/// Port of Dnet.Blazor's <c>DnetTimePickerPanel</c> (net10.0 build only: it uses <see cref="TimeOnly"/>, ADR-0011).
/// </summary>
/// <remarks>The option the keyboard highlights is scrolled into view, and focused in the touch dialog, as in Dnet.Blazor.</remarks>
public sealed partial class DnetTimePickerPanel
{
    // A theme can give the touch panel's button another size through these tokens; when unset each falls back to
    // what the button inherits.
    private const string ButtonSizeStyle =
        "--dnet-btn-height:var(--dnet-timepicker-button-height, inherit);" +
        "--dnet-btn-padding:var(--dnet-timepicker-button-padding, inherit);" +
        "--dnet-btn-icon-gap:var(--dnet-timepicker-button-icon-gap, inherit);";

    private readonly Dictionary<int, Element> optionElements = new();
    private DnetLocalizer localizer = null!;
    private Computed<IReadOnlyList<IndexedTime>> indexedOptions = null!;
    private Selector<long> isSelected = null!;
    private Selector<int> isActiveIndex = null!;
    private int lastScrolledIndex = -1;

    /// <summary>The times that can be chosen.</summary>
    public Prop<IReadOnlyList<TimeOnly>> Options { get; set; } = new((IReadOnlyList<TimeOnly>)Array.Empty<TimeOnly>());

    /// <summary>The selected time.</summary>
    public Prop<TimeOnly?> Selected { get; set; } = (TimeOnly?)null;

    /// <summary>The option the keyboard highlights, or -1.</summary>
    public Prop<int> ActiveIndex { get; set; } = -1;

    /// <summary>The format the times are written with.</summary>
    public string Format { get; set; } = "HH:mm";

    /// <summary>Names and designators; defaults to the library's language.</summary>
    public Prop<DnetCulture?> Culture { get; set; } = (DnetCulture?)null;

    /// <summary>The prefix of the options' ids (<c>prefix-index</c>), which the input's <c>aria-activedescendant</c> names.</summary>
    public string OptionIdPrefix { get; set; } = "dnet-timepicker-option";

    /// <summary>The list's accessible name and the touch dialog's title. Defaults to the localized "Choose time".</summary>
    public string? OptionsAriaLabel { get; set; }

    /// <summary>The touch dialog's Cancel label. Defaults to the localized "Cancel".</summary>
    public string? CancelLabel { get; set; }

    /// <summary>Shows the touch dialog: a title, a list box and Cancel.</summary>
    public bool TouchUi { get; set; }

    /// <summary>Raised when the user cancels the touch dialog.</summary>
    public Action? Cancel { get; set; }

    /// <summary>Raised with the time the user chose.</summary>
    public Action<TimeOnly>? OptionSelected { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        indexedOptions = new Computed<IReadOnlyList<IndexedTime>>(() => Options.Value.Select((time, index) => new IndexedTime(index, time)).ToArray());
        isSelected = new Selector<long>(new Computed<long>(() => Selected.Value?.Ticks ?? -1L));
        isActiveIndex = new Selector<int>(new Computed<int>(() => ActiveIndex.Value));

        // Dnet.Blazor's OnAfterRenderAsync: scroll the highlighted option into view, and focus it in the touch dialog.
        new Effect(() =>
        {
            var index = ActiveIndex.Value;
            if (index < 0 || index == lastScrolledIndex) return;
            lastScrolledIndex = index;
            OnMount(() =>
            {
                if (!optionElements.TryGetValue(index, out var element)) return;
                element.ScrollIntoView("nearest");
                if (TouchUi) element.Focus();
            });
        });
    }

    private readonly record struct IndexedTime(int Index, TimeOnly Time);

    private IReadOnlyList<IndexedTime> IndexedOptions() => indexedOptions.Value;

    private string EffectiveOptionsAriaLabel() => OptionsAriaLabel ?? localizer["TimePicker.ChooseTime"];

    private string EffectiveCancelLabel() => CancelLabel ?? localizer["Common.Cancel"];

    private string Write(TimeOnly time) => DnetTimePicker.FormatTime(time, Format, Culture.Value ?? localizer.Culture);

    private string OptionId(int index) => OptionIdPrefix + "-" + index.ToString(CultureInfo.InvariantCulture);

    private bool IsSelected(IndexedTime option) => isSelected.Is(option.Time.Ticks);

    private string OptionClass(IndexedTime option) =>
        global::Dnet.NetWasm.Infrastructure.DnetClasses.Join(
            "dnet-timepicker-option",
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(IsSelected(option), "dnet-timepicker-option-selected"),
            global::Dnet.NetWasm.Infrastructure.DnetClasses.When(isActiveIndex.Is(option.Index), "dnet-timepicker-option-active"));

    private Content[] Register(int index) => [global::Dnet.NetWasm.Infrastructure.DnetAttributes.OnElement(element =>
    {
        optionElements[index] = element;
        OnCleanup(() =>
        {
            if (optionElements.TryGetValue(index, out var current) && ReferenceEquals(current, element)) optionElements.Remove(index);
        });
    })];

    private void Choose(TimeOnly time) => OptionSelected?.Invoke(time);

    private void CancelPressed() => Cancel?.Invoke();
}
