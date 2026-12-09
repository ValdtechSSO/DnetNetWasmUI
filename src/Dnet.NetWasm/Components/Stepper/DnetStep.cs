using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Stepper;

/// <summary>One step of a <see cref="DnetStepper"/>. Port of Dnet.Blazor's <c>DnetStep</c>.</summary>
public sealed partial class DnetStep
{
    /// <summary>The step's content, shown while it is selected.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Replaces the step's header (number and label).</summary>
    public Slot? StepHeaderTemplate { get; set; }

    /// <summary>The step's label.</summary>
    public Prop<string?> Label { get; set; } = (string?)null;

    /// <summary>The header order (stable for equal values).</summary>
    public int Order { get; set; }

    /// <summary>Whether the step is complete; a linear stepper moves forward only from a completed step.</summary>
    public Prop<bool> Completed { get; set; } = false;

    /// <summary>The step's number: its 1-based registration order.</summary>
    internal int Id { get; set; }

    partial void OnInit()
    {
        var stepper = Use(DnetStepper.Current);
        if (stepper is null) return;
        stepper.AddStep(this);
        OnCleanup(() => stepper.RemoveStep(this));
    }
}
