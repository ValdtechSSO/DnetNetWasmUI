using Dnet.NetWasm.Components.DynamicStepper;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>Dnet.Blazor has no DynamicStepper tests; these cases come from its source and the sample page.</summary>
public class DynamicStepperTests
{
    private static string[] Titles => ["Brief", "Research", "Scope", "Design", "Review", "Build", "Test", "Approve", "Release", "Learn"];

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build());
    }

    // The window is applied on the next task after the container's first size report.
    private static async Task<TestRenderer> Render(Func<Node> build, double containerWidth = 600, int windowWidth = 1280)
    {
        var r = TestRenderer.Render(new Host(build), new Services().AddDnet());
        r.Viewport = new Rect(0, 0, windowWidth, 800);
        r.SetRect(r.Find(".dnet-dstepper-horizontal"), new Rect(0, 0, containerWidth, 400));
        for (var i = 0; i < 100 && r.Find(".dnet-horizontal-dstepper-header-container").GetAttribute("style")!.Contains("repeat(0,"); i++)
        {
            await Task.Delay(5);
            Scheduler.Flush();
        }

        return r;
    }

    private static DnetDynamicStepper Stepper(List<Tuple<int, int>> changes, Prop<bool>? showButtons = null, Prop<bool>? editable = null) => new()
    {
        ShowButtons = showButtons ?? true,
        Editable = editable ?? true,
        OnSelectionChange = changes.Add,
        ChildContent = new Slot(() => Spread(Titles.Select(title => (Content)new DnetDynamicStep
        {
            Label = title,
            ChildContent = new Slot(() => P(Class("content"), title)),
        }).ToArray())),
    };

    private static string[] Visible(TestRenderer r) =>
        r.FindAll(".dnet-dstep-header").Where(h => h.GetAttribute("class")!.Contains(" visible")).Select(h => h.Find(".dnet-dstep-text-label").Text).ToArray();

    [Fact]
    public async Task Shows_the_steps_that_fit_and_slides_the_window_near_its_edges()
    {
        var changes = new List<Tuple<int, int>>();
        DnetDynamicStepper stepper = null!;
        using var r = await Render(() => (stepper = Stepper(changes)).Render());

        var container = r.Find(".dnet-dstepper-horizontal");
        Assert.Equal("width: calc(100% - 0px)", container.GetAttribute("style"));
        Assert.StartsWith("dnet-stepper-", container.GetAttribute("id"));
        Assert.Equal("grid-template-columns: repeat(4, minmax(150px, 1fr));", r.Find(".dnet-horizontal-dstepper-header-container").GetAttribute("style"));
        var headers = r.FindAll(".dnet-dstep-header");
        Assert.Equal(10, headers.Count);
        Assert.Equal(["Brief", "Research", "Scope", "Design"], Visible(r));
        Assert.Equal("dnet-dstep-header dnet-horizontal-dstepper-header visible dnet-dstep-selected", headers[0].GetAttribute("class"));
        Assert.Equal("grid-column: 1 / span 1;", headers[0].GetAttribute("style"));
        Assert.Equal("grid-column: unset;", headers[4].GetAttribute("style"));
        Assert.Equal("1", headers[0].Find(".dnet-dstep-icon-content").Text);
        // Every header has a line but the last visible one (id = start + visible).
        Assert.Empty(headers[3].FindAll(".dnet-dstepper-horizontal-line"));
        Assert.Single(headers[4].FindAll(".dnet-dstepper-horizontal-line"));
        Assert.Equal("Brief", r.Find(".dnet-horizontal-dstepper-content .content").Text);
        var buttons = r.FindAll(".dnet-horizontal-dstepper-controls button");
        Assert.Equal(["Anterior", "Siguiente"], buttons.Select(b => b.Text.Trim()));
        Assert.True(buttons[0].HasAttribute("disabled"));
        Assert.False(buttons[1].HasAttribute("disabled"));

        // Choosing the last visible step reveals the next one.
        r.Click(headers[3]);
        Scheduler.Flush();
        Assert.Equal(["Research", "Scope", "Design", "Review"], Visible(r));
        Assert.Equal(Tuple.Create(4, 1), changes[^1]);
        Assert.Equal("Design", r.Find(".dnet-horizontal-dstepper-content .content").Text);
        Assert.Equal("grid-column: 3 / span 1;", r.FindAll(".dnet-dstep-header")[3].GetAttribute("style"));

        // Next at the edge slides too; Previous at the first visible step slides back.
        r.Click(r.FindAll(".dnet-horizontal-dstepper-controls button")[1]);
        Scheduler.Flush();
        Assert.Equal(["Scope", "Design", "Review", "Build"], Visible(r));
        stepper.PreviousStep();
        stepper.PreviousStep();
        Scheduler.Flush();
        Assert.Equal(Tuple.Create(3, 4), changes[^1]);
        Assert.Equal(["Research", "Scope", "Design", "Review"], Visible(r));

        // To the end: Next becomes unavailable.
        for (var i = 0; i < 12; i++) stepper.NextStep();
        Scheduler.Flush();
        Assert.Equal(["Approve", "Release", "Learn"], Visible(r).Skip(1).ToArray());
        Assert.True(r.FindAll(".dnet-horizontal-dstepper-controls button")[1].HasAttribute("disabled"));
        Assert.Equal("Learn", r.Find(".dnet-horizontal-dstepper-content .content").Text);
    }

    [Fact]
    public async Task Buttons_and_locking_follow_their_props_and_small_windows_use_narrower_steps()
    {
        var changes = new List<Tuple<int, int>>();
        var showButtons = new Signal<bool>(true);
        var locked = new Signal<bool>(false);
        using var r = await Render(() => Stepper(changes, new(() => showButtons.Value), new(() => !locked.Value)).Render(), containerWidth: 500, windowWidth: 700);

        Assert.Equal("grid-template-columns: repeat(4, minmax(110px, 1fr));", r.Find(".dnet-horizontal-dstepper-header-container").GetAttribute("style"));
        showButtons.Value = false;
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".dnet-horizontal-dstepper-controls"));

        locked.Value = true;
        Scheduler.Flush();
        r.Click(r.FindAll(".dnet-dstep-header")[2]);
        Scheduler.Flush();
        Assert.Empty(changes);
        Assert.Contains("dnet-dstep-selected", r.FindAll(".dnet-dstep-header")[0].GetAttribute("class"));

        locked.Value = false;
        Scheduler.Flush();
        r.Click(r.FindAll(".dnet-dstep-header")[2]);
        Scheduler.Flush();
        Assert.Equal(Tuple.Create(3, 1), changes[^1]);
    }

    [Fact]
    public async Task Linear_navigation_needs_the_current_step_completed()
    {
        var completed = new Signal<bool>(false);
        var changes = new List<Tuple<int, int>>();
        using var r = await Render(() => new DnetDynamicStepper
        {
            Linear = true, OnSelectionChange = changes.Add,
            ChildContent = new Slot(() => Spread(
                new DnetDynamicStep { Label = "One", Completed = new(() => completed.Value), StepHeaderTemplate = new Slot(() => Span(Class("custom"), "1st")) },
                new DnetDynamicStep { Label = "Two" },
                new DnetDynamicStep { Label = "Three" })),
        }.Render());

        Assert.Equal("1st", r.Find(".dnet-dstep-header .custom").Text);
        Assert.Empty(r.FindAll(".dnet-dstep-header")[0].FindAll(".dnet-dstep-icon"));
        r.Click(r.FindAll(".dnet-dstep-header")[1]);
        Scheduler.Flush();
        Assert.Empty(changes);
        completed.Value = true;
        r.Click(r.FindAll(".dnet-dstep-header")[2]);   // no skipping
        Scheduler.Flush();
        Assert.Empty(changes);
        r.Click(r.FindAll(".dnet-dstep-header")[1]);
        Scheduler.Flush();
        Assert.Equal(Tuple.Create(2, 1), changes[^1]);
    }
}
