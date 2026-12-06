using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ExpansionPanel;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Expansion — port of samples/Dnet.Shared/Pages/Expansion.razor.</summary>
public sealed class ExpansionPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var faqStatus = new Signal<string>("Choose a question to read its answer.");
        var preferenceStatus = new Signal<string>("No preference is open.");

        DnetExpansionPanelItem Item(string title, string description, Content answer, bool disabled = false) => new()
        {
            Title = new(() => s[title]), Description = new(() => s[description]), Disabled = disabled,
            ChildContent = new Slot(() => Div(Class("expansion-answer"), answer)),
        };

        var faq = new DnetExpansionPanel
        {
            Attributes = [Id("expansion-faq")],
            ExpansionPanelDisplayMode = ExpansionPanelDisplayMode.Spacing,
            OnExpandedChanged = panel => faqStatus.Value = panel.Title.Value + ": " + (panel.IsExpanded() ? "expanded" : "collapsed") + ".",
            ChildContent = new Slot(() => Spread(
                Item("Expansion.InviteYourTeam", "Expansion.Members", Spread(P(s.T("Expansion.InviteCollaboratorsFromTheMembersSectionOfYour")),
                    Ul(Class("demo-bullets"), Li(s.T("Expansion.EditorsCanContributeToProjectWork")), Li(s.T("Expansion.ViewersCanFollowProgressAndReadSharedUpdates"))))),
                Item("Expansion.ChangeYourPlan", "Expansion.Billing", P(s.T("Expansion.WorkspaceOwnersCanReviewPlansFromBillingYour"))),
                Item("Expansion.KeepFilesOrganized", "Expansion.Files", P(s.T("Expansion.GroupRelatedResourcesByProjectAndUseClear"))),
                Item("Expansion.ManageNotifications", "Expansion.Preferences", P(s.T("Expansion.ChooseTheProjectUpdatesYouWantToReceive"))))),
        };

        void ExpandAll(bool expand)
        {
            faq.ExpandAll(expand);
            faqStatus.Value = expand ? "All four answers are expanded." : "All answers are collapsed.";
        }

        return new DemoPage
        {
            Id = "demo-expansion",
            Title = () => s["Expansion.ExpansionPanels"],
            Category = () => s["Expansion.Disclosure"],
            Description = () => s["Expansion.RevealSupportingDetailsWhenTheyAreNeededWhile"],
            Badge = () => s["Expansion.MultipleOrSingleOpen"],
            ChildContent = new Slot(() => Div(Class("demo-stack"),
                new DemoCard
                {
                    Id = "expansion-faq-card", Title = () => s["Expansion.WorkspaceQuestions"], Eyebrow = () => s["Expansion.MultiplePanels"],
                    Description = () => s["Expansion.OpenSeveralAnswersAtOnceOrUseThe"],
                    ChildContent = new Slot(() => Spread(
                        Div(Class("demo-actions expansion-actions"),
                            new DnetButton { Variant = DnetButtonVariant.Outlined, Attributes = [Id("expansion-expand-all")], OnClick = () => ExpandAll(true), ChildContent = s.TS("Tree.ExpandAll") },
                            new DnetButton { Variant = DnetButtonVariant.Outlined, Attributes = [Id("expansion-collapse-all")], OnClick = () => ExpandAll(false), ChildContent = s.TS("Tree.CollapseAll") }),
                        faq)),
                    Footer = new Slot(() => Span(Id("expansion-faq-value"), Attr("role", "status"), Text(() => s.Display(faqStatus.Value)))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "expansion-single-card", Title = () => s["Expansion.AccountPreferences"], Eyebrow = () => s["Expansion.OnePanelAtATime"],
                        Description = () => s["Expansion.OpeningAPreferenceClosesThePreviousOneRestricted"],
                        ChildContent = new Slot(() => Spread(
                            new DnetExpansionPanel
                            {
                                Attributes = [Id("expansion-single")], Multi = false,
                                OnExpandedChanged = panel => preferenceStatus.Value = panel.IsExpanded() ? "Open preference: " + panel.Title.Value + "." : "No preference is open.",
                                ChildContent = new Slot(() => Spread(
                                    Item("Expansion.Profile", "Expansion.Personal", P(s.T("Expansion.YourNameAndProfilePhotoHelpColleaguesRecognize"))),
                                    Item("Expansion.Security", "Expansion.Access", P(s.T("Expansion.ReviewActiveSessionsAndKeepYourSignIn"))),
                                    Item("Expansion.AdvancedAccess", "Expansion.Restricted", P(s.T("Expansion.ThisSettingIsManagedByYourAdministrator")), disabled: true))),
                            },
                            P(Id("expansion-single-value"), Class("demo-info expansion-preference-status"), Attr("role", "status"), Text(() => s.Display(preferenceStatus.Value))))),
                    },
                    new DemoCard
                    {
                        Id = "expansion-guide", Title = () => s["Expansion.DetailsAtTheRightMoment"], Description = () => s["Expansion.UseExpansionPanelsForRelatedInformationThatDoes"],
                        ChildContent = new Slot(() => Ul(Class("demo-bullets"),
                            Li(s.T("Expansion.AllowSeveralPanelsWhenPeopleNeedToCompare")),
                            Li(s.T("Expansion.UseASingleOpenPanelForAFocused")),
                            Li(s.T("Expansion.KeepTitlesSpecificSoTheContentIsEasy")))),
                    }))),
        }.Render();
    }
}
