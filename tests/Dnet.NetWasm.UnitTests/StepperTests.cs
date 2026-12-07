using Dnet.NetWasm.Components.Stepper;

namespace Dnet.NetWasm.UnitTests;

public class StepperTests
{
    private static DnetStepper Stepper(StepperOrientation orientation, bool linear, Action<Tuple<int, int>>? changed, params DnetStep[] steps) => new()
    {
        Orientation = (int)orientation, Linear = linear, OnSelectionChange = changed, Attributes = [Id("stepper")],
        ChildContent = new Slot(() => Spread(Array.ConvertAll(steps, s => (Content)s))),
    };

    private static DnetStep Step(string label, string content, Prop<bool>? completed = null) => new()
    {
        Label = label, Completed = completed ?? false, ChildContent = new Slot(() => P(Class("content"), content)),
    };

    [Fact]
    public void Horizontal_renders_headers_lines_and_the_selected_content()
    {
        var changes = new List<Tuple<int, int>>();
        using var r = TestRenderer.Render(Stepper(StepperOrientation.Horizontal, false, changes.Add,
            Step("Details", "D"), Step("Team", "T"), Step("Launch", "L")));

        var root = r.Find("#stepper");
        Assert.Equal("dnet-stepper-horizontal", root.GetAttribute("class"));
        var headers = r.FindAll(".dnet-horizontal-stepper-header-container .dnet-step-header");
        Assert.Equal(3, headers.Count);
        Assert.Equal(2, r.FindAll(".dnet-stepper-horizontal-line").Count);   // none after the last step
        Assert.Equal("dnet-step-header dnet-horizontal-stepper-header dnet-step-selected", headers[0].GetAttribute("class"));
        Assert.Equal("1", headers[0].Find(".dnet-step-icon.dnet-step-icon-state-number .dnet-step-icon-content").Text);
        Assert.Equal("Details", headers[0].Find(".dnet-step-label.dnet-step-label-active .dnet-step-text-label span").Text);
        Assert.Equal("D", r.Find(".dnet-horizontal-content-container .dnet-horizontal-stepper-content .content").Text);

        r.Click(headers[2]);
        Scheduler.Flush();
        Assert.Equal("L", r.Find(".dnet-horizontal-stepper-content .content").Text);
        Assert.Single(r.FindAll(".dnet-horizontal-stepper-content .content"));
        Assert.Contains("dnet-step-selected", r.FindAll(".dnet-step-header")[2].GetAttribute("class"));
        Assert.Equal((3, 1), (changes[^1].Item1, changes[^1].Item2));

        // A line is not a step: clicking it changes nothing.
        r.Click(r.FindAll(".dnet-stepper-horizontal-line")[0]);
        Scheduler.Flush();
        Assert.Single(changes);
    }

    [Fact]
    public void Vertical_shows_each_step_with_its_content_only_while_selected()
    {
        using var r = TestRenderer.Render(Stepper(StepperOrientation.Vertical, false, null, Step("A", "a"), Step("B", "b"), Step("C", "c")));
        Assert.Equal("dnet-stepper-vertical", r.Find("#stepper").GetAttribute("class"));
        var steps = r.FindAll(".dnet-stepper-vertical .dnet-step");
        Assert.Equal(3, steps.Count);
        Assert.Equal("dnet-vertical-content-container dnet-stepper-vertical-line", steps[0].Find(".dnet-vertical-content-container").GetAttribute("class"));
        Assert.Equal("dnet-vertical-content-container", steps[2].Find(".dnet-vertical-content-container").GetAttribute("class"));
        Assert.Equal("a", r.Find(".dnet-vertical-content .content").Text);
        Assert.Single(r.FindAll(".dnet-vertical-content"));

        r.Click(steps[1].Find(".dnet-vertical-stepper-header"));
        Scheduler.Flush();
        Assert.Equal("b", r.Find(".dnet-vertical-content .content").Text);
        Assert.Equal("dnet-step-header dnet-vertical-stepper-header dnet-step-selected", r.FindAll(".dnet-step-header")[1].GetAttribute("class"));
    }

    [Fact]
    public void Linear_moves_forward_one_completed_step_at_a_time()
    {
        var changes = new List<Tuple<int, int>>();
        var first = new Signal<bool>(false);
        DnetStepper stepper;
        using var r = TestRenderer.Render(stepper = Stepper(StepperOrientation.Vertical, true, changes.Add,
            Step("A", "a", first), Step("B", "b"), Step("C", "c")));

        r.Click(r.FindAll(".dnet-step-header")[1]);   // the current step is not complete
        r.Click(r.FindAll(".dnet-step-header")[2]);   // and steps cannot be skipped
        Scheduler.Flush();
        Assert.Empty(changes);

        first.Value = true;
        stepper.GoToStep(3);
        Assert.Empty(changes);
        stepper.GoToStep(2);
        Scheduler.Flush();
        Assert.Equal((2, 1), (changes[^1].Item1, changes[^1].Item2));
        Assert.Equal("b", r.Find(".dnet-vertical-content .content").Text);

        // Going back is always allowed.
        r.Click(r.FindAll(".dnet-step-header")[0]);
        Scheduler.Flush();
        Assert.Equal((1, 2), (changes[^1].Item1, changes[^1].Item2));
    }

    [Fact]
    public void Header_templates_order_labels_and_the_initial_step_follow_the_steps()
    {
        var label = new Signal<string?>("First");
        var stepper = Stepper(StepperOrientation.Horizontal, false, null,
            new DnetStep { Label = label, Order = 2, ChildContent = new Slot(() => P(Class("content"), "one")) },
            new DnetStep { Order = 1, StepHeaderTemplate = new Slot(() => Span(Class("custom"), "Custom")), ChildContent = new Slot(() => P(Class("content"), "two")) });
        stepper.SelectedStepId = 2;
        using var r = TestRenderer.Render(stepper);

        var headers = r.FindAll(".dnet-step-header");
        Assert.Equal("Custom", headers[0].Find(".custom").Text);   // Order 1 comes first
        Assert.Empty(headers[0].FindAll(".dnet-step-icon"));
        Assert.Equal("1", headers[1].Find(".dnet-step-icon-content").Text);   // the number is the registration order
        Assert.Equal("two", r.Find(".dnet-horizontal-stepper-content .content").Text);
        Assert.Contains("dnet-step-selected", headers[0].GetAttribute("class"));
        // The line follows every step but the last registered one (Dnet.Blazor compares ids, not order).
        Assert.Single(r.FindAll(".dnet-stepper-horizontal-line"));

        label.Value = "Renamed";
        Scheduler.Flush();
        Assert.Equal("Renamed", r.FindAll(".dnet-step-text-label span")[0].Text);
    }
}
