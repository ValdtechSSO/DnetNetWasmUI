using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Services;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Autocomplete.Infrastructure.Services
{
    /// <summary>Channel between an autocomplete and its panel.</summary>
    public class AutoCompleteListService<TItem>
    {
        /// <summary>The suggestions changed.</summary>
        public event Action<List<TItem>>? OnUpdateList;

        /// <summary>A suggestion was chosen.</summary>
        public event Action<TItem>? OnItemSelected;

        /// <summary>Text was typed in the panel's search field.</summary>
        public event Action<string>? OnUpdateCurrentValueFrontDialog;

        /// <summary>Raises <see cref="OnUpdateList"/> (the misspelling is Dnet.Blazor's).</summary>
        public void UdateList(List<TItem> items) => OnUpdateList?.Invoke(items);

        /// <summary>Raises <see cref="OnItemSelected"/>.</summary>
        public void UpdateSelectedItem(TItem item) => OnItemSelected?.Invoke(item);

        /// <summary>Raises <see cref="OnUpdateCurrentValueFrontDialog"/>.</summary>
        public void UpdateCurrentValue(string currentValue) => OnUpdateCurrentValueFrontDialog?.Invoke(currentValue);
    }
}

namespace Dnet.NetWasm.Components.Autocomplete.Infrastructure.Interfaces
{
    /// <summary>Kept for compatibility with Dnet.Blazor.</summary>
    public interface IAutoCompleteListService<TItem>
    {
        /// <summary>The suggestions changed.</summary>
        event Action<List<TItem>> OnUpdateList;

        /// <summary>Raises <see cref="OnUpdateList"/>.</summary>
        void UdateList(List<TItem> items);
    }
}

namespace Dnet.NetWasm.Components.Autocomplete.Infrastructure.Models
{
    /// <summary>Kept for compatibility with Dnet.Blazor.</summary>
    public class AutoCompleteData<TItem>
    {
        /// <summary>Identifier.</summary>
        public int AutoCompleteDataId { get; set; }

        /// <summary>The item.</summary>
        public TItem Item { get; set; } = default!;
    }
}

namespace Dnet.NetWasm.Components.Autocomplete
{
    using Dnet.NetWasm.Components.Autocomplete.Infrastructure.Services;

    /// <summary>
    /// A text input that suggests items as the user types, in a panel anchored to the field. Port of
    /// <c>DnetAutocomplete&lt;TItem, TValue&gt;</c>.
    /// </summary>
    /// <remarks>
    /// The text is the value (Dnet.Blazor converts the typed text to <typeparamref name="TValue"/>; in practice a
    /// string). Suggestions come from <see cref="Items"/> filtered with <see cref="FilterBy"/> and sorted with
    /// <see cref="SortBy"/> (items that start with the text first), or from the caller with
    /// <see cref="EnableServerSide"/> (<see cref="OnStopTyping"/> then <see cref="UpdateData"/>). Bound like the form
    /// inputs (ADR-0009).
    /// </remarks>
    public sealed class DnetAutocomplete<TItem, TValue> : Component
    {
        private Signal<TValue>? uncontrolled;
        private Action<List<TItem>>? updateData;

        /// <summary>Controlled value. Ignored when <see cref="Field"/> is set.</summary>
        public Signal<TValue>? Value { get; set; }

        /// <summary>Initial value when neither <see cref="Value"/> nor <see cref="Field"/> is set.</summary>
        public TValue DefaultValue { get; set; } = default!;

        /// <summary>Raised when the user types or chooses a suggestion.</summary>
        public Action<TValue>? ValueChanged { get; set; }

        /// <summary>The form field the autocomplete edits and validates.</summary>
        public Field<TValue>? Field { get; set; }

        /// <summary>The accessible name when no <see cref="AriaLabel"/> is given.</summary>
        public string? DisplayName { get; set; }

        /// <summary>The input's <c>aria-label</c> (Dnet.Blazor reads it from the caller's attributes).</summary>
        public Prop<string?> AriaLabel { get; set; } = (string?)null;

        /// <summary>Raised with the chosen suggestion, or the default when the text matches none.</summary>
        public Action<TItem?>? OnItemSelected { get; set; }

        /// <summary>Raised with the text after a pause (server-side search).</summary>
        public Action<string?>? OnStopTyping { get; set; }

        /// <summary>Raised with the text when the input gets the focus.</summary>
        public Action<string?>? OnFocus { get; set; }

        /// <summary>Raised with the text when the panel opens.</summary>
        public Action<string?>? OnFocusin { get; set; }

