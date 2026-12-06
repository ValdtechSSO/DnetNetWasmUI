using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.ExpansionPanel;

/// <summary>
/// One collapsible section of a <see cref="DnetExpansionPanel"/>: a header button with
/// <c>aria-expanded</c> and a region that stays mounted while hidden. Port of Dnet.Blazor's
/// <c>DnetExpansionPanelItem</c>.
/// </summary>
public sealed class DnetExpansionPanelItem : Component
{
    private readonly Signal<bool> expanded = new(false);
    private DnetExpansionPanel? parent;

    /// <summary>The section content.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Replaces the whole header (title, description and indicator).</summary>
    public Slot? ItemHeaderTemplate { get; set; }

    /// <summary>The header title.</summary>
    public Prop<string?> Title { get; set; } = (string?)null;

    /// <summary>Header title content; wins over <see cref="Title"/>.</summary>
    public Slot? TitleContent { get; set; }

    /// <summary>The header description.</summary>
    public Prop<string?> Description { get; set; } = (string?)null;

    /// <summary>Header description content; wins over <see cref="Description"/>.</summary>
    public Slot? DescriptionContent { get; set; }

    /// <summary>Declared for API compatibility; Dnet.Blazor does not use it either.</summary>
    public int Order { get; set; }

    /// <summary>Whether the header ignores the user.</summary>
    public Prop<bool> Disabled { get; set; } = false;

    /// <summary>Hides the expand indicator.</summary>
    public Prop<bool> HideToggle { get; set; } = false;

    /// <summary>Whether the item keeps its elevation (<c>dnet-elevation-z</c> when false).</summary>
    public Prop<bool> AccordionShadow { get; set; } = true;

    internal int Id { get; private set; }

    /// <summary>Whether the item is expanded.</summary>
    public bool IsExpanded() => expanded.Peek();

    /// <summary>Expands or collapses the item; false when disabled or already in that state.</summary>
    public bool Expand(bool newValue)
    {
        if (Disabled.Value || expanded.Peek() == newValue) return false;
        expanded.Value = newValue;
        return true;
    }

    /// <inheritdoc />
    protected override Node Build()
    {
        parent = Use(DnetExpansionPanel.Current);
        Id = parent?.Add(this) ?? 0;
        OnCleanup(() => parent?.Remove(this));
        var contentId = UseId("dnet-expansion-");

        return Div(
            Class(() => DnetClasses.Join("dnet-expansion-panel",
                DnetClasses.When(parent is not null && parent.ExpansionPanelDisplayMode.Value == ExpansionPanelDisplayMode.Spacing && expanded.Value,
                    "dnet-expanded dnet-expansion-panel-spacing"),
                DnetClasses.When(!AccordionShadow.Value, "dnet-elevation-z"))),
            Splat(Attributes),
            Html.Button(Type("button"), Class("dnet-expansion-panel-header"),
                OnClick(() =>
                {
                    if (Disabled.Value || parent is null) return;
                    Expand(!expanded.Peek());
                    parent.CloseLastOpenedPanel(this);
                }),
                Disabled(() => Disabled.Value),
                Attr("aria-expanded", () => expanded.Value ? "true" : "false"),
                Attr("aria-controls", contentId),
                ItemHeaderTemplate is not null
                    ? ItemHeaderTemplate
                    : Spread(
                        Div(Class("dnet-content"),
                            Div(Class("dnet-expansion-panel-header-title"), TitleContent is not null ? TitleContent : Text(() => Title.Value ?? "")),
                            Div(Class("dnet-expansion-panel-header-description"), DescriptionContent is not null ? DescriptionContent : Text(() => Description.Value ?? ""))),
                        When(() => !HideToggle.Value, () => Span(Class("dnet-expansion-indicator"))))),
            Div(Id(contentId), Class("dnet-expansion-panel-content"), Attr("role", "region"),
                Attr("hidden", () => expanded.Value ? null : ""),
                Div(Class("dnet-expansion-panel-body"), ChildContent is null ? Spread() : ChildContent)));
    }
}
