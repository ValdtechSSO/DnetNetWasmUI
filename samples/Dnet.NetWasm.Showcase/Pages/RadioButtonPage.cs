using Dnet.NetWasm.Components.RadioButton;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/RadioButton — port of samples/Dnet.Shared/Pages/RadioButton.razor.</summary>
public sealed class RadioButtonPage : Component
{
    private enum DeliveryMethod { Standard, Express, Collection }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var delivery = new Signal<DeliveryMethod>(DeliveryMethod.Standard);
        string Label() => delivery.Value == DeliveryMethod.Express ? "Express delivery" : "Standard delivery";
        string Description() => delivery.Value == DeliveryMethod.Express ? "Next business day · €9.00" : "3–5 business days · Free";

        DnetInputRadioButton<DeliveryMethod> Radio(DeliveryMethod value, string key, string id, bool disabled = false, bool before = false) => new()
        {
            Name = "delivery-method", Value = value, Disabled = disabled, TextPlacedBefore = before, Attributes = [Id(id)], ChildContent = s.TS(key),
        };

        return new DemoPage
        {
            Id = "demo-radio-button",
            Title = () => s["RadioButton.RadioButton"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["RadioButton.PresentASmallSetOfAlternativesAndLet"],
            Badge = () => s["RadioButton.SingleChoice"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "radio-delivery", Title = () => s["RadioButton.ChooseADeliveryOption"], Description = () => s["RadioButton.CompareTheAvailableMethodsSelectingAnotherOptionUpdates"],
                    ChildContent = new Slot(() => El("fieldset", Class("radio-options"),
                        El("legend", s.T("RadioButton.DeliveryMethod")),
                        new DnetInputRadioGroup<DeliveryMethod>
                        {
                            Name = "delivery-method",
                            Value = WrapNullable(delivery),
                            ChildContent = new Slot(() => Spread(
                                Div(Class("demo-option-row"), Radio(DeliveryMethod.Standard, "RadioButton.StandardDelivery", "radio-standard")),
                                P(Class("demo-info"), s.T("RadioButton.ArrivesIn35BusinessDaysFree")),
                                Div(Class("demo-option-row"), Radio(DeliveryMethod.Express, "RadioButton.ExpressDelivery", "radio-express")),
                                P(Class("demo-info"), s.T("RadioButton.ArrivesTheNextBusinessDay900")),
                                Div(Class("demo-option-row"), Radio(DeliveryMethod.Collection, "RadioButton.CollectInStore", "radio-collection", disabled: true, before: true)),
                                P(Class("demo-info"), s.T("RadioButton.CurrentlyUnavailableForThisOrder")))),
                        })),
                    Footer = new Slot(() => Span(Id("radio-selected"), Class("demo-value"), Attr("role", "status"), Text(() => s.Format("Common.Selected0", s.Text(Label()))))),
                },
                new DemoCard
                {
                    Title = () => s["RadioButton.DeliverySummary"], Description = () => s["RadioButton.ASingleValueRepresentsTheChoiceForThe"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("demo-preview"), Attr("role", "status"),
                            Span(Class("demo-info"), s.T("RadioButton.YourDelivery")),
                            P(Class("demo-value"), Text(() => s.Display(Label()))),
                            Span(Class("demo-muted"), Text(() => s.Display(Description())))),
                        Ul(Class("demo-bullets"),
                            Li(s.T("RadioButton.ClickAnOptionOrItsLabelToSelect")),
                            Li(s.T("RadioButton.ChooseOneOptionFromTheGroupAtA")),
                            Li(s.T("RadioButton.UseRadioButtonsWhenAllAlternativesShouldBe"))))),
                })),
        }.Render();
    }

    // Signal<T?> for a value type is Signal<T>: the group binds the page's signal directly.
    private static Signal<DeliveryMethod> WrapNullable(Signal<DeliveryMethod> signal) => signal;
}