        /// <summary>Raised when the field's clear button empties the input.</summary>
        public Action<bool>? OnClearInput { get; set; }

        /// <summary>The text of a suggestion.</summary>
        public Func<TItem, string>? DisplayValueConverter { get; set; }

        /// <summary>The value a suggestion stands for.</summary>
        public Func<TItem, TValue>? ValueConverter { get; set; }

        /// <summary>Sort of the suggestions. Required unless <see cref="EnableServerSide"/>.</summary>
        public CustomSort<TItem>? SortBy { get; set; }

        /// <summary>Filter of the suggestions. Required unless <see cref="EnableServerSide"/>.</summary>
        public CustomFilter<TItem>? FilterBy { get; set; }

        /// <summary>Content before a suggestion's text.</summary>
        public Slot<TItem>? ItemPrefixContent { get; set; }

        /// <summary>Content after a suggestion's text.</summary>
        public Slot<TItem>? ItemSufixContent { get; set; }

        /// <summary>Replaces a suggestion's text.</summary>
        public Slot<TItem>? ItemChildContent { get; set; }

        /// <summary>Kept for compatibility (see <see cref="DnetAutocompletePanel{TItem}.FooterContent"/>).</summary>
        public Slot<TItem>? FooterContent { get; set; }

        /// <summary>The items. A new list resets the suggestions, as Dnet.Blazor does when the reference changes.</summary>
        public Prop<List<TItem>> Items { get; set; } = new List<TItem>();

        /// <summary>Kept for compatibility.</summary>
        public string OrderBy { get; set; } = "ASC";

        /// <summary>Panel width (defaults to the field's).</summary>
        public string? Width { get; set; }

        /// <summary>Panel height.</summary>
        public string? Height { get; set; } = "300px";

        /// <summary>Panel minimum width.</summary>
        public string? MinWidth { get; set; } = "300px";

        /// <summary>Panel minimum height.</summary>
        public string? MinHeight { get; set; }

        /// <summary>Panel maximum width.</summary>
        public string? MaxWidth { get; set; }

        /// <summary>Panel maximum height.</summary>
        public string? MaxHeight { get; set; }

        /// <summary>Space between the field and the panel.</summary>
        public string MarginTop { get; set; } = "5px";

        /// <summary>Height of each suggestion, in pixels.</summary>
        public int ItemHeight { get; set; } = 50;

        /// <summary>Pause after a keystroke before filtering.</summary>
        public int DebounceTime { get; set; } = 300;

        /// <summary>Kept for compatibility (no virtualization, B-13).</summary>
        public int OverscanCount { get; set; } = 3;

        /// <summary>Kept for compatibility.</summary>
        public bool InputTextToUpper { get; set; }

        /// <summary>Kept for compatibility.</summary>
        public bool ItemAutoSelection { get; set; }

        /// <summary>Disables the input.</summary>
        public Prop<bool> Disabled { get; set; } = false;

        /// <summary>The caller filters (on <see cref="OnStopTyping"/>) and supplies suggestions with <see cref="UpdateData"/>.</summary>
        public bool EnableServerSide { get; set; }

        /// <summary>Within each group, items whose first sort key starts with the text come first.</summary>
        public bool OrderStartingBySearchedString { get; set; }

        /// <summary>Kept for compatibility.</summary>
        public bool IsRequired { get; set; }

        /// <summary>Placeholder text.</summary>
        public Prop<string?> PlaceHolder { get; set; } = string.Empty;

        /// <summary>Extra class for the overlay pane.</summary>
        public string? OverlayPanelClass { get; set; }

        /// <summary>The panel's header; defaults to the localized "Options".</summary>
        public string? PanelLabel { get; set; }

        /// <summary>Replaces the items (server-side search), as Dnet.Blazor's <c>UpdateData</c>.</summary>
        public void UpdateData(List<TItem> items) => updateData?.Invoke(items);

        private static bool TryConvert(string? text, out TValue value)
        {
            value = default!;
            var t = typeof(TValue);
            if (t == typeof(string))
            {
                value = (TValue)(object)(text ?? string.Empty);
                return true;
            }

            if (string.IsNullOrEmpty(text)) return default(TValue) is null;
            object? parsed = null;
            var c = CultureInfo.InvariantCulture;
            if ((t == typeof(int) || t == typeof(int?)) && int.TryParse(text, NumberStyles.Number, c, out var i)) parsed = i;
            else if ((t == typeof(long) || t == typeof(long?)) && long.TryParse(text, NumberStyles.Number, c, out var l)) parsed = l;
            else if ((t == typeof(double) || t == typeof(double?)) && double.TryParse(text, NumberStyles.Number, c, out var d)) parsed = d;
            else if ((t == typeof(decimal) || t == typeof(decimal?)) && decimal.TryParse(text, NumberStyles.Number, c, out var m)) parsed = m;
            if (parsed is null) return false;
            value = (TValue)parsed;
            return true;
        }

