using System;
using System.Collections.Generic;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.PillTabs;

/// <summary>
/// Rounded tabs with optional counters: a tab list with panels when <see cref="ChildContent"/> is set, a
/// group of toggle buttons otherwise. Port of Dnet.Blazor's <c>DnetPillTabs&lt;TValue&gt;</c>. Arrow, Home and
/// End keys and keeping the selection in view come from the vendored <c>&lt;dnet-pill-tabs-viewport&gt;</c>
/// element; load <c>_content/Dnet.NetWasm/assets/dnet.mjs</c>.
/// </summary>
public sealed class DnetPillTabs<TValue> : Component where TValue : notnull
{
    /// <summary>The tabs; values must be unique and non-null.</summary>
    public Prop<IReadOnlyList<DnetPillTabItem<TValue>>> Items { get; set; } = new(Array.Empty<DnetPillTabItem<TValue>>());

    /// <summary>The controlled value (<c>@bind-Value</c>). When null, the first enabled tab starts selected.</summary>
    public Signal<TValue?>? Value { get; set; }

    /// <summary>Raised with the value of the tab the user selected.</summary>
    public Action<TValue>? ValueChanged { get; set; }

    /// <summary>The accessible name of the list. Defaults to the localized "Tabs".</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>Disables every tab.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Stretches the tabs to the available width.</summary>
    public Prop<bool> FullWidth { get; set; } = false;

    /// <summary>Custom label content per tab.</summary>
    public Slot<DnetPillTabItem<TValue>>? ItemTemplate { get; set; }

    /// <summary>The panel content per tab. Setting it turns the buttons into a tab list.</summary>
    public Slot<DnetPillTabItem<TValue>>? ChildContent { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var controlled = Value is not null;
        var value = Value ?? new Signal<TValue?>(default);
        var hasInternal = new Signal<bool>(false);
        var onChange = ValueChanged;
        var prefix = UseId("dnet-pill-tabs-");
        var tabs = ChildContent is not null;
        var comparer = EqualityComparer<TValue>.Default;

        var items = new Computed<IReadOnlyList<DnetPillTabItem<TValue>>>(() =>
        {
            var list = Items.Value ?? throw new ArgumentNullException(nameof(Items));
            var seen = new HashSet<TValue>();
            foreach (var item in list)
            {
                if (item.Value is null || !seen.Add(item.Value))
                    throw new ArgumentException("DnetPillTabs requires unique, non-null item values.", nameof(Items));
            }

            return list;
        });

        int FindIndex(Func<DnetPillTabItem<TValue>, bool> predicate)
        {
            var list = items.Value;
            for (var i = 0; i < list.Count; i++) if (predicate(list[i])) return i;
            return -1;
        }

        int FirstEnabled() => FindIndex(i => !i.Disabled);
        int Selected() => FindIndex(i => !i.Disabled && (controlled || hasInternal.Value) && comparer.Equals(i.Value, value.Value!));
        int Focusable() { var s = Selected(); return s >= 0 ? s : FirstEnabled(); }
        int IndexOf(DnetPillTabItem<TValue> item) => FindIndex(i => comparer.Equals(i.Value, item.Value));
        string TabId(int index) => prefix + "-tab-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string PanelId(int index) => prefix + "-panel-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Uncontrolled: like OnParametersSet, select the first enabled tab while nothing valid is selected.
        if (!controlled)
        {
            new Effect(() =>
            {
                if (Selected() >= 0) return;
                var first = FirstEnabled();
                hasInternal.Value = first >= 0;
                value.Value = first >= 0 ? items.Value[first].Value : default;
            });
        }

        void Select(DnetPillTabItem<TValue> item)
        {
            var current = Selected();
            if (Disabled.Value || item.Disabled || (current >= 0 && comparer.Equals(items.Value[current].Value, item.Value))) return;
            value.Value = item.Value;
            if (!controlled) hasInternal.Value = true;
            onChange?.Invoke(item.Value);
        }

        Node Tab(DnetPillTabItem<TValue> item)
        {
            bool IsSelected() => IndexOf(item) == Selected();
            bool IsDisabled() => Disabled.Value || item.Disabled;
            return Html.Button(Type("button"), Class("dnet-pill-tabs-tab"),
                tabs ? Attr("role", "tab") : Spread(),
                Attr("id", () => TabId(IndexOf(item))),
                tabs ? Attr("aria-selected", () => IsSelected() ? "true" : "false") : Attr("aria-pressed", () => IsSelected() ? "true" : "false"),
                tabs ? Attr("aria-controls", () => PanelId(IndexOf(item))) : Spread(),
                Attr("aria-disabled", () => IsDisabled() ? "true" : "false"),
                Disabled(IsDisabled),
                Attr("tabindex", () => !IsDisabled() && IndexOf(item) == Focusable() ? "0" : "-1"),
                OnClick(() => Select(item)),
                Span(Class("dnet-pill-tabs-label"), ItemTemplate is not null ? ItemTemplate.With(item) : Text(item.Label)),
                item.Count is int count ? Span(Class("dnet-pill-tabs-count"), localizer.Culture.FormatInteger(count)) : Spread());
        }

        Node Panel(DnetPillTabItem<TValue> item)
        {
            bool IsSelected() => IndexOf(item) == Selected();
            return Div(Class("dnet-pill-tabs-panel"), Attr("role", "tabpanel"),
                Attr("id", () => PanelId(IndexOf(item))),
                Attr("aria-labelledby", () => TabId(IndexOf(item))),
                Attr("hidden", () => IsSelected() ? null : ""),
                Attr("tabindex", () => IsSelected() ? "0" : "-1"),
                When(IsSelected, () => Div(Style("display: contents"), ChildContent!.With(item))));
        }

        return Div(
            DnetAttributes.CallerFirst(Attributes, () => FullWidth.Value ? "dnet-pill-tabs dnet-pill-tabs-full-width" : "dnet-pill-tabs"),
            Attr("aria-disabled", () => Disabled.Value ? "true" : null),
            El("dnet-pill-tabs-viewport", Class("dnet-pill-tabs-viewport"),
                Div(Class("dnet-pill-tabs-list"), Attr("role", tabs ? "tablist" : "group"),
                    Attr("aria-label", () => AriaLabel.Value ?? localizer["Tabs.Label"]),
                    tabs ? Attr("aria-orientation", "horizontal") : Spread(),
                    Each(items, i => i.Value, Tab))),
            tabs ? Each(items, i => i.Value, Panel) : Spread());
    }
}
