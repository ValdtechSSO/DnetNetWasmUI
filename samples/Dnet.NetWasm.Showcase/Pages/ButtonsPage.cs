using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.SlideToggle;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Buttons — port of samples/Dnet.Shared/Pages/Buttons.razor (same structure, ids and classes).</summary>
public sealed class ButtonsPage : Component
{
    private static readonly (DnetButtonSize Value, string Key, string Label, int Height, int Padding, int Icon, int Gap)[] Sizes =
    [
        (DnetButtonSize.Small, "small", "Small", 32, 12, 20, 4),
        (DnetButtonSize.Medium, "medium", "Medium", 40, 16, 20, 8),
        (DnetButtonSize.Large, "large", "Large", 56, 24, 24, 8),
    ];

    private static readonly (string Key, string Label)[] Shapes = [("round", "Pill"), ("soft", "Soft"), ("square", "Square")];

    private const string UsageExample = "<DnetButton Size=\"DnetButtonSize.Large\">\n    <template slot=\"IconContent\">\n        <svg viewBox=\"0 0 24 24\" fill=\"none\">\n            <path d=\"M12 5v14M5 12h14\"\n                  stroke=\"currentColor\" />\n        </svg>\n    </template>\n    Common button\n</DnetButton>";

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var disabled = new Signal<bool>(false);
        var clicks = new Signal<int>(0);
        void Increment() => clicks.Value++;

        static Node PlusIcon() => SvgEl("svg", Attr("viewBox", "0 0 24 24"), Attr("fill", "none"), Attr("aria-hidden", "true"), Attr("focusable", "false"),
            SvgEl("path", Attr("d", "M12 5v14M5 12h14"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.8"), Attr("stroke-linecap", "round")));

        Node SizeCard((DnetButtonSize Value, string Key, string Label, int Height, int Padding, int Icon, int Gap) size)
        {
            var groups = new Content[Shapes.Length];
            for (var i = 0; i < Shapes.Length; i++)
            {
                var shape = Shapes[i];
                groups[i] = Div(Class("button-shape-group"),
                    H4(Text(() => s.Text(shape.Label))),
                    Div(Class("button-shape-examples"),
                        new DnetButton
                        {
                            Size = size.Value,
                            Attributes = [Id("button-" + size.Key + "-" + shape.Key + "-text"), Class("button-example button-shape-" + shape.Key), Disabled(() => disabled.Value)],
                            ChildContent = new Slot(() => Text(() => s["Buttons.CommonButton"])),
                        },
                        new DnetButton
                        {
                            Size = size.Value,
                            Attributes = [Id("button-" + size.Key + "-" + shape.Key), Class("button-example button-shape-" + shape.Key), Disabled(() => disabled.Value)],
                            IconContent = new Slot(() => PlusIcon()),
                            ChildContent = new Slot(() => Text(() => s["Buttons.CommonButton"])),
                        }));
            }

            return Section(Class("button-size-card"), Attr("aria-labelledby", "button-size-" + size.Key),
                Div(Class("button-size-description"),
                    Span(Class("button-size-height"), Text(() => s.Display(size.Height)), " ", Span(Text(() => s["Buttons.Px"]))),
                    H3(Id("button-size-" + size.Key), Text(() => s.Text(size.Label))),
                    P(Text(() => s.Format("Common.0PxPadding", size.Padding)), Br(), Text(() => s.Format("Common.0PxIcon1PxGap", size.Icon, size.Gap)))),
                Div(Class("button-shape-grid"), Spread(groups)));
        }

        var sizeCards = new Content[Sizes.Length];
        for (var i = 0; i < Sizes.Length; i++) sizeCards[i] = SizeCard(Sizes[i]);

        return Main(Id("button-showcase"), Class("button-showcase"),
            Header(Class("button-showcase-header"),
                Div(
                    P(Class("button-eyebrow"), Text(() => s["Buttons.ComponentsActions"])),
                    H1(Text(() => s["Buttons.Buttons"])),
                    P(Class("button-introduction"), Text(() => s["Common.PrimaryActionsAreFilledSecondaryActionsUseAnOutline"]))),
                Span(Class("button-default-badge"), Text(() => s["Buttons.FilledMediumPillByDefault"]))),
            Section(Class("button-interaction-card button-variant-card"), Attr("aria-labelledby", "button-variant-title"),
                P(Class("button-card-eyebrow"), Text(() => s["Buttons.ActionHierarchy"])),
                H2(Id("button-variant-title"), Text(() => s["Buttons.MakeTheNextActionClear"])),
                P(Text(() => s["Buttons.UseAFilledButtonForTheMainTask"])),
                Div(Class("button-interaction-actions"),
                    new DnetButton { Attributes = [Id("button-variant-filled")], OnClick = Increment, ChildContent = new Slot(() => Text(() => s["Buttons.PrimaryAction"])) },
                    new DnetButton { Attributes = [Id("button-variant-outlined")], Variant = DnetButtonVariant.Outlined, OnClick = Increment, ChildContent = new Slot(() => Text(() => s["Buttons.SecondaryAction"])) })),
            Section(Class("button-gallery"), Attr("aria-labelledby", "button-gallery-title"),
                Div(Class("button-gallery-header"),
                    Div(H2(Id("button-gallery-title"), Text(() => s["Buttons.SizeAndShape"])), P(Text(() => s["Buttons.EachExampleUsesTheSameLabelWithAnd"]))),
                    Div(Class("button-disable-control"),
                        new DnetSlideToggle { Value = disabled, Attributes = [Id("button-disable-toggle")], ChildContent = new Slot(() => Text(() => s["Buttons.DisableExamples"])) })),
                Spread(sizeCards)),
            Div(Class("button-details-grid"),
                Section(Class("button-interaction-card"), Attr("aria-labelledby", "button-interaction-title"),
                    P(Class("button-card-eyebrow"), Text(() => s["Buttons.TryIt"])),
                    H2(Id("button-interaction-title"), Text(() => s["Buttons.ReadyForAnAction"])),
                    P(Text(() => s["Buttons.TheDefaultButtonUsesTheMediumSizeActivate"])),
                    Div(Class("button-interaction-actions"),
                        new DnetButton { Attributes = [Id("button-click-demo"), Class("button-example")], OnClick = Increment, ChildContent = new Slot(() => Text(() => s["Buttons.TryAButton"])) },
                        new DnetButton { Attributes = [Id("button-disabled-demo"), Class("button-example"), Disabled()], OnClick = Increment, ChildContent = new Slot(() => Text(() => s["Slider.Disabled"])) }),
                    Div(Class("button-action-count"),
                        Span(Text(() => s["Buttons.ActionsCompleted"])),
                        El("output", Id("button-click-count"), Attr("role", "status"), Attr("aria-live", "polite"), Text(() => s.Display(clicks.Value))))),
                Section(Class("button-code-card"), Attr("aria-labelledby", "button-code-title"),
                    Div(Class("button-code-header"),
                        Div(P(Class("button-card-eyebrow"), Text(() => s["Buttons.Usage"])), H2(Id("button-code-title"), Text(() => s["Buttons.AddALeadingIcon"]))),
                        Span(Class("button-code-language"), "C# / .nwui")),
                    Pre(Code(UsageExample)),
                    P(Text(() => s["Buttons.TheIconFollowsTheSelectedSizeCornerShapes"]), " ", Code("--dnet-btn-radius"), "."))));
    }

    private static Element H4(params Content[] content) => El("h4", content);
}