        private static string? Format(TValue value) => value switch
        {
            null => null,
            string s => s,
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };

        /// <inheritdoc />
        protected override Node Build()
        {
            if (!EnableServerSide)
            {
                if (SortBy is null) throw new ArgumentNullException(nameof(SortBy), "SortBy parameter is required when EnableServerSide is false.");
                if (FilterBy is null) throw new ArgumentNullException(nameof(FilterBy), "FilterBy parameter is required when EnableServerSide is false.");
            }

            var localizer = DnetLocalization.Resolve();
            var overlays = Inject<IOverlayService>();
            var formField = Use(DnetFormField.Current);
            var events = formField?.Events;
            if (Field is null && Value is null) uncontrolled = new Signal<TValue>(DefaultValue);
            var isOpen = new Signal<bool>(false);
            var service = new AutoCompleteListService<TItem>();
            var items = Items.Value ?? new List<TItem>();
            var itemsSeen = Items.Value;
            string? lastFilterValue = null;
            List<TItem>? cachedFilteredItems = null;
            OverlayReference? menu = null;
            CancellationTokenSource? debounce = null;
            var isClosing = false;
            var alive = true;

            TValue Current() => Field is { } f ? f.Value : (Value ?? uncontrolled!).Value;
            TValue PeekValue() => Field is { } f ? f.Peek() : (Value ?? uncontrolled!).Peek();
            string? Text() => Format(PeekValue());

            void NotifyFieldChanged()
            {
                if (Field is not { } f) return;
                f.MarkTouched();
                DnetFieldValidation.NotifyFieldChanged(f);
            }

            string? lastNotified = Text();

            void Write(TValue value, bool user)
            {
                var changed = !EqualityComparer<TValue>.Default.Equals(value, PeekValue());
                lastNotified = Format(value);
                if (Field is { } f) f.Value = value;
                else if (Value is not null) Value.Value = value;
                else uncontrolled!.Value = value;
                if (user && changed)
                {
                    ValueChanged?.Invoke(value);
                    NotifyFieldChanged();
                }
            }

            List<TItem> FilterAndSort(string filterValue)
            {
                if (lastFilterValue == filterValue && cachedFilteredItems is not null) return cachedFilteredItems;
                List<TItem> result;
                try
                {
                    result = FilterBy is not null ? FilterBy.Apply(items, filterValue ?? string.Empty) : new List<TItem>(items);
                }
                catch (NullReferenceException)
                {
                    throw new InvalidOperationException("Filter properties should not be null for the FilterBy Autocomplete parameter.");
                }

                if (!string.IsNullOrEmpty(filterValue) && DisplayValueConverter is not null)
                {
                    var pattern = filterValue.ToLowerInvariant();
                    var startsWith = new List<TItem>();
                    var contains = new List<TItem>();
                    foreach (var item in result)
                    {
                        var display = DisplayValueConverter(item)?.ToLowerInvariant() ?? string.Empty;
                        (display.StartsWith(pattern, StringComparison.Ordinal) ? startsWith : contains).Add(item);
                    }

                    if (SortBy is not null)
                    {
                        startsWith = SortBy.Apply(startsWith, filterValue, OrderStartingBySearchedString);
                        contains = SortBy.Apply(contains, filterValue, OrderStartingBySearchedString);
                    }

                    startsWith.AddRange(contains);
                    result = startsWith;
                }
                else if (SortBy is not null)
                {
                    result = SortBy.Apply(result, filterValue ?? string.Empty, OrderStartingBySearchedString);
                }

                lastFilterValue = filterValue;
                cachedFilteredItems = result;
                return result;
            }

            // After a pause (or text from the panel's search field): new suggestions, or the server's turn.
            void Finished()
            {
                if (EnableServerSide)
                {
                    OnStopTyping?.Invoke(Text());
                    return;
                }

                var text = Text();
                if (!string.IsNullOrEmpty(text))
                {
                    var filtered = FilterAndSort(text!);
                    service.UdateList(filtered);
                    if (filtered.Count == 0) OnItemSelected?.Invoke(default);
                }
                else
                {
                    service.UdateList(items);
                    OnItemSelected?.Invoke(default);
                }
            }

            void UpdateCurrentValue(string text)
            {
                if (!TryConvert(text, out var value)) return;
                Write(value, user: true);
                events?.RaiseCurrentValue(Text());
            }

            async void Debounce()
            {
                debounce?.Cancel();
                var mine = debounce = new CancellationTokenSource();
                try
                {
                    await Task.Delay(Math.Max(0, DebounceTime), mine.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (!alive || !ReferenceEquals(debounce, mine)) return;
                Scheduler.Batch(Finished);
            }

            void ItemSelected(TItem item)
            {
                Scheduler.Batch(() =>
                {
                    if (ValueConverter is not null)
                    {
                        var value = ValueConverter(item);
                        Write(value, user: false);
                        ValueChanged?.Invoke(value);
                    }

                    if (!string.IsNullOrEmpty(Text())) events?.RaiseFocus(true);
                    events?.RaiseCurrentValue(Text());
                    OnItemSelected?.Invoke(item);
                    NotifyFieldChanged();
                    Detach();
                });
            }

            void FrontDialogValue(string text) => Scheduler.Batch(() =>
            {
                UpdateCurrentValue(text);
                Finished();
            });

            service.OnItemSelected += ItemSelected;
            service.OnUpdateCurrentValueFrontDialog += FrontDialogValue;

            updateData = next => Scheduler.Batch(() =>
            {
                items = next ?? new List<TItem>();
                lastFilterValue = null;
                cachedFilteredItems = null;
                service.UdateList(items);
            });

            new Effect(() =>
            {
                var next = Items.Value;
                if (ReferenceEquals(next, itemsSeen)) return;
                itemsSeen = next;
                items = next ?? new List<TItem>();
                lastFilterValue = null;
                cachedFilteredItems = null;
            });

            Element input = null!;

            void Attach()
            {
                var positions = new List<ConnectedPosition>
                {
                    new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top },
                    new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom },
                    new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Top },
                    new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Bottom },
                };
                var builder = new FlexibleConnectedPositionStrategyBuilder()
                    .WithLockedPosition()
                    .WithViewportMargin(8)
                    .SetOrigin(formField?.ControlContainer ?? input)
                    .WithFlexibleDimensions(false)
                    .WithPositions(positions);
                var config = new OverlayConfig
                {
                    HasBackdrop = true,
                    HasTransparentBackdrop = true,
                    CloseOnEscape = true,
                    ScrollStrategy = OverlayScrollStrategy.Reposition,
                    Role = "listbox",
                    PositionStrategy = PositionStrategy.FlexibleConnectedTo,
                    FlexibleConnectedPositionStrategyBuilder = builder,
                    MinWidth = MinWidth,
                    MaxWidth = MaxWidth,
                    MinHeight = MinHeight,
                    MaxHeight = MaxHeight,
                    MarginTop = MarginTop,
                    Height = Height,
                    Width = Width,
                    ComponentType = global::Dnet.NetWasm.ComponentType.Autocomplete,
                    PanelClass = OverlayPanelClass,
                };
                var text = Text();
                var shown = !EnableServerSide && !string.IsNullOrEmpty(text) ? FilterAndSort(text!) : items;
                menu = overlays.Attach(r => new DnetAutocompletePanel<TItem>
                {
                    Reference = r,
                    Items = shown,
                    ItemHeight = ItemHeight,
                    AutoCompleteListService = service,
                    DisplayValueConverter = DisplayValueConverter,
                    ItemPrefixContent = ItemPrefixContent,
                    ItemSufixContent = ItemSufixContent,
                    ChildContent = ItemChildContent,
                    CurrentValue = text ?? string.Empty,
                    FooterContent = FooterContent,
                    PanelLabel = PanelLabel,
                    OverscanCount = OverscanCount,
                }.Render(), config);
                menu.Close += _ => Scheduler.Batch(() => isOpen.Value = false);
            }

