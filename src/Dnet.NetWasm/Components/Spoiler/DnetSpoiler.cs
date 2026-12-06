using System;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Spoiler;

/// <summary>
/// A height-limited preview with an automatic expand/collapse control. Port of Dnet.Blazor's
/// <c>DnetSpoiler</c>: the same <c>&lt;dnet-spoiler&gt;</c> custom element measures the content, hides the
/// toggle when nothing overflows and makes off-screen controls inert while collapsed. Load
/// <c>_content/Dnet.NetWasm/assets/dnet.mjs</c> for that behaviour.
/// </summary>
public sealed class DnetSpoiler : Component
{
    /// <summary>The visible height, in pixels, when collapsed. Zero hides the entire preview.</summary>
    public Prop<int> MaxHeight { get; set; } = 100;

    /// <summary>The controlled expanded state (<c>@bind-Expanded</c>). When null, <see cref="DefaultExpanded"/> applies.</summary>
    public Signal<bool>? Expanded { get; set; }

    /// <summary>Raised with the new state when the user toggles the content.</summary>
    public Action<bool>? ExpandedChanged { get; set; }

    /// <summary>The initial state when <see cref="Expanded"/> is omitted.</summary>
    public bool DefaultExpanded { get; set; }

    /// <summary>The label of the button that reveals the content. Defaults to the localized "Show more".</summary>
    public Prop<string?> ShowLabel { get; set; } = (string?)null;

    /// <summary>The label of the button that collapses the content. Defaults to the localized "Show less".</summary>
    public Prop<string?> HideLabel { get; set; } = (string?)null;

    /// <summary>The accessible name of the content region. Omit it to avoid adding a region landmark.</summary>
    public Prop<string?> AriaLabel { get; set; } = (string?)null;

    /// <summary>An optional accessible label for the collapsed state's button.</summary>
    public Prop<string?> ShowAriaLabel { get; set; } = (string?)null;

    /// <summary>An optional accessible label for the expanded state's button.</summary>
    public Prop<string?> HideAriaLabel { get; set; } = (string?)null;

    /// <summary>The content. It stays mounted when collapsed.</summary>
    public Slot? ChildContent { get; set; }

    /// <inheritdoc />
    protected override Node Build()
    {
        var localizer = DnetLocalization.Resolve();
        var expanded = Expanded ?? new Signal<bool>(DefaultExpanded);
        var onChange = ExpandedChanged;
        var contentId = UseId("dnet-spoiler-");

        // The same argument checks as Dnet.Blazor's OnParametersSet.
        new Effect(() =>
        {
            if (MaxHeight.Value < 0) throw new ArgumentOutOfRangeException(nameof(MaxHeight), MaxHeight.Value, "MaxHeight cannot be negative.");
            if (ShowLabel.Value is { } show && string.IsNullOrWhiteSpace(show)) throw new ArgumentException("ShowLabel cannot be empty.", nameof(ShowLabel));
            if (HideLabel.Value is { } hide && string.IsNullOrWhiteSpace(hide)) throw new ArgumentException("HideLabel cannot be empty.", nameof(HideLabel));
        });

        return El("dnet-spoiler",
            DnetAttributes.CallerFirst(Attributes, () => "dnet-spoiler"),
            Attr("data-expanded", () => expanded.Value ? "true" : "false"),
            Attr("data-max-height", () => MaxHeight.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Div(Class("dnet-spoiler-viewport"), Id(contentId), Attr("tabindex", "-1"),
                Attr("role", () => string.IsNullOrWhiteSpace(AriaLabel.Value) ? null : "region"),
                Attr("aria-label", () => AriaLabel.Value),
                Div(Class("dnet-spoiler-body"), ChildContent is null ? Spread() : ChildContent)),
            Html.Button(Class("dnet-spoiler-toggle"), Type("button"), Attr("aria-controls", contentId),
                Attr("aria-expanded", () => expanded.Value ? "true" : "false"),
                Attr("aria-label", () => expanded.Value ? HideAriaLabel.Value : ShowAriaLabel.Value),
                OnClick(() =>
                {
                    var next = !expanded.Peek();
                    expanded.Value = next;
                    onChange?.Invoke(next);
                }),
                Text(() => expanded.Value
                    ? HideLabel.Value ?? localizer["Spoiler.ShowLess"]
                    : ShowLabel.Value ?? localizer["Spoiler.ShowMore"])));
    }
}
