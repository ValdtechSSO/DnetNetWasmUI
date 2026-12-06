using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Chips;

/// <summary>
/// A compact choice or tag, selectable and removable, inside a <see cref="DnetChipList"/>.
/// Port of Dnet.Blazor's <c>DnetChip</c>: same markup, classes, keyboard and ARIA.
/// </summary>
public sealed class DnetChip : Component
{
    private Signal<bool> selected = null!;
    private DnetChipList? parent;

    /// <summary>Declared for API compatibility. Dnet.Blazor 6.2.1 never raises it; neither does this port.</summary>
    public Action<string>? OnSelectionChange { get; set; }

    /// <summary>Raised after the user removes the chip. The caller removes it from its list.</summary>
    public Action<DnetChip>? OnRemoved { get; set; }

    /// <summary>Custom content. When unset, the chip shows <see cref="AvatarIcon"/> and <see cref="Value"/>.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Inline background colour when not selected (the spelling is Dnet.Blazor's).</summary>
    public Prop<string?> BackgroungColor { get; set; } = (string?)null;

    /// <summary>Inline text colour when not selected.</summary>
    public Prop<string?> Color { get; set; } = (string?)null;

    /// <summary>Inline background colour when selected.</summary>
    public Prop<string?> BackgroungColorSelected { get; set; } = (string?)null;

    /// <summary>Inline text colour when selected.</summary>
    public Prop<string?> ColorSelected { get; set; } = (string?)null;

    /// <summary>Whether the user can select the chip.</summary>
    public Prop<bool> Selectable { get; set; } = true;

    /// <summary>The selection the parent sets; a change re-applies it, as a Blazor parameter update does.</summary>
    public Prop<bool> Selected { get; set; } = false;

    /// <summary>Whether the chip shows a remove button.</summary>
    public Prop<bool> Removable { get; set; } = true;

    /// <summary>The chip's value: its text when there is no content, and its identity in callbacks.</summary>
    public string? Value { get; set; }

    /// <summary>The chip size.</summary>
    public Prop<ChipSize> ChipSize { get; set; } = Chips.ChipSize.Small;

    /// <summary>Whether user interaction with the chip is disabled.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>A CSS class for the remove icon. Defaults to <c>dnet-chips-icon-remove</c>.</summary>
    public Prop<string?> RemoveIcon { get; set; } = (string?)null;

    /// <summary>A CSS class for a leading icon shown with <see cref="Value"/>.</summary>
    public Prop<string?> AvatarIcon { get; set; } = (string?)null;

    internal int Id { get; private set; }

    /// <summary>Whether the chip is selected.</summary>
    public bool IsSelected() => selected.Peek();

    /// <summary>Selects or deselects the chip; false when disabled, not selectable or already in that state.</summary>
    public bool SelectThisChip(bool newValue)
    {
        if (Disabled.Value || !Selectable.Value || selected.Peek() == newValue) return false;
        selected.Value = newValue;
        return true;
    }

    /// <summary>Removes the chip from its list and raises <see cref="OnRemoved"/>.</summary>
    public void RemoveChip()
    {
        if (Disabled.Value || !Removable.Value) return;
        parent?.RemoveChip(this);
        OnRemoved?.Invoke(this);
    }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        parent = Use(DnetChipList.Current);
        selected = new Signal<bool>(Selected.Value);   // Build is untracked: a snapshot
        Id = parent?.AddChip(this) ?? 0;
        OnCleanup(() => parent?.RemoveChip(this));

        // A new Selected value from the parent is applied like OnParametersSet does.
        var first = true;
        new Effect(() =>
        {
            var value = Selected.Value;
            if (first) { first = false; return; }
            selected.Value = value;
        });

        void Toggle()
        {
            if (Disabled.Value || !SelectThisChip(!selected.Peek())) return;
            parent?.ChipClicked(this);
        }

        string IconStyle() => "--_icon-scale:" + IconSize() + ";background-size:" + IconSize();

        return Div(
            Class(() => "dnet-chip dnet-standard-chip dnet-chip-with-trailing-icon dnet-chip-size-" + SizeClass(ChipSize.Value)),
            Attr("style", ChipStyle),
            Attr("role", "button"),
            Attr("tabindex", () => Disabled.Value ? "-1" : "0"),
            Attr("aria-pressed", () => selected.Value ? "true" : "false"),
            Attr("aria-disabled", () => Disabled.Value ? "true" : null),   // Blazor writes aria-disabled="" (ADR-0007)
            Splat(Attributes),
            Html.OnClick(Toggle),
            OnKeyDown(e => { if (e.Key is "Enter" or " ") Toggle(); }),
            ChildContent is not null
                ? ChildContent
                : Div(Style("display:flex;align-items:center;"),
                    When(() => !string.IsNullOrEmpty(AvatarIcon.Value), () =>
                        Div(Class("dnet-chips-icon-wrapper dnet-m-r-5"),
                            Span(Attr("style", IconStyle), Class(() => "dnet-chips-icon " + AvatarIcon.Value)))),
                    Span(Value ?? string.Empty)),
            When(() => Removable.Value, () =>
                Html.Button(Type("button"), Disabled(() => Disabled.Value),
                    On("click", RemoveChip, ListenerFlags.StopPropagation),
                    Class("dnet-chip-remove dnet-chip-trailing-icon"),
                    Attr("aria-label", () => localizer["Chips.Remove"]),
                    Div(Class("dnet-chips-icon-wrapper"),
                        Span(Attr("style", IconStyle),
                            Class(() => "dnet-chips-icon " + (string.IsNullOrEmpty(RemoveIcon.Value) ? "dnet-chips-icon-remove" : RemoveIcon.Value)))))));
    }

    // Inline colours only when the caller sets them (pitfall 1: no appearance defaults inline).
    private string? ChipStyle()
    {
        var isSelected = selected.Value;
        var background = isSelected ? BackgroungColorSelected.Value : BackgroungColor.Value;
        var color = isSelected ? ColorSelected.Value : Color.Value;
        var style = DnetClasses.Join(
            string.IsNullOrEmpty(background) ? null : "background-color:" + background + ";",
            string.IsNullOrEmpty(color) ? null : "color:" + color + ";");
        return style.Length == 0 ? null : style;
    }

    private string IconSize() => ChipSize.Value switch
    {
        Chips.ChipSize.Large => "1em",
        Chips.ChipSize.Medium => "1rem",
        Chips.ChipSize.ExtraSmall => "0.8em",
        _ => "0.875em",
    };

    internal static string SizeClass(ChipSize size) => size switch
    {
        Chips.ChipSize.Large => "lg",
        Chips.ChipSize.Medium => "md",
        Chips.ChipSize.ExtraSmall => "xs",
        _ => "sm",
    };
}
