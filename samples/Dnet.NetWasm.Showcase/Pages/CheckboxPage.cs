using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Checkbox — port of samples/Dnet.Shared/Pages/CheckBox.razor.</summary>
public sealed class CheckboxPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var product = new Signal<bool>(true);
        var research = new Signal<bool>(false);
        var security = new Signal<bool>(true);
        string Optional() => (product.Value, research.Value) switch
        {
            (true, true) => "Product updates and research invitations",
            (true, false) => "Product updates",
            (false, true) => "Research invitations",
            _ => "No optional communications",
        };

        return new DemoPage
        {
            Id = "demo-checkbox",
            Title = () => s["CheckBox.Checkbox"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["CheckBox.LetPeopleChooseSeveralIndependentOptionsWithA"],
            Badge = () => s["Chips.MultipleChoices"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "checkbox-preferences", Title = () => s["CheckBox.CommunicationPreferences"], Description = () => s["CheckBox.ChooseTheUpdatesYouWouldLikeToReceive"],
                    ChildContent = new Slot(() => El("fieldset", Class("checkbox-options"),
                        El("legend", s.T("CheckBox.KeepInTouch")),
                        Div(Class("demo-option-row"), new DnetInputCheckbox { Value = product, Attributes = [Id("checkbox-product")], ChildContent = s.TS("CheckBox.ProductUpdates") }),
                        P(Class("demo-info"), s.T("CheckBox.NewFeaturesAndImprovementsDeliveredOccasionally")),
                        Div(Class("demo-option-row"), new DnetInputCheckbox { Value = research, Attributes = [Id("checkbox-research")], ChildContent = s.TS("CheckBox.ResearchInvitations") }),
                        P(Class("demo-info"), s.T("CheckBox.HelpShapeTheNextReleaseBySharingYour")),
                        Div(Class("demo-option-row"), new DnetInputCheckbox { Value = security, Disabled = true, TextPlacedBefore = true, Attributes = [Id("checkbox-security")], ChildContent = s.TS("CheckBox.SecurityAlerts") }),
                        P(Class("demo-info"), s.T("CheckBox.RequiredAccountNoticesAreAlwaysEnabled")))),
                    Footer = new Slot(() => Span(Id("checkbox-count"), Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.0Of3PreferencesEnabled", (product.Value ? 1 : 0) + (research.Value ? 1 : 0) + 1)))),
                },
                new DemoCard
                {
                    Title = () => s["CheckBox.YourPreferences"], Description = () => s["CheckBox.IndependentChoicesCanBeCombinedSelectingOneDoes"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("demo-preview"),
                            Span(Class("demo-info"), s.T("CheckBox.OptionalCommunications")),
                            P(Class("demo-value"), Text(() => s.Display(Optional()))),
                            Span(Class("demo-muted"), s.T("CheckBox.SecurityAlertsRemainEnabledForYourAccount"))),
                        Ul(Class("demo-bullets"),
                            Li(s.T("CheckBox.ClickALabelOrUseSpaceToChange")),
                            Li(s.T("CheckBox.DisabledOptionsExplainASettingThatCannotBe")),
                            Li(s.T("CheckBox.UseCheckboxesWhenMoreThanOneAnswerCan"))))),
                })),
        }.Render();
    }
}
