using System;
using System.Linq;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Components.Stepper;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Stepper — port of samples/Dnet.Shared/Pages/Stepper.razor: a free horizontal stepper and a linear vertical one.</summary>
public sealed class StepperPage : Component
{
    private sealed record ProjectStage(int Index, string Title, string Heading, string Description, string Detail, string Checklist)
    {
        public Signal<bool> Completed { get; } = new(false);
    }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        ProjectStage[] stages =
        [
            new(0, "Details", "Start with a shared goal", "Create a focused brief before the team starts delivery.", "Refresh the customer experience", "Confirm the project goal, scope and success measures."),
            new(1, "Team", "Bring the right people together", "Give every part of the project a clear owner.", "Design, engineering and product", "Confirm an owner and invite the people responsible for delivery."),
            new(2, "Review", "Make the final checks", "Review the plan together and resolve any open questions.", "Ready for stakeholder review", "Review the brief, timeline and responsibilities with the team."),
            new(3, "Launch", "Share the plan", "The team has the context it needs to begin the next phase.", "Kickoff scheduled for Monday", "Share the approved plan and confirm the kickoff date."),
        ];
        var horizontalStep = new Signal<int>(1);
        var linearStep = new Signal<int>(1);

        var horizontal = new DnetStepper
        {
            Orientation = (int)StepperOrientation.Horizontal, Attributes = [Id("stepper-horizontal")],
            OnSelectionChange = change => horizontalStep.Value = change.Item1,
            ChildContent = new Slot(() => Spread(stages.Select(stage => (Content)new DnetStep
            {
                Label = new(() => s.Text(stage.Title)),
                ChildContent = new Slot(() => Div(Class("stepper-content"),
                    P(Class("stepper-kicker"), Text(() => s.Format("Common.ProjectBrief0", s.Text(stage.Title)))),
                    H3(Text(() => s.Display(stage.Heading))),
                    P(Class("demo-muted"), Text(() => s.Display(stage.Description))),
                    Div(Class("stepper-detail"), Span(Class("demo-info"), s.T("Chips.WebsiteLaunch")), Strong(Text(() => s.Display(stage.Detail)))))),
            }).ToArray())),
        };

        var linear = new DnetStepper
        {
            Orientation = (int)StepperOrientation.Vertical, Linear = true, Attributes = [Id("stepper-linear")],
            OnSelectionChange = change => linearStep.Value = change.Item1,
            ChildContent = new Slot(() => Spread(stages.Select(stage => (Content)new DnetStep
            {
                Completed = stage.Completed,
                StepHeaderTemplate = new Slot(() => Spread(
                    Div(Class("dnet-step-icon dnet-step-icon-state-number"), Span(Text(() => s.Display(stage.Index + 1)))),
                    Span(Class("stepper-custom-label"), Text(() => s.Display(stage.Title))))),
                ChildContent = new Slot(() => Div(Class("stepper-linear-content"),
                    P(Class("demo-muted"), Text(() => s.Display(stage.Checklist))),
                    new DnetInputCheckbox
                    {
                        Value = stage.Completed, Attributes = [Id("stepper-complete-" + (stage.Index + 1).ToString())],
                        ChildContent = s.TS("Stepper.MarkThisStageComplete"),
                    })),
            }).ToArray())),
        };

        Node Guide(string titleKey, string textKey) => Li(Strong(s.T(titleKey)), " ", s.T(textKey));

        return new DemoPage
        {
            Id = "demo-stepper",
            Title = () => s["Stepper.Stepper"],
            Category = () => s["Stepper.Navigation"],
            Description = () => s["Stepper.TurnALongerTaskIntoFocusedStagesWith"],
            Badge = () => s["Stepper.TwoOrientations"],
            ChildContent = new Slot(() => Div(Class("demo-stack"),
                new DemoCard
                {
                    Id = "stepper-horizontal-card",
                    Title = () => s["Stepper.PlanAProject"],
                    Eyebrow = () => s["Stepper.HorizontalFreeNavigation"],
                    Description = () => s["Stepper.MoveBetweenStagesToReviewAProjectBrief"],
                    ChildContent = new Slot(() => Spread(
                        Div(Class("stepper-scroll"), Attr("tabindex", "0"), Attr("aria-label", () => s["Stepper.ProjectWorkflowScrollHorizontallyOnSmallerScreens"]),
                            Div(Class("stepper-horizontal-stage"), horizontal)),
                        Div(Class("demo-actions"),
                            new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined, OnClick = () => horizontal.GoToStep(horizontalStep.Peek() - 1),
                                Attributes = [Id("stepper-horizontal-back"), Disabled(() => horizontalStep.Value == 1)], ChildContent = s.TS("Stepper.PreviousStage"),
                            },
                            new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined, OnClick = () => horizontal.GoToStep(horizontalStep.Peek() + 1),
                                Attributes = [Id("stepper-horizontal-next"), Disabled(() => horizontalStep.Value == stages.Length)], ChildContent = s.TS("Stepper.NextStage"),
                            }))),
                    Footer = new Slot(() => Span(Id("stepper-horizontal-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.Stage0Of12", horizontalStep.Value, stages.Length, s.Text(stages[horizontalStep.Value - 1].Title))))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "stepper-linear-card",
                        Title = () => s["Stepper.LaunchChecklist"],
                        Eyebrow = () => s["Stepper.VerticalLinearNavigation"],
                        Description = () => s["Stepper.CompleteTheCurrentStageBeforeMovingForwardEarlier"],
                        ChildContent = new Slot(() => Spread(
                            linear,
                            Div(Class("stepper-linear-actions"),
                                new DnetButton
                                {
                                    Variant = DnetButtonVariant.Outlined, OnClick = () => linear.GoToStep(linearStep.Peek() - 1),
                                    Attributes = [Id("stepper-linear-back"), Disabled(() => linearStep.Value == 1)], ChildContent = s.TS("Stepper.Back"),
                                },
                                new DnetButton
                                {
                                    OnClick = () => linear.GoToStep(linearStep.Peek() + 1),
                                    Attributes = [Id("stepper-linear-next"),
                                        Disabled(() => linearStep.Value == stages.Length || !stages[linearStep.Value - 1].Completed.Value)],
                                    ChildContent = s.TS("Stepper.Continue"),
                                }))),
                        Footer = new Slot(() => Span(Id("stepper-linear-value"), Attr("role", "status"),
                            Text(() => s.Format("Common.0Of1StagesCompleteCurrent2", stages.Count(stage => stage.Completed.Value), stages.Length,
                                s.Text(stages[linearStep.Value - 1].Title))))),
                    },
                    new DemoCard
                    {
                        Id = "stepper-guide",
                        Title = () => s["Stepper.AClearPathToLaunch"],
                        Description = () => s["Stepper.AWorkflowCanSupportExplorationAndStillMake"],
                        ChildContent = new Slot(() => Spread(
                            El("ol", Class("demo-bullets"),
                                Guide("Stepper.Details", "Stepper.AgreeOnTheOutcomeAndProjectScope"),
                                Guide("Stepper.Team", "Stepper.ConfirmOwnershipAndCollaborators"),
                                Guide("Stepper.Review", "Stepper.CheckTheBriefAndGatherApproval"),
                                Guide("Stepper.Launch", "Stepper.ShareThePlanAndBeginDelivery")),
                            Div(Class("demo-preview"), Span(Class("demo-info"), s.T("Stepper.TryTheLinearExample")),
                                P(Class("demo-muted"), s.T("Stepper.CompleteDetailsToEnableContinueThenReturnTo"))))),
                    }))),
        }.Render();
    }
}
