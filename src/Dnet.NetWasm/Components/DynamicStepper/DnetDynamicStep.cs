using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DynamicStepper;

/// <summary>A step of a <see cref="DnetDynamicStepper"/>. Port of Dnet.Blazor's <c>DnetDynamicStep</c>.</summary>
public sealed partial class DnetDynamicStep
{
    /// <summary>The content shown while the step is selected.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Replaces the step's number and label in the header.</summary>
    public Slot? StepHeaderTemplate { get; set; }

    /// <summary>The label shown in the header.</summary>
    public Prop<string?> Label { get; set; } = (string?)null;

    /// <summary>The header's position; steps are sorted by it.</summary>
    public int Order { get; set; }

    /// <summary>Whether the step is completed (linear navigation moves past completed steps only).</summary>
    public Prop<bool> Completed { get; set; } = false;

    internal int Id { get; set; }

    partial void OnInit()
    {
        var stepper = Use(DnetDynamicStepper.Current);
        if (stepper is null) return;
        stepper.AddStep(this);
        OnCleanup(() => stepper.RemoveStep(this));
    }
}