            void Open()
            {
                if (Disabled.Value || isOpen.Peek()) return;
                input.Focus();
                Attach();
                OnFocusin?.Invoke(Text());
                isOpen.Value = true;
            }

            void Detach()
            {
                if (!isOpen.Peek() || menu is null) return;
                overlays.Detach(new OverlayResult { OverlayReferenceId = menu.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
                isOpen.Value = false;
            }

            void Clear()
            {
                Scheduler.Batch(() =>
                {
                    debounce?.Cancel();
                    Write(default!, user: true);   // Dnet.Blazor's CurrentValue setter: ValueChanged and a field change
                    events?.RaiseFocus(false);
                    events?.RaiseCurrentValue(Text());
                    OnClearInput?.Invoke(true);
                    NotifyFieldChanged();
                    Detach();
                });
            }

            // Initial announcements, as Dnet.Blazor's OnInitialized.
            if (events is not null)
            {
                if (!string.IsNullOrEmpty(lastNotified)) events.RaiseFocus(true);
                events.RaiseCurrentValue(lastNotified);
                events.OnClearContent += Clear;
                events.RaiseDisabledEvent(Disabled.Value);
                var disabledSeen = Disabled.Value;
                new Effect(() =>
                {
                    var disabled = Disabled.Value;
                    if (disabled == disabledSeen) return;
                    disabledSeen = disabled;
                    events.RaiseDisabledEvent(disabled);
                });
                if (Field is { } bound)
                {
                    new Effect(() => events.RaiseError(bound.Error is not null && bound.Touched));
                    var reported = FieldValidationState.None;
                    new Effect(() =>
                    {
                        var state = DnetFieldValidation.GetState(bound);
                        if (state == reported) return;
                        reported = state;
                        events.RaiseValidationState(state);
                    });
                }
            }

            // A value changed elsewhere (another input bound to it, code) keeps the label and clear button in step.
            new Effect(() =>
            {
                var text = Format(Current());
                if (string.Equals(text, lastNotified, StringComparison.Ordinal)) return;
                lastNotified = text;
                events?.RaiseCurrentValue(text);
                events?.RaiseFocus(!string.IsNullOrEmpty(text));
            });

            OnCleanup(() =>
            {
                alive = false;
                debounce?.Cancel();
                service.OnItemSelected -= ItemSelected;
                service.OnUpdateCurrentValueFrontDialog -= FrontDialogValue;
                if (events is not null) events.OnClearContent -= Clear;
                if (isOpen.Peek() && menu is not null) overlays.Detach(new OverlayResult { OverlayReferenceId = menu.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
            });

            string? FieldCssClass()
            {
                if (Field is not { } f) return null;
                var valid = !f.ShowError;
                return f.Touched ? (valid ? "modified valid" : "modified invalid") : (valid ? "valid" : "invalid");
            }

            var own = new List<Content>();
            if (Field is { } fieldForAria) own.Add(Attr("aria-invalid", () => fieldForAria.ShowError ? "true" : null));
            own.Add(Attr("aria-label", () => AriaLabel.Value ?? DisplayName ?? localizer["Autocomplete.Label"]));
            own.Add(Class("mat-input-element"));
            own.AddRange(Attributes);
            own.Add(Class(() => FieldCssClass()));

            input = Input(Splat(own.ToArray()),
                Html.Value(() => Format(Current()) ?? string.Empty),
                On("focus", () =>
                {
                    OnFocus?.Invoke(Text());
                    events?.RaiseFocus(true);
                }),
                On("blur", () =>
                {
                    if (string.IsNullOrEmpty(Text())) events?.RaiseFocus(false);
                    if (isOpen.Peek() && isClosing)
                    {
                        isClosing = false;
                        Detach();
                    }
                }),
                Html.OnInput(e => Scheduler.Batch(() => UpdateCurrentValue(e.Value))),
                On("focusin", Open),
                On("keyup", e =>
                {
                    if (e.Key == "Tab")
                    {
                        if (isOpen.Peek() && isClosing)
                        {
                            isClosing = false;
                            Detach();
                        }

                        return;
                    }

                    Debounce();
                }),
                OnKeyDown(e =>
                {
                    if (e.Key != "Tab") return;
                    debounce?.Cancel();
                    isClosing = true;
                }),
                On("click", _ => { }, global::NetWasm.UI.Dom.ListenerFlags.StopPropagation | global::NetWasm.UI.Dom.ListenerFlags.PreventDefault),
                Attr("placeholder", () => PlaceHolder.Value),
                Html.Disabled(() => Disabled.Value),
                Attr("autocomplete", "off"),
                Attr("role", "combobox"),
                Attr("aria-autocomplete", "list"),
                // ADR-0007: Dnet.Blazor writes the booleans as empty attributes (aria-expanded="" when open).
                Attr("aria-expanded", () => isOpen.Value ? "true" : "false"),
                Attr("aria-disabled", () => Disabled.Value ? "true" : null));
            return input;
        }
    }
}
