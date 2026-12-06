using System;
using System.Globalization;
using System.Linq;
using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Components.DynamicStepper;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/DynamicStepper — port of samples/Dnet.Shared/Pages/DynamicStepper.razor: a ten-stage release workflow with options.</summary>
public sealed class DynamicStepperPage : Component
{
    private sealed record ReleaseStage(int Index, string Title, string Heading, string Description, string Owner);

    private static readonly ReleaseStage[] Stages =
    [
        new(0, "Brief", "Define the outcome", "Agree on the audience, the problem and the result this release should deliver.", "Product"),
        new(1, "Research", "Understand the context", "Bring customer insight and the current experience into the project brief.", "Research"),
        new(2, "Scope", "Choose the right work", "Decide what belongs in this release and what can follow later.", "Product and engineering"),
        new(3, "Design", "Shape the experience", "Turn the agreed scope into a clear flow the team can evaluate.", "Design"),
        new(4, "Review", "Get the team aligned", "Review the proposed experience and resolve open questions before delivery.", "Project team"),
        new(5, "Build", "Bring the plan to life", "Implement the agreed experience with regular checkpoints along the way.", "Engineering"),
        new(6, "Test", "Check the complete journey", "Verify the key paths and make sure the release is ready for customers.", "Quality assurance"),
        new(7, "Approve", "Confirm release readiness", "Gather the final approval and confirm that the team is ready to publish.", "Release owner"),
        new(8, "Release", "Share the finished work", "Publish the release and give the team the context they need to support it.", "Operations"),
        new(9, "Learn", "Close the feedback loop", "Review the launch, capture what changed and plan the next improvement.", "Project team"),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var selectedStep = new Signal<int>(1);
        var showButtons = new Signal<bool>(true);
        var locked = new Signal<bool>(false);

        var stepper = new DnetDynamicStepper
        {
            ShowButtons = new(() => showButtons.Value),
            Editable = new(() => !locked.Value),
            OnSelectionChange = change => selectedStep.Value = change.Item1,
            ChildContent = new Slot(() => Spread(Stages.Select(stage => (Content)new DnetDynamicStep
            {
                Label = new(() => s.Text(stage.Title)),
                ChildContent = new Slot(() => Div(Class("dynamic-stepper-content"),
                    Span(Class("dynamic-stepper-kicker"), Text(() => s.Format("Common.ReleaseWorkflowStage0", stage.Index + 1))),
                    H3(Text(() => s.Display(stage.Heading))),
                    P(Class("demo-muted"), Text(() => s.Display(stage.Description))),
                    Div(Class("dynamic-stepper-owner"), Span(Class("demo-info"), s.T("DynamicStepper.ResponsibleTeam")), Strong(Text(() => s.Display(stage.Owner)))))),
            }).ToArray())),
        };

        return new DemoPage
        {
            Id = "demo-dynamic-stepper",
            Title = () => s["DynamicStepper.DynamicStepper"],
            Category = () => s["Stepper.Navigation"],
            Description = () => s["DynamicStepper.KeepALongerWorkflowCompactTheVisibleSteps"],
            Badge = () => s["DynamicStepper.10Stages"],
            ChildContent = new Slot(() => Div(Class("demo-stack"),
                new DemoCard
                {
                    Id = "dynamic-stepper-workflow",
                    Title = () => s["DynamicStepper.FromBriefToRelease"],
                    Eyebrow = () => s["DynamicStepper.AdaptiveStepWindow"],
                    Description = () => s["DynamicStepper.UseNextAndPreviousOrChooseAVisible"],
                    ChildContent = new Slot(() => Div(Class("dnet-app-dstepper-container dynamic-stepper-stage"), stepper)),
                    Footer = new Slot(() => Div(Class("dynamic-stepper-progress"),
                        Span(Id("dynamic-stepper-value"), Attr("role", "status"),
                            Text(() => s.Format("Common.Stage0Of12", selectedStep.Value, Stages.Length, s.Text(Stages[selectedStep.Value - 1].Title)))),
                        El("progress", Attr("value", () => selectedStep.Value.ToString(CultureInfo.InvariantCulture)),
                            Attr("max", Stages.Length.ToString(CultureInfo.InvariantCulture)),
                            Attr("aria-label", () => s["DynamicStepper.CurrentWorkflowPosition"])))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "dynamic-stepper-options",
                        Title = () => s["DynamicStepper.NavigationOptions"],
                        Description = () => s["DynamicStepper.ExploreHowTheSameWorkflowRespondsToDifferent"],
                        ChildContent = new Slot(() => Spread(
                            Div(Class("demo-option-row"), new DnetInputCheckbox
                            {
                                Value = showButtons, Attributes = [Id("dynamic-stepper-show-buttons")], ChildContent = s.TS("DynamicStepper.ShowPreviousAndNext"),
                            }),
                            Div(Class("demo-option-row"), new DnetInputCheckbox
                            {
                                Value = locked, Attributes = [Id("dynamic-stepper-lock")], ChildContent = s.TS("DynamicStepper.LockTheCurrentStage"),
                            }),
                            P(Id("dynamic-stepper-options-value"), Class("demo-info"), Attr("role", "status"),
                                Text(() => s.Display(locked.Value ? "Navigation is locked at the current stage." : "Navigation is available between stages."))))),
                    },
                    new DemoCard
                    {
                        Id = "dynamic-stepper-guide",
                        Title = () => s["DynamicStepper.ACompactViewOfALongerJourney"],
                        Description = () => s["DynamicStepper.ASlidingStepWindowKeepsTheCurrentStage"],
                        ChildContent = new Slot(() => Ul(Class("demo-bullets"),
                            Li(s.T("DynamicStepper.TheHeaderShowsAsManyStagesAsThe")),
                            Li(s.T("DynamicStepper.MovingNearAnEdgeRevealsTheNextPart")),
                            Li(s.T("DynamicStepper.PreviousAndNextBecomeUnavailableAtTheFirst")))),
                    }))),
        }.Render();
    }
}
